using PenForLang.Core;
using PenForLang.Core.Config;

namespace PenForLang.Learner;

/// <summary>Итог правил по одному факту: новое состояние элемента и решение по опоре (если оно есть у вида элемента).</summary>
/// <param name="After">Состояние элемента после факта.</param>
/// <param name="Support">Решение по опоре; <c>null</c> — у этого вида элемента опоры нет.</param>
public sealed record ItemRulesResult(ItemProgress After, SupportDecision? Support);

/// <summary>
/// Доменные правила обновления модели знаний по одному факту попытки (ARCHITECTURE.md §4.3): какие правила статуса применяются
/// к какому виду элемента, когда ставятся <c>DemoShown</c> и <c>CopyDone</c>, как считаются контексты и какой ключ статуса уходит в опору.
/// Чистый класс: ни хранилища, ни времени (время — параметр), состояния элемента и карточки приходят и уходят значениями.
/// Порядок обращений к хранилищу остаётся за вызывающим (<c>Application.KnowledgeUpdater</c>).
/// </summary>
/// <remarks>
/// Статус считается для <c>letter/</c> (правила буквы, головная карточка <see cref="CardKind.WriteSoundCursive"/>) и <c>word/</c>
/// (правила слова; нужна коробка карточки значения); для <c>capital/</c>, <c>digraph/</c>, <c>join/</c> пока ведётся только карточка;
/// опора — только у букв. Пробная попытка (<see cref="AttemptFacts.MeasurementOnly"/>) и не головные карточки состояния не меняют
/// (<see cref="Affects"/>). Низкую уверенность и неявное зачисление учитывают сами <see cref="Leitner"/>, <see cref="StatusRules"/>, <see cref="SupportRules"/>.
/// </remarks>
public sealed class KnowledgeRules
{
    private const string LetterPrefix = "letter/";
    private const string WordPrefix = "word/";

    private readonly Leitner _leitner;
    private readonly StatusRules _status;
    private readonly SupportRules _support;

    /// <summary>Создаёт правила из готовых частей.</summary>
    public KnowledgeRules(Leitner leitner, StatusRules status, SupportRules support)
    {
        _leitner = leitner ?? throw new ArgumentNullException(nameof(leitner));
        _status = status ?? throw new ArgumentNullException(nameof(status));
        _support = support ?? throw new ArgumentNullException(nameof(support));
    }

    /// <summary>Собирает правила из конфигурации (<c>content/config</c>).</summary>
    public static KnowledgeRules FromSnapshot(ConfigSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return new KnowledgeRules(
            new Leitner(LeitnerConfig.FromSnapshot(snapshot), OutcomeClassifier.FromSnapshot(snapshot)),
            new StatusRules(StatusConfig.FromSnapshot(snapshot)),
            new SupportRules(SupportConfig.FromSnapshot(snapshot)));
    }

    /// <summary>Режим по умолчанию, если оценщик не дал добавок: копийные упражнения — копия, остальные — по памяти.</summary>
    public static AttemptMode DefaultMode(string exerciseCode) => ExerciseCodes.IsCopyOnly(exerciseCode) ? AttemptMode.Copy : AttemptMode.Memory;

    /// <summary>Добавки по умолчанию для факта (режим по коду упражнения).</summary>
    public static AttemptStatusExtras DefaultExtras(AttemptFacts fact)
    {
        ArgumentNullException.ThrowIfNull(fact);
        return new AttemptStatusExtras { Mode = DefaultMode(fact.ExerciseCode) };
    }

    /// <summary>Меняет ли факт состояние элемента и карточки: не пробная попытка и карточка головная.</summary>
    public static bool Affects(AttemptFacts fact)
    {
        ArgumentNullException.ThrowIfNull(fact);
        return !fact.MeasurementOnly && fact.Card.IsHead();
    }

