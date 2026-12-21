namespace PenForLang.Lesson.Exercises.Scenarios;

/// <summary>
/// E03 «Копия с моделью над строкой» (ARCHITECTURE.md §5.5): эталон над строкой, письмо 2–3 раза до первой чистой попытки.
/// Режим оценки — <see cref="AttemptEvaluationMode.Copy"/>.
/// </summary>
public sealed class CopyScenario(ExerciseSteps steps) : IExerciseScenario
{
    private const ScaffoldKind CopyAids = ScaffoldKind.Guides | ScaffoldKind.ModelAbove;

    /// <inheritdoc />
    public string Code => "E03";

    /// <inheritdoc />
    public IReadOnlySet<ItemKind> Targets { get; } = new HashSet<ItemKind> { ItemKind.Letter, ItemKind.Capital, ItemKind.Pair, ItemKind.Word };

    /// <inheritdoc />
    public Task<ExerciseResult> RunAsync(TaskSpec task, ExerciseContext ctx, IExerciseHost host, CancellationToken ct)
    {
        var attempts = new List<AttemptRecord>();
        return steps.GuardedAsync(task, attempts, async () =>
        {
            CopyParams p = ctx.Params.For<CopyParams>(Code);
            var scaffold = new ScaffoldSpec(CopyAids);
            await host.PresentAsync(new ShowModel(task.Target, ModelPosition.AboveLine), scaffold, ct).ConfigureAwait(false);
            InkCaptureSpec spec = steps.InkSpec(task, ctx, startDot: false, ExerciseSteps.CompletionKindOf(task.Target.Kind)) with { Scaffold = scaffold };
            bool finished = await steps.WriteSeriesAsync(task, ctx, host, p.Attempts, spec, AttemptEvaluationMode.Copy, attempts, ct).ConfigureAwait(false);
            return steps.Result(task, attempts, end: finished ? ExerciseEndReason.Completed : ExerciseEndReason.Interrupted);
        }, ct);
    }
}
