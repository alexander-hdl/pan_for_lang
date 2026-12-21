namespace PenForLang.Lesson.Exercises;

/// <summary>
/// Сценарий упражнения (ARCHITECTURE.md §5.1, §5.3): C#-класс, вызывающий примитивы <see cref="IExerciseHost"/>.
/// Каждому коду каталога (42 кода, E01–E41 и E14a) соответствует один зарегистрированный сценарий.
/// </summary>
public interface IExerciseScenario
{
    /// <summary>Код упражнения, например <c>E04</c>.</summary>
    string Code { get; }

    /// <summary>Виды целей, с которыми сценарий работает.</summary>
    IReadOnlySet<ItemKind> Targets { get; }

    /// <summary>Выполняет упражнение.</summary>
    Task<ExerciseResult> RunAsync(TaskSpec task, ExerciseContext ctx, IExerciseHost host, CancellationToken ct);
}
