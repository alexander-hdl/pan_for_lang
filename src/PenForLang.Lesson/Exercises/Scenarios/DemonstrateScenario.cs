namespace PenForLang.Lesson.Exercises.Scenarios;

/// <summary>E01 «Демонстрация»: анимация эталона и печатное написание одним стимулом, затем «Дальше» (ARCHITECTURE.md §5.5). Образец T1.25.</summary>
public sealed class DemonstrateScenario(ExerciseSteps steps) : IExerciseScenario
{
    /// <inheritdoc />
    public string Code => "E01";

    /// <inheritdoc />
    public IReadOnlySet<ItemKind> Targets { get; } = new HashSet<ItemKind> { ItemKind.Letter, ItemKind.Capital, ItemKind.Pair };

    /// <inheritdoc />
    public async Task<ExerciseResult> RunAsync(TaskSpec task, ExerciseContext ctx, IExerciseHost host, CancellationToken ct)
    {
        try
        {
            await steps.DemonstrateAsync(task, host, ct).ConfigureAwait(false);
            return steps.Result(task, []);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return steps.Result(task, [], end: ExerciseEndReason.Interrupted);
        }
    }
}
