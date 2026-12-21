using PenForLang.Application.Storage;
using PenForLang.Core;
using PenForLang.Core.Config;
using PenForLang.Learner;

namespace PenForLang.Application.Knowledge;

/// <summary>
/// Обновление модели знаний по фактам попыток: журнал → Leitner → статус → опора. Чистая логика: ни времени, ни ввода-вывода;
/// состояние читается и пишется через <see cref="IKnowledgeState"/>, время приходит параметром.
/// </summary>
/// <remarks>
/// Правила: пробная попытка (<see cref="AttemptFacts.MeasurementOnly"/>) только пишется в журнал; пассивные карточки (не головные)
/// только пишутся; статус считается для <c>letter/</c> (правила буквы) и <c>word/</c> (правила слова); для <c>capital/</c>,
/// <c>digraph/</c>, <c>join/</c> пока ведётся только карточка; опора — только у букв. Низкую уверенность и неявное зачисление
/// учитывают сами <see cref="Leitner"/>, <see cref="StatusRules"/> и <see cref="SupportRules"/>.
/// </remarks>
public sealed class KnowledgeUpdater
{
    private const string LetterPrefix = "letter/";
    private const string WordPrefix = "word/";

    private readonly Leitner _leitner;
    private readonly StatusRules _status;
    private readonly SupportRules _support;

    /// <summary>Создаёт обновитель из готовых правил.</summary>
    public KnowledgeUpdater(Leitner leitner, StatusRules status, SupportRules support)
    {
        _leitner = leitner ?? throw new ArgumentNullException(nameof(leitner));
        _status = status ?? throw new ArgumentNullException(nameof(status));
        _support = support ?? throw new ArgumentNullException(nameof(support));
    }

    /// <summary>Собирает правила из конфигурации (<c>content/config</c>).</summary>
    public static KnowledgeUpdater FromSnapshot(ConfigSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return new KnowledgeUpdater(
            new Leitner(LeitnerConfig.FromSnapshot(snapshot), OutcomeClassifier.FromSnapshot(snapshot)),
            new StatusRules(StatusConfig.FromSnapshot(snapshot)),
            new SupportRules(SupportConfig.FromSnapshot(snapshot)));
    }

    /// <summary>Применяет факты попытки по порядку и возвращает изменения.</summary>
    /// <param name="state">Состояние знаний (профиль и занятие уже выбраны).</param>
    /// <param name="facts">Факты попытки.</param>
    /// <param name="extras">Добавки к фактам, параллельно <paramref name="facts"/>; недостающие заменяются значениями по умолчанию (режим по коду упражнения).</param>
    /// <param name="now">Текущее время (для <c>status_changed_at</c>).</param>
    /// <param name="stepsDownThisSession">Сколько ступеней опоры уже снято за занятие.</param>
    public KnowledgeUpdate ApplyFacts(
        IKnowledgeState state, IReadOnlyList<AttemptFacts> facts, IReadOnlyList<AttemptStatusExtras> extras, DateTimeOffset now, int stepsDownThisSession)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(extras);
        var updates = new List<FactUpdate>(facts.Count);
        int steps = stepsDownThisSession;
        for (int i = 0; i < facts.Count; i++)
        {
            AttemptFacts fact = facts[i];
            AttemptStatusExtras extra = i < extras.Count && extras[i] is { } given ? given : DefaultExtras(fact);
            FactUpdate update = ApplyOne(state, fact, extra, now, steps);
            if (update.Support is { CountsAsStepDown: true })
            {
                steps++;
            }

            updates.Add(update);
        }

        return new KnowledgeUpdate(updates, steps);
    }

    private static AttemptStatusExtras DefaultExtras(AttemptFacts fact) => new()
    {
        Mode = fact.ExerciseCode is "E02" or "E03" or "E37" ? AttemptMode.Copy : AttemptMode.Memory,
    };

    private FactUpdate ApplyOne(IKnowledgeState state, AttemptFacts fact, AttemptStatusExtras extra, DateTimeOffset now, int stepsDown)
    {
        long attemptId = state.AddAttempt(new StoredAttemptRecord(fact, extra));
        if (fact.MeasurementOnly || !fact.Card.IsHead())
        {
            return new FactUpdate(fact, attemptId, null, null, state.Card(fact.Item, fact.Card), null, null, null);
        }

        ItemProgress? before = state.Item(fact.Item);
        ItemProgress progress = before ?? ItemProgress.New(fact.Item, SupportLevel.L4);
        progress = progress with
        {
            DemoShown = progress.DemoShown || fact.ExerciseCode == "E01",
            CopyDone = progress.CopyDone || (fact.ExerciseCode is "E02" or "E03" or "E37" && fact.Outcome != AttemptOutcome.Wrong),
        };

        // Строка item_state должна быть до карточки (внешний ключ), поэтому элемент сохраняем первым.
        state.Put(progress);
        CardState? cardBefore = state.Card(fact.Item, fact.Card);
        CardState card = cardBefore ?? CardState.New(fact.Item, fact.Card, fact.LocalDate);
        CardTransition transition = _leitner.Apply(card, fact);
        state.Put(transition.State);

        IReadOnlyList<StatusAttempt> history = [.. state.History(fact.Item).Select(a => a.ToStatusAttempt())];
        string id = fact.Item.Value;
        SupportDecision? support = null;
        ItemProgress after = progress with { FirstEncounterOn = progress.FirstEncounterOn ?? fact.LocalDate, LastSeen = fact.LocalDate };

        if (id.StartsWith(LetterPrefix, StringComparison.Ordinal) && fact.Card == CardKind.WriteSoundCursive)
        {
            int contexts = history.Select(a => a.Context).Where(c => c is not null).Distinct().Count();
            StatusDecision decision = _status.EvaluateLetter(new LetterStatusInput(
                progress.Status, history, progress.DemoShown, progress.CopyDone, transition.State.Box, contexts, true,
                progress.HistoryCutoffId, progress.LastProcessedAttemptId, progress.StableSinceAttemptId));
            string statusKey = decision.Status < MasteryStatus.Learning ? "learning" : decision.Status.ToString().ToLowerInvariant();
            support = _support.Decide(
                progress.Support,
                new SupportAttempt(
                    fact.Level, fact.ProcessOk, extra.Form, extra.CrossAlphabetSubstitution, false, fact.Implicit,
                    fact.Confidence == Confidence.Low, fact.HintUsed, fact.GaveUp),
                statusKey, adaptive: true, stepsDown);
            after = after with
            {
                Status = decision.Status,
                Support = support.Value.State,
                StatusChangedAt = decision.Status != progress.Status ? now : progress.StatusChangedAt,
                HistoryCutoffId = decision.HistoryCutoffId,
                LastProcessedAttemptId = decision.LastProcessedAttemptId,
                StableSinceAttemptId = decision.StableSinceAttemptId,
            };
        }
        else if (id.StartsWith(WordPrefix, StringComparison.Ordinal))
        {
            int? meaningBox = state.Card(fact.Item, CardKind.RecallMeaningWord)?.Box;
            WordStatusDecision decision = _status.EvaluateWord(new WordStatusInput(progress.Status, history, true, meaningBox));
            after = after with
            {
                Status = decision.Status,
                StatusChangedAt = decision.Status != progress.Status ? now : progress.StatusChangedAt,
            };
        }

        state.Put(after);
        return new FactUpdate(fact, attemptId, before, after, cardBefore, transition.State, transition.Requeue, support);
    }
}
