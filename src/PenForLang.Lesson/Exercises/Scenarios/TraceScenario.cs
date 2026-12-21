using PenForLang.Core;

namespace PenForLang.Lesson.Exercises.Scenarios;

/// <summary>
/// E02 «Обводка» (ARCHITECTURE.md §5.5): анимация эталона один раз, затем эталон под пером; письмо 1–2 раза
/// (вторая попытка — только если в первой была ошибка). Режим оценки — <see cref="AttemptEvaluationMode.Trace"/>.
/// </summary>
public sealed class TraceScenario(ExerciseSteps steps) : IExerciseScenario
{
    private const ScaffoldKind TraceAids = ScaffoldKind.Guides | ScaffoldKind.StartDot | ScaffoldKind.Arrows | ScaffoldKind.ModelUnderPen;

    /// <inheritdoc />
    public string Code => "E02";

    /// <inheritdoc />
    public IReadOnlySet<ItemKind> Targets { get; } = new HashSet<ItemKind> { ItemKind.Letter, ItemKind.Capital, ItemKind.Pair };

    /// <inheritdoc />
    public Task<ExerciseResult> RunAsync(TaskSpec task, ExerciseContext ctx, IExerciseHost host, CancellationToken ct)
    {
        var attempts = new List<AttemptRecord>();
        return steps.GuardedAsync(task, attempts, async () =>
        {
            TraceParams p = ctx.Params.For<TraceParams>(Code);
            var scaffold = new ScaffoldSpec(TraceAids);
            await host.PresentAsync(
                new AnimateModel(task.Target, Arrows: true, Numbers: true, LabelKey: null, HighlightJoinIndex: null, Slow: false),
                scaffold, ct).ConfigureAwait(false);
            await host.PresentAsync(new ShowModel(task.Target, ModelPosition.UnderPen), scaffold, ct).ConfigureAwait(false);
            InkCaptureSpec spec = steps.InkSpec(task, ctx, startDot: true, ExerciseSteps.CompletionKindOf(task.Target.Kind)) with { Scaffold = scaffold };
            bool finished = await steps.WriteSeriesAsync(task, ctx, host, p.Attempts, spec, AttemptEvaluationMode.Trace, attempts, ct).ConfigureAwait(false);
            return steps.Result(task, attempts, end: finished ? ExerciseEndReason.Completed : ExerciseEndReason.Interrupted);
        }, ct);
    }
}
