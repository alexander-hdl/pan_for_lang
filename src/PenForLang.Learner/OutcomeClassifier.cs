using PenForLang.Core.Config;

namespace PenForLang.Learner;

/// <summary>Решение по головной карточке: куда двигать коробку.</summary>
public enum CardDecision
{
    /// <summary>Повысить: коробка + 1.</summary>
    Advance,

    /// <summary>Оставить: коробка не меняется.</summary>
    Keep,

    /// <summary>Понизить: возврат по правилу <c>lapseBox</c>.</summary>
    Demote,
}

/// <summary>Причина решения (для журнала, тестов и подсказки родителю; в домене пользовательских строк нет).</summary>
public enum DecisionReason
{
    /// <summary>Пробная попытка: в историю пишется, состояние не меняет.</summary>
    MeasurementOnly,

    /// <summary>Низкая уверенность оценки: статус не повышается, оси «не применимо» (М §4.1).</summary>
    LowConfidence,

    /// <summary>Попытка не оценивалась.</summary>
    NotEvaluated,

    /// <summary>«Не помню» (E39): исход <c>wrong</c> по карточке значения.</summary>
    GaveUp,

    /// <summary>Ось выбора не пройдена.</summary>
    SelectionFailed,

    /// <summary>Ось исполнения не пройдена, процесс верен.</summary>
    ExecutionFailed,

    /// <summary>Общий исход <c>wrong</c>.</summary>
    Wrong,

    /// <summary>Процессная ошибка при <c>processErrorsHard = true</c>: стоп-ошибка.</summary>
    ProcessHard,

    /// <summary>Процессная ошибка при <c>processErrorsHard = false</c>: как <c>slow</c>, коробка не меняется (М §8.3, FR-7).</summary>
    ProcessSoft,

    /// <summary>Верно, но медленно.</summary>
    Slow,

    /// <summary>Верно, но использована подсказка.</summary>
    HintUsed,

    /// <summary>Верно по всем осям.</summary>
    Correct,
}

/// <summary>Решение классификатора и его причина.</summary>
/// <param name="Decision">Что делать с коробкой.</param>
/// <param name="Reason">Почему.</param>
public readonly record struct OutcomeVerdict(CardDecision Decision, DecisionReason Reason)
{
    /// <summary>Попытка вообще не должна менять состояние карточки (даже дату показа).</summary>
    public bool IsNoOp => Reason is DecisionReason.MeasurementOnly or DecisionReason.LowConfidence or DecisionReason.NotEvaluated;
}

/// <summary>
/// Классификатор исхода (М §8.3): из <see cref="AttemptFacts"/> — в «повысить / оставить / понизить». Чистая функция.
/// </summary>
/// <remarks>
/// Коробка меняется по <b>худшей</b> из двух осей (выбор, исполнение) и общему исходу. Процессная ошибка (<c>ProcessOk = false</c>)
/// при <c>thresholds.processErrorsHard = false</c> считается как <c>slow</c>: понижение от исполнения и от общего исхода <c>wrong</c>
/// смягчается до «оставить», но ось выбора смягчению не подлежит. Подсказка и «Медленно» продвижение отменяют, но не понижают.
/// Неявное зачисление (<see cref="AttemptFacts.Implicit"/>) классифицируется так же; «только если готова» и «раз в день» — T1.19.
/// </remarks>
public sealed class OutcomeClassifier
{
    /// <summary>Создаёт классификатор.</summary>
    /// <param name="processErrorsHard">Процессные стоп-ошибки жёсткие (<c>thresholds.json → processErrorsHard</c>).</param>
    public OutcomeClassifier(bool processErrorsHard)
    {
        ProcessErrorsHard = processErrorsHard;
    }

    /// <summary>Процессные стоп-ошибки жёсткие.</summary>
    public bool ProcessErrorsHard { get; }

    /// <summary>Читает флаг из снимка конфигурации.</summary>
    /// <exception cref="KeyNotFoundException">Ключа нет.</exception>
    public static OutcomeClassifier FromSnapshot(ConfigSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return new OutcomeClassifier(snapshot.GetBool(ConfigKeys.ProcessErrorsHard));
    }

    /// <summary>Классифицирует попытку.</summary>
    public OutcomeVerdict Classify(AttemptFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);

        if (facts.MeasurementOnly)
        {
            return new(CardDecision.Keep, DecisionReason.MeasurementOnly);
        }

        if (facts.GaveUp)
        {
            return new(CardDecision.Demote, DecisionReason.GaveUp);
        }

        if (facts.Confidence == Core.Confidence.Low)
        {
            return new(CardDecision.Keep, DecisionReason.LowConfidence);
        }

        if (facts.Outcome == AttemptOutcome.NotApplicable)
        {
            return new(CardDecision.Keep, DecisionReason.NotEvaluated);
        }

        // Ось выбора — фонология, процесс письма её не смягчает.
        if (facts.Selection == AxisOutcome.Failed)
        {
            return new(CardDecision.Demote, DecisionReason.SelectionFailed);
        }

        bool processFailed = facts.ProcessOk == false;
        bool executionFailed = facts.Execution == AxisOutcome.Failed;
        bool wrong = facts.Outcome == AttemptOutcome.Wrong;

        if (processFailed && !ProcessErrorsHard && (executionFailed || wrong))
        {
            return new(CardDecision.Keep, DecisionReason.ProcessSoft);
        }

        if (processFailed && ProcessErrorsHard)
        {
            return new(CardDecision.Demote, DecisionReason.ProcessHard);
        }

        if (executionFailed)
        {
            return new(CardDecision.Demote, DecisionReason.ExecutionFailed);
        }

        if (wrong)
        {
            return new(CardDecision.Demote, DecisionReason.Wrong);
        }

        if (processFailed)
        {
            // Верный исход при процессной ошибке (противоречивые факты): продвигать нельзя.
            return new(CardDecision.Keep, DecisionReason.ProcessSoft);
        }

        if (facts.Outcome == AttemptOutcome.Slow)
        {
            return new(CardDecision.Keep, DecisionReason.Slow);
        }

        if (facts.HintUsed)
        {
            return new(CardDecision.Keep, DecisionReason.HintUsed);
        }

        return new(CardDecision.Advance, DecisionReason.Correct);
    }
}
