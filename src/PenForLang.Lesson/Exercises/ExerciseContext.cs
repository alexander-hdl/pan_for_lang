namespace PenForLang.Lesson.Exercises;

/// <summary>
/// Контекст сценария без IO (ARCHITECTURE.md §5.3): знания по целевым элементам, параметры упражнения, попытки этой сессии,
/// история подсказок, статистика пауз (FR-4), слой учебного плана. Запись с <c>required init</c>-свойствами (рост в T0.9b не ломает вызовы).
/// </summary>
/// <remarks>
/// <c>ConfigSnapshot</c> (Core) в контекст не включён: числа завершения — <see cref="Completion"/>, их строит <see cref="CompletionConfigReader"/>.
/// TODO(T1.25→T0.9b): <c>IEvaluationGateway</c> (зависит от <c>EvaluationResult</c>) заменит узкий шов <see cref="Evaluation"/>.
/// </remarks>
public sealed record ExerciseContext
{
    /// <summary>Знания по целевым элементам.</summary>
    public required KnowledgeView Knowledge { get; init; }

    /// <summary>Числовые параметры упражнений (<c>params.json</c>).</summary>
    public required ExerciseParams Params { get; init; }

    /// <summary>Чернила попыток этой сессии (только память).</summary>
    public required SessionInkMemory SessionInk { get; init; }

    /// <summary>История подсказок.</summary>
    public required HintHistory Hints { get; init; }

    /// <summary>Статистика пауз.</summary>
    public required PauseStats Pauses { get; init; }

    /// <summary>Срез учебного плана.</summary>
    public required CurriculumView Curriculum { get; init; }

    /// <summary>Числа завершения попытки (FR-4): берутся из <c>ConfigSnapshot</c> через <see cref="CompletionConfigReader"/>.</summary>
    public required CompletionConfig Completion { get; init; }

    /// <summary>
    /// Шов оценки попытки. TODO(T1.25→T0.9b): заменить на <c>IEvaluationGateway</c>. Обязателен: «оценки нет» — решение вызывающего, а не умолчание.
    /// </summary>
    public required IAttemptEvaluationSeam Evaluation { get; init; }
}

/// <summary>
/// Срез знаний по целевым элементам задания.
/// TODO(T1.25→Learner): сейчас только задержка «по памяти» (E04); полный срез (статусы, коробки) — позже.
/// </summary>
public sealed record KnowledgeView
{
    /// <summary>Пауза между показом эталона и письмом по памяти (<c>support.memoryDelaysMs</c>, по уровню).</summary>
    public required TimeSpan DefaultMemoryDelay { get; init; }

    /// <summary>Задержка «по памяти» для цели.</summary>
    public TimeSpan MemoryDelay(ItemRef target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return DefaultMemoryDelay;
    }
}

/// <summary>Заготовка: чернила попыток текущей сессии; живут в памяти до конца сессии (поля — позже).</summary>
public sealed record SessionInkMemory;

/// <summary>Заготовка: история подсказок (поля — позже).</summary>
public sealed record HintHistory;

/// <summary>Заготовка: срез учебного плана (поля — позже).</summary>
public sealed record CurriculumView;
