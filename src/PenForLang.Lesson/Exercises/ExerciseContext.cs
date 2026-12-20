namespace PenForLang.Lesson.Exercises;

/// <summary>
/// Контекст сценария без IO (ARCHITECTURE.md §5.3): знания по целевым элементам, параметры упражнения, попытки этой сессии,
/// история подсказок, статистика пауз (FR-4), слой учебного плана.
/// </summary>
/// <remarks>
/// TODO(T0.9a): <c>ConfigSnapshot</c> (Core, T1.17) и <c>IEvaluationGateway</c> (зависит от <c>EvaluationResult</c>, T0.9b) в контекст пока не включены;
/// типы-члены ниже — заготовки без полей, их наполняет T1.25.
/// </remarks>
/// <param name="Knowledge">Знания по целевым элементам.</param>
/// <param name="Params">Числовые параметры упражнений (<c>params.json</c>).</param>
/// <param name="SessionInk">Чернила попыток этой сессии (только память).</param>
/// <param name="Hints">История подсказок.</param>
/// <param name="Pauses">Статистика пауз.</param>
/// <param name="Curriculum">Срез учебного плана.</param>
public sealed record ExerciseContext(
    KnowledgeView Knowledge,
    ExerciseParams Params,
    SessionInkMemory SessionInk,
    HintHistory Hints,
    PauseStats Pauses,
    CurriculumView Curriculum);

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
