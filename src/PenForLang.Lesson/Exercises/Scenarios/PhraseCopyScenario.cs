namespace PenForLang.Lesson.Exercises.Scenarios;

/// <summary>E21 «Фраза: прочитай → напиши» (ARCHITECTURE.md §5.5): печатная фраза видна, письмо в несколько строк, режим <see cref="AttemptEvaluationMode.Copy"/>.</summary>
public sealed class PhraseCopyScenario(ExerciseSteps steps) : IExerciseScenario
{
    /// <inheritdoc />
    public string Code => "E21";

    /// <inheritdoc />
    public IReadOnlySet<ItemKind> Targets { get; } = new HashSet<ItemKind> { ItemKind.Phrase };

    /// <inheritdoc />
    public Task<ExerciseResult> RunAsync(TaskSpec task, ExerciseContext ctx, IExerciseHost host, CancellationToken ct)
    {
        var attempts = new List<AttemptRecord>();
        return steps.GuardedAsync(task, attempts, async () =>
        {
            PhraseCopyParams p = ctx.Params.For<PhraseCopyParams>(Code);
            var scaffold = new ScaffoldSpec(ScaffoldKind.Guides, p.Lines);
            await host.PresentAsync(new ShowPrinted(task.Target, VisibleWhileWriting: true), scaffold, ct).ConfigureAwait(false);
            InkCaptureSpec spec = steps.InkSpec(task, ctx, startDot: false, CompletionKind.Phrase) with { Scaffold = scaffold };
            bool finished = await steps.WriteSeriesAsync(task, ctx, host, p.Attempts, spec, AttemptEvaluationMode.Copy, attempts, ct).ConfigureAwait(false);
            return steps.Result(task, attempts, end: finished ? ExerciseEndReason.Completed : ExerciseEndReason.Interrupted);
        }, ct);
    }
}
