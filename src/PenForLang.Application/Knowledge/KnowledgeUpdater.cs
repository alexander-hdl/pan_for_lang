using PenForLang.Application.Storage;
using PenForLang.Core;
using PenForLang.Core.Config;
using PenForLang.Learner;

namespace PenForLang.Application.Knowledge;

/// <summary>
/// Обновление модели знаний по фактам попыток: журнал → Leitner → статус → опора. Связка доменных правил (<see cref="KnowledgeRules"/>)
/// с состоянием <see cref="IKnowledgeState"/>: ни времени, ни ввода-вывода; время приходит параметром.
/// </summary>
/// <remarks>
/// Правила: пробная попытка (<see cref="AttemptFacts.MeasurementOnly"/>) только пишется в журнал; пассивные карточки (не головные)
/// только пишутся; какие правила статуса действуют для какого вида элемента — решает <see cref="KnowledgeRules"/>.
/// Здесь остаётся только порядок обращений к хранилищу: строка элемента раньше карточки (внешний ключ), история — после записи попытки.
/// </remarks>
public sealed class KnowledgeUpdater
{
    private readonly KnowledgeRules _rules;

    /// <summary>Создаёт обновитель из готовых правил.</summary>
    public KnowledgeUpdater(Leitner leitner, StatusRules status, SupportRules support)
        : this(new KnowledgeRules(leitner, status, support))
    {
    }

    /// <summary>Создаёт обновитель из доменных правил.</summary>
    public KnowledgeUpdater(KnowledgeRules rules)
    {
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
    }

    /// <summary>Собирает правила из конфигурации (<c>content/config</c>).</summary>
    public static KnowledgeUpdater FromSnapshot(ConfigSnapshot snapshot) => new(KnowledgeRules.FromSnapshot(snapshot));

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
            AttemptStatusExtras extra = i < extras.Count && extras[i] is { } given ? given : KnowledgeRules.DefaultExtras(fact);
            FactUpdate update = ApplyOne(state, fact, extra, now, steps);
            if (update.Support is { CountsAsStepDown: true })
            {
                steps++;
            }

            updates.Add(update);
        }

        return new KnowledgeUpdate(updates, steps);
    }

    private FactUpdate ApplyOne(IKnowledgeState state, AttemptFacts fact, AttemptStatusExtras extra, DateTimeOffset now, int stepsDown)
    {
        long attemptId = state.AddAttempt(new StoredAttemptRecord(fact, extra));
        if (!KnowledgeRules.Affects(fact))
        {
            return new FactUpdate(fact, attemptId, null, null, state.Card(fact.Item, fact.Card), null, null, null);
        }

        ItemProgress? before = state.Item(fact.Item);
        ItemProgress progress = KnowledgeRules.Begin(before, fact);

        // Строка item_state должна быть до карточки (внешний ключ), поэтому элемент сохраняем первым.
        state.Put(progress);
        CardState? cardBefore = state.Card(fact.Item, fact.Card);
        CardTransition transition = _rules.ApplyCard(cardBefore, fact);
        state.Put(transition.State);

        IReadOnlyList<StatusAttempt> history = [.. state.History(fact.Item).Select(a => a.ToStatusAttempt())];
        ItemRulesResult result = _rules.Update(
            progress, fact, extra, transition.State, history, () => state.Card(fact.Item, CardKind.RecallMeaningWord)?.Box, now, stepsDown);

        state.Put(result.After);
        return new FactUpdate(fact, attemptId, before, result.After, cardBefore, transition.State, transition.Requeue, result.Support);
    }
}
