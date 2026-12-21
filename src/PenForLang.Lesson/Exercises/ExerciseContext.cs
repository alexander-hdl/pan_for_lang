namespace PenForLang.Lesson.Exercises;

/// <summary>
/// Контекст сценария без IO (ARCHITECTURE.md §5.3): знания по целевым элементам, параметры упражнения, попытки этой сессии,
/// история подсказок, статистика пауз (FR-4), слой учебного плана. Запись с <c>required init</c>-свойствами (рост в T0.9b не ломает вызовы).
/// </summary>
/// <remarks>
/// TODO(T0.9a): <c>ConfigSnapshot</c> (Core, T1.17) и <c>IEvaluationGateway</c> (зависит от <c>EvaluationResult</c>, T0.9b) в контекст пока не включены;
/// типы-члены ниже — заготовки без полей, их наполняет T1.25.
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
}

/// <summary>Заготовка: срез знаний по целевым элементам задания (поля — T1.25).</summary>
public sealed record KnowledgeView;

/// <summary>Заготовка: параметры упражнений из <c>content/exercises/params.json</c> (поля — T1.25).</summary>
public sealed record ExerciseParams;

/// <summary>Заготовка: чернила попыток текущей сессии; живут в памяти до конца сессии (поля — T1.25).</summary>
public sealed record SessionInkMemory;

/// <summary>Заготовка: история подсказок (поля — T1.25).</summary>
public sealed record HintHistory;

/// <summary>Заготовка: статистика пауз ребёнка для политики завершения FR-4 (поля — T1.25).</summary>
public sealed record PauseStats;

/// <summary>Заготовка: срез учебного плана (поля — T1.25).</summary>
public sealed record CurriculumView;