    /// <summary>
    /// Состояние элемента перед применением карточки: у нового элемента — «закрыта» и опора L4; <c>DemoShown</c> ставит показ образца,
    /// <c>CopyDone</c> — копийное упражнение с исходом не «неверно».
    /// </summary>
    public static ItemProgress Begin(ItemProgress? before, AttemptFacts fact)
    {
        ArgumentNullException.ThrowIfNull(fact);
        ItemProgress progress = before ?? ItemProgress.New(fact.Item, SupportLevel.L4);
        return progress with
        {
            DemoShown = progress.DemoShown || ExerciseCodes.IsDemo(fact.ExerciseCode),
            CopyDone = progress.CopyDone || (ExerciseCodes.IsCopyOnly(fact.ExerciseCode) && fact.Outcome != AttemptOutcome.Wrong),
        };
    }

    /// <summary>Переход головной карточки по факту; карточки ещё нет — берётся новая на дату факта.</summary>
    public CardTransition ApplyCard(CardState? before, AttemptFacts fact)
    {
        ArgumentNullException.ThrowIfNull(fact);
        return _leitner.Apply(before ?? CardState.New(fact.Item, fact.Card, fact.LocalDate), fact);
    }

    /// <summary>Статус и опора элемента после факта.</summary>
    /// <param name="progress">Состояние из <see cref="Begin"/>.</param>
    /// <param name="fact">Факт.</param>
    /// <param name="extra">Добавки к факту.</param>
    /// <param name="cardAfter">Карточка факта после перехода (<see cref="ApplyCard"/>).</param>
    /// <param name="history">История попыток элемента, включая этот факт.</param>
    /// <param name="meaningBox">Коробка карточки значения слова; читается только для слов.</param>
    /// <param name="now">Текущее время (для <c>status_changed_at</c>).</param>
    /// <param name="stepsDownThisSession">Сколько ступеней опоры уже снято за занятие.</param>
    public ItemRulesResult Update(
        ItemProgress progress, AttemptFacts fact, AttemptStatusExtras extra, CardState cardAfter, IReadOnlyList<StatusAttempt> history,
        Func<int?> meaningBox, DateTimeOffset now, int stepsDownThisSession)
    {
        ArgumentNullException.ThrowIfNull(progress);
        ArgumentNullException.ThrowIfNull(fact);
        ArgumentNullException.ThrowIfNull(extra);
        ArgumentNullException.ThrowIfNull(cardAfter);
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(meaningBox);
        string id = fact.Item.Value;
        SupportDecision? support = null;
        ItemProgress after = progress with { FirstEncounterOn = progress.FirstEncounterOn ?? fact.LocalDate, LastSeen = fact.LocalDate };

        if (id.StartsWith(LetterPrefix, StringComparison.Ordinal) && fact.Card == CardKind.WriteSoundCursive)
        {
            int contexts = history.Select(a => a.Context).Where(c => c is not null).Distinct().Count();
            StatusDecision decision = _status.EvaluateLetter(new LetterStatusInput(
                progress.Status, history, progress.DemoShown, progress.CopyDone, cardAfter.Box, contexts, true,
                progress.HistoryCutoffId, progress.LastProcessedAttemptId, progress.StableSinceAttemptId));
            support = _support.Decide(
                progress.Support,
                new SupportAttempt(
                    fact.Level, fact.ProcessOk, extra.Form, extra.CrossAlphabetSubstitution, false, fact.Implicit,
                    fact.Confidence == Confidence.Low, fact.HintUsed, fact.GaveUp),
                StatusKey(decision.Status), adaptive: true, stepsDownThisSession);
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
            WordStatusDecision decision = _status.EvaluateWord(new WordStatusInput(progress.Status, history, true, meaningBox()));
            after = after with
            {
                Status = decision.Status,
                StatusChangedAt = decision.Status != progress.Status ? now : progress.StatusChangedAt,
            };
        }

        return new ItemRulesResult(after, support);
    }

    /// <summary>Ключ статуса для правил опоры: всё ниже «изучается» — <c>learning</c>, иначе имя статуса в нижнем регистре.</summary>
    public static string StatusKey(MasteryStatus status) => status < MasteryStatus.Learning ? "learning" : status.ToString().ToLowerInvariant();
}
