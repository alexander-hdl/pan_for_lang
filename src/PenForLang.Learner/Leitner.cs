using PenForLang.Core;

namespace PenForLang.Learner;

/// <summary>Результат применения попытки к карточке.</summary>
/// <param name="State">Новое состояние (то же самое, если попытка состояния не меняет).</param>
/// <param name="Verdict">Решение классификатора.</param>
/// <param name="Requeue">Повторить в этом же занятии через указанное число заданий; <c>null</c> — не нужно.</param>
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

    /// <summary>Классифицирует попытку и применяет её к карточке.</summary>
    /// <exception cref="ArgumentException">Вид карточки в попытке и в состоянии разный.</exception>
    public CardTransition Apply(CardState state, AttemptFacts facts)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Card != state.Kind || facts.Item != state.Item)
        {
            throw new ArgumentException("Attempt facts belong to another card.", nameof(facts));
        }

        OutcomeVerdict verdict = _classifier.Classify(facts);
        return Transition(state, verdict, facts.LocalDate, facts.Outcome);
    }

    /// <summary>Применяет готовое решение к карточке на дату <paramref name="date"/>.</summary>
    public CardTransition Transition(CardState state, OutcomeVerdict verdict, DateOnly date, AttemptOutcome outcome)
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
            return new CardTransition(state, verdict, null);
        }

        CardState next;
        switch (verdict.Decision)
        {
            case CardDecision.Advance:
                {
                    int box = Math.Min(state.Box + 1, maxBox);
                    bool trap = state.TrapBoostActive && box < _config.TrapUntilBox;
                    next = state with
                    {
                        Box = box,
                        TrapBoostActive = trap,
                        DueOn = DueFor(box, date, trap),
                        LastOutcome = outcome,
                        LastAdvancedOn = date,
                    };
                    break;
                }

            case CardDecision.Demote:
                {
                    LapseRule rule = state.Kind == CardKind.RecallMeaningWord ? _config.MeaningLapse : _config.Lapse;
                    int box = rule.Resolve(state.Box);
                    next = state with
                    {
                        Box = box,
                        DueOn = DueFor(box, date, state.TrapBoostActive),
                        Lapses = state.Box > 0 ? state.Lapses + 1 : state.Lapses,
                        LastOutcome = outcome,
                    };
                    break;
                }

            default:
                {
                    // Оставить: срок пересчитывается от даты попытки; карточка, которой срок ещё не пришёл (неявное зачисление), не сдвигается.
                    DateOnly due = state.IsDue(date) ? DueFor(state.Box, date, state.TrapBoostActive) : state.DueOn;
                    next = state with { DueOn = due, LastOutcome = outcome };
                    break;
                }
        }

        RequeueWindow? requeue = next.Box == 0 || verdict.Decision == CardDecision.Demote ? _config.Requeue : null;
        return new CardTransition(next, verdict, requeue);
    }

    /// <summary>Дата следующего показа карточки в коробке <paramref name="box"/> после попытки в день <paramref name="date"/>.</summary>
    /// <remarks>Коробка 0 — внутри занятия (дата попытки); коробка 1 — «следующая сессия» = следующий день; дальше — интервал в днях, с множителем ловушки.</remarks>
    public DateOnly DueFor(int box, DateOnly date, bool trapBoost)
    {
        if (box <= 0)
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
}
