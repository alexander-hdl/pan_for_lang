using System.Collections.Immutable;
using System.Text.Json.Serialization;
using PenForLang.Core;
using PenForLang.Ink;
using PenForLang.Learner;
using PenForLang.Lesson.Feedback;

namespace PenForLang.Lesson.Exercises;

/// <summary>Причина окончания упражнения. «Не помню» здесь не дублируется: оно в <see cref="InkCompletion.GiveUp"/> попытки.</summary>
public enum ExerciseEndReason
{
    /// <summary>Выполнено по плану.</summary>
    Completed,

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
public sealed record InsertExercise(string ExerciseCode) : FollowUpAction;

/// <summary>Поднять уровень опоры.</summary>
public sealed record RaiseSupport : FollowUpAction;

/// <summary>Отложить элемент.</summary>
public sealed record DeferItem : FollowUpAction;

/// <summary>
/// Запись о попытке (ARCHITECTURE.md §5.3). Чернила в запись не входят: они живут в <c>SessionInkMemory</c> и сохраняются
/// <c>RecordingService</c> только при согласии (§11.2). Запись с <c>required init</c>-свойствами (рост в T0.9b не ломает вызовы).
/// </summary>
/// <remarks>
/// TODO(T0.9a): поля <c>EvaluationSummary? Summary</c> и <c>ResponseSummary? Response</c> архитектуры не включены:
/// <c>EvaluationSummary</c> выделяет T0.9b, а <c>ResponseSummary</c> архитектура нигде не определяет.
/// </remarks>
public sealed record AttemptRecord
{
    /// <summary>Задание.</summary>
    public required TaskId Task { get; init; }

    /// <summary>Номер попытки в задании.</summary>
    public required int AttemptNo { get; init; }

    /// <summary>Код упражнения.</summary>
    public required string ExerciseCode { get; init; }

    /// <summary>Цель.</summary>
    public required ItemRef Target { get; init; }

    /// <summary>Уровень опоры.</summary>
    public required SupportLevel Level { get; init; }

    /// <summary>Время начала (по <c>IClock</c>).</summary>
    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>Факты по элементам.</summary>
    public IReadOnlyList<AttemptFacts> Facts { get; init; } = [];

    /// <summary>Добавки к фактам для правил статусов, параллельно <see cref="Facts"/> (по индексу); пусто — нет.</summary>
    public IReadOnlyList<AttemptStatusExtras> Extras { get; init; } = [];

    /// <summary>Показанная обратная связь.</summary>
    public FeedbackPlan? Feedback { get; init; }

    /// <summary>Оценка не получена из-за сбоя построения фактов (а не «не распознано», U0): сервис отличает это от попытки без фактов.</summary>
    public bool FactsFailed { get; init; }

    /// <summary>Подсказка использована.</summary>
    public bool HintUsed { get; init; }

    /// <summary>Нажато «Покажи ещё раз».</summary>
    public bool ShowAgainUsed { get; init; }

    /// <summary>Число нажатий «Заново».</summary>
    public int Restarts { get; init; }

    /// <summary>Как завершена попытка письма (в том числе <see cref="InkCompletion.GiveUp"/>); <c>null</c>, если письма не было.</summary>
    public InkCompletion? Completion { get; init; }

    /// <summary>Выбранный вариант (исходный индекс) в заданиях с выбором (E14); <c>null</c> — выбора не было. Факты по нему строит сервис.</summary>
    public int? ChosenIndex { get; init; }

    /// <summary>Верен ли выбор; <c>null</c> — выбора не было.</summary>
    public bool? ChoiceCorrect { get; init; }

    /// <summary>Латентность выбора, мс (журнал; METHODOLOGY.md D51); <c>null</c> — выбора не было.</summary>
    public int? ChoiceLatencyMs { get; init; }
}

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
