using PenForLang.Ink;
using PenForLang.Learner;
using PenForLang.Lesson.Feedback;

namespace PenForLang.Lesson.Exercises;

/// <summary>
/// Режим оценки попытки. TODO(T1.25→T0.9b): заменяется <c>EvaluationMode</c> из <c>Evaluation.Abstractions</c>.
/// </summary>
public enum AttemptEvaluationMode
{
    /// <summary>Обводка.</summary>
    Trace,

    /// <summary>Копия с эталоном.</summary>
    Copy,

    /// <summary>По памяти.</summary>
    Memory,

    /// <summary>Под диктовку.</summary>
    Dictation,
}

/// <summary>
/// Итог оценки одной попытки для сценария: факты по элементам и план обратной связи (§4.1, шаги оценки и обратной связи).
/// TODO(T1.25→T0.9b): заменяется <c>EvaluationResult</c> и пайплайном <c>AttemptFactsBuilder</c> → <c>FeedbackPlanner</c>.
/// </summary>
/// <param name="Facts">Факты по элементам (пусто — оценки нет).</param>
/// <param name="Feedback">План обратной связи; <c>null</c> — показывать нечего.</param>
public sealed record AttemptAssessment(IReadOnlyList<AttemptFacts> Facts, FeedbackPlan? Feedback)
{
    /// <summary>
    /// Добавки к фактам (форма, режим, стоп-ошибка…) параллельно <see cref="Facts"/>, по индексу. Пусто — добавок нет,
    /// и потребитель берёт значения по умолчанию.
    /// </summary>
    public IReadOnlyList<AttemptStatusExtras> Extras { get; init; } = [];

    /// <summary>
    /// Построение фактов не удалось (исключение сборщика): оценка не получена из-за сбоя, а не потому, что оценщик не распознал попытку (<c>U0</c>).
    /// Фактов нет, как и у <see cref="None"/>; сервис различает эти случаи по признаку.
    /// </summary>
    public bool FactsFailed { get; init; }

    /// <summary>Оценки нет.</summary>
    public static AttemptAssessment None { get; } = new([], null);
}

/// <summary>
/// Узкий шов оценки: вызов уходит в <c>Application</c> (§5.3), оценщика в <c>Lesson</c> пока нет.
/// TODO(T1.25→T0.9b): заменить на <c>IEvaluationGateway</c>.
/// </summary>
public interface IAttemptEvaluationSeam
{
    /// <summary>Оценивает попытку письма.</summary>
    Task<AttemptAssessment> AssessAsync(TaskSpec task, InkAttempt ink, AttemptEvaluationMode mode, CancellationToken ct);
}

/// <summary>
/// Ожидание сценария (пауза «по памяти» и т. п.). Домену запрещены системные часы, поэтому ожидание — порт:
/// в приложении реализует композиция, в тестах — мгновенная реализация <c>Testing</c>.
/// </summary>
public interface IExerciseDelay
{
    /// <summary>Ждёт указанное время.</summary>
    Task DelayAsync(TimeSpan duration, CancellationToken ct);
}
