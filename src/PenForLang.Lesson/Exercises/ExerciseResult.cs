using System.Collections.Immutable;
using System.Text.Json.Serialization;
using PenForLang.Core;
using PenForLang.Ink;
using PenForLang.Learner;
using PenForLang.Lesson.Feedback;

namespace PenForLang.Lesson.Exercises;

/// <summary>Причина окончания упражнения.</summary>
public enum ExerciseEndReason
{
    /// <summary>Выполнено по плану.</summary>
    Completed,

    /// <summary>Ребёнок нажал «Не помню» (E39).</summary>
    GaveUp,

    /// <summary>Прервано (устройство потеряно, пауза, отмена).</summary>
    Interrupted,
}

/// <summary>Последующее действие, о котором сценарий просит планировщик (ARCHITECTURE.md §5.3).</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "action")]
[JsonDerivedType(typeof(Requeue), "requeue")]
[JsonDerivedType(typeof(RetryNowOnce), "retryNowOnce")]
[JsonDerivedType(typeof(InsertExercise), "insertExercise")]
[JsonDerivedType(typeof(RaiseSupport), "raiseSupport")]
[JsonDerivedType(typeof(DeferItem), "deferItem")]
public abstract record FollowUpAction;

/// <summary>Повторить элемент через несколько заданий (диапазон — в <c>params.json</c>, у сценария «2–4»).</summary>
/// <param name="MinTasks">Не раньше чем через столько заданий.</param>
/// <param name="MaxTasks">Не позже чем через столько заданий.</param>
public sealed record Requeue(int MinTasks, int MaxTasks) : FollowUpAction;

/// <summary>Один повтор сразу (после <c>U0</c>).</summary>
public sealed record RetryNowOnce : FollowUpAction;

/// <summary>Вставить упражнение (<c>E18</c>, <c>E06</c>, <c>E10</c>, <c>E32</c>).</summary>
/// <param name="ExerciseCode">Код вставляемого упражнения.</param>
public sealed record InsertExercise(string ExerciseCode) : FollowUpAction;

/// <summary>Поднять уровень опоры.</summary>
public sealed record RaiseSupport : FollowUpAction;

/// <summary>Отложить элемент.</summary>
public sealed record DeferItem : FollowUpAction;

/// <summary>
/// Запись о попытке (ARCHITECTURE.md §5.3). Чернила в запись не входят: они живут в <c>SessionInkMemory</c> и сохраняются
/// <c>RecordingService</c> только при согласии (§11.2).
/// </summary>
/// <remarks>
/// TODO(T0.9a): поля <c>EvaluationSummary? Summary</c> и <c>ResponseSummary? Response</c> архитектуры не включены:
/// <c>EvaluationSummary</c> выделяет T0.9b, а <c>ResponseSummary</c> архитектура нигде не определяет.
/// </remarks>
/// <param name="Task">Задание.</param>
/// <param name="AttemptNo">Номер попытки в задании.</param>
/// <param name="ExerciseCode">Код упражнения.</param>
/// <param name="Target">Цель.</param>
/// <param name="Level">Уровень опоры.</param>
/// <param name="StartedAt">Время начала (по <c>IClock</c>).</param>
/// <param name="Facts">Факты по элементам.</param>
/// <param name="Feedback">Показанная обратная связь.</param>
/// <param name="HintUsed">Подсказка использована.</param>
/// <param name="ShowAgainUsed">Нажато «Покажи ещё раз».</param>
/// <param name="Restarts">Число нажатий «Заново».</param>
/// <param name="Completion">Как завершена попытка письма; <c>null</c>, если письма не было.</param>
public sealed record AttemptRecord(
    TaskId Task,
    int AttemptNo,
    string ExerciseCode,
    ItemRef Target,
    SupportLevel Level,
    DateTimeOffset StartedAt,
    IReadOnlyList<AttemptFacts> Facts,
    FeedbackPlan? Feedback,
    bool HintUsed,
    bool ShowAgainUsed,
    int Restarts,
    InkCompletion? Completion);

/// <summary>Результат упражнения: попытки, причина окончания и просьбы к планировщику.</summary>
/// <param name="Task">Задание.</param>
/// <param name="Attempts">Попытки.</param>
/// <param name="End">Причина окончания.</param>
/// <param name="FollowUps">Просьбы к планировщику.</param>
public sealed record ExerciseResult(
    TaskId Task,
    IReadOnlyList<AttemptRecord> Attempts,
    ExerciseEndReason End,
    IReadOnlyList<FollowUpAction> FollowUps);
