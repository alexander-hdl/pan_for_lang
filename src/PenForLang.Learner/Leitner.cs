using PenForLang.Core;

namespace PenForLang.Learner;

/// <summary>Результат применения попытки к карточке.</summary>
/// <param name="State">Новое состояние (то же самое, если попытка состояния не меняет).</param>
/// <param name="Verdict">Применённое решение: классификатора или, если карточку менять нельзя, причина отказа (<see cref="DecisionReason.NotDue"/> и т. п.).</param>
/// <param name="Requeue">Повторить в этом же занятии через указанное число заданий; <c>null</c> — не нужно. Показ коробки 0 ещё и в конце занятия (<c>box0.alsoAtSessionEnd</c>) — забота планировщика (T1.31).</param>
public sealed record CardTransition(CardState State, OutcomeVerdict Verdict, RequeueWindow? Requeue);

/// <summary>
/// Переходы модифицированного Leitner (М §8.3) как чистые функции: ни часов, ни хранилища. Дата — из <see cref="AttemptFacts.LocalDate"/>.
/// </summary>
public sealed class Leitner
{
    private readonly LeitnerConfig _config;
    private readonly OutcomeClassifier _classifier;

    /// <summary>Создаёт автомат.</summary>
    public Leitner(LeitnerConfig config, OutcomeClassifier classifier)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _classifier = classifier ?? throw new ArgumentNullException(nameof(classifier));
    }

    /// <summary>Конфигурация.</summary>
    public LeitnerConfig Config => _config;

    /// <summary>
    /// Классифицирует попытку и применяет её к карточке. По М §8.1 коробка меняется, только если карточка готова
    /// (<c>due_on</c> ≤ дата попытки); иначе (<see cref="DecisionReason.NotDue"/>) ни коробка, ни срок не меняются — это и для повышения, и для понижения.
    /// Продвижение не чаще раза в день (<see cref="DecisionReason.AlreadyAdvancedToday"/>). Дата раньше последнего продвижения
    /// (<see cref="DecisionReason.ClockWentBack"/>) карточку не меняет, исключения нет.
    /// </summary>
    /// <exception cref="ArgumentException">Попытка относится к другой карточке.</exception>
    public CardTransition Apply(CardState state, AttemptFacts facts)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Card != state.Kind || facts.Item != state.Item)
        {
            throw new ArgumentException("Attempt facts belong to another card.", nameof(facts));
        }

        return Transition(state, _classifier.Classify(facts), facts.LocalDate);
    }

    /// <summary>Применяет готовое решение к карточке на дату <paramref name="date"/> (правила готовности и «раз в день» — как у <see cref="Apply"/>).</summary>
    public CardTransition Transition(CardState state, OutcomeVerdict verdict, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!state.Kind.IsHead())
        {
            throw new ArgumentException($"Card kind {state.Kind} is passive: it has no Leitner schedule.", nameof(state));
        }

        int maxBox = LeitnerConfig.MaxBoxFor(state.Kind);
        if (state.Box < 0 || state.Box > maxBox)
        {
            throw new ArgumentException($"Box {state.Box} is outside 0..{maxBox} for {state.Kind}.", nameof(state));
        }

        if (verdict.IsNoOp)
        {
            return Unchanged(state, verdict);
        }

        if (state.LastAdvancedOn is { } last && date < last)
        {
            return Unchanged(state, new(CardDecision.Keep, DecisionReason.ClockWentBack));
        }

        if (!state.IsDue(date))
        {
            return Unchanged(state, new(CardDecision.Keep, DecisionReason.NotDue));
        }

        int newBox;
        CardState next;
        switch (verdict.Decision)
        {
            case CardDecision.Advance:
                newBox = Math.Min(state.Box + 1, maxBox);
                if (newBox > state.Box && state.LastAdvancedOn == date)
                {
                    return Unchanged(state, new(CardDecision.Keep, DecisionReason.AlreadyAdvancedToday));
                }

                bool trap = state.TrapBoostActive && newBox < _config.TrapUntilBox;
                next = state with
                {
                    Box = newBox,
                    TrapBoostActive = trap,
                    DueOn = DueFor(newBox, date, trap),
                    LastAdvancedOn = newBox > state.Box ? date : state.LastAdvancedOn,
                };
                break;

            case CardDecision.Demote:
                LapseRule rule = state.Kind == CardKind.RecallMeaningWord ? _config.MeaningLapse : _config.Lapse;
                newBox = Math.Min(state.Box, rule.Resolve(state.Box));   // ошибка коробку не повышает
                next = state with
                {
                    Box = newBox,
                    DueOn = DueFor(newBox, date, state.TrapBoostActive),
                    Lapses = state.Box > 0 ? state.Lapses + 1 : state.Lapses,
                };
                break;

            default:
                next = state with { DueOn = DueFor(state.Box, date, state.TrapBoostActive) };
                break;
        }

        // Записываемый исход — итог решения, а не сырой исход попытки: «оставить» записывается как Slow (ближайшее значение перечисления).
        next = next with { LastOutcome = RecordedOutcome(verdict.Decision) };

        RequeueWindow? requeue = state.Box == 0 || verdict.Decision == CardDecision.Demote ? _config.Requeue : null;
        return new CardTransition(next, verdict, requeue);
    }

    /// <summary>
    /// Дата следующего показа карточки в коробке <paramref name="box"/> после попытки в день <paramref name="date"/>.
    /// Коробка 0 — внутри занятия (дата попытки); коробка 1 — «следующая сессия» = следующий день; дальше — интервал в днях.
    /// У ловушки интервал умножается на множитель и округляется вверх (<see cref="Math.Ceiling(double)"/>, минимум 1 день): в методике округление не задано.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Коробка вне 0..8.</exception>
    public DateOnly DueFor(int box, DateOnly date, bool trapBoost)
    {
        if (box < 0 || box > LeitnerConfig.MaxMeaningBox)
        {
            throw new ArgumentOutOfRangeException(nameof(box), box, $"Box must be in 0..{LeitnerConfig.MaxMeaningBox}.");
        }

        if (box == 0)
        {
            return date;
        }

        if (box == 1)
        {
            return date.AddDays(1);
        }

        double days = _config.IntervalDays[box];
        if (trapBoost)
        {
            days = Math.Max(1, Math.Ceiling(days * _config.TrapFactor));
        }

        return date.AddDays((int)days);
    }

    private static CardTransition Unchanged(CardState state, OutcomeVerdict verdict) => new(state, verdict, null);

    private static AttemptOutcome RecordedOutcome(CardDecision decision) => decision switch
    {
        CardDecision.Advance => AttemptOutcome.Correct,
        CardDecision.Demote => AttemptOutcome.Wrong,
        _ => AttemptOutcome.Slow,
    };
}
