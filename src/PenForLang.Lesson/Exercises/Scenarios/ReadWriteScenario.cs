namespace PenForLang.Lesson.Exercises.Scenarios;

/// <summary>E15 «Прочитай → напиши» (ARCHITECTURE.md §5.5): печатное слово остаётся видимым, письмо ×1 в режиме <see cref="AttemptEvaluationMode.Copy"/>.</summary>
public sealed class ReadWriteScenario(ExerciseSteps steps) : IExerciseScenario
{
    /// <inheritdoc />
    public string Code => "E15";

    /// <inheritdoc />
    public IReadOnlySet<ItemKind> Targets { get; } = new HashSet<ItemKind> { ItemKind.Word };

    /// <inheritdoc />
    public Task<ExerciseResult> RunAsync(TaskSpec task, ExerciseContext ctx, IExerciseHost host, CancellationToken ct)
    {
        var attempts = new List<AttemptRecord>();
        return steps.GuardedAsync(task, attempts, async () =>
        {
            ReadWriteParams p = ctx.Params.For<ReadWriteParams>(Code);
            await host.PresentAsync(new ShowPrinted(task.Target, VisibleWhileWriting: true), ScaffoldSpec.Guides, ct).ConfigureAwait(false);
            InkCaptureSpec spec = steps.InkSpec(task, ctx, startDot: false, CompletionKind.Word);
            bool finished = await steps.WriteSeriesAsync(task, ctx, host, p.Attempts, spec, AttemptEvaluationMode.Copy, attempts, ct).ConfigureAwait(false);
            return steps.Result(task, attempts, end: finished ? ExerciseEndReason.Completed : ExerciseEndReason.Interrupted);
        }, ct);
    }
}
