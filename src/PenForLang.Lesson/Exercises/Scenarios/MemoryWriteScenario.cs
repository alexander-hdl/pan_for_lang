namespace PenForLang.Lesson.Exercises.Scenarios;

/// <summary>
/// E04 «Посмотри — запомни — пиши» (ARCHITECTURE.md §5.4): эталон мигает, пауза «по памяти», письмо, эталон над строкой для сравнения.
/// Числа — из <c>params.json</c> (<see cref="MemoryParams"/>).
/// </summary>
public sealed class MemoryWriteScenario(ExerciseSteps steps) : IExerciseScenario
{
    /// <inheritdoc />
    public string Code => "E04";

    /// <inheritdoc />
    public IReadOnlySet<ItemKind> Targets { get; } = new HashSet<ItemKind> { ItemKind.Letter, ItemKind.Capital, ItemKind.Pair };

    /// <inheritdoc />
    public async Task<ExerciseResult> RunAsync(TaskSpec task, ExerciseContext ctx, IExerciseHost host, CancellationToken ct)
    {
        MemoryParams p = ctx.Params.For<MemoryParams>(Code);
        var attempts = new List<AttemptRecord>();
        try
        {
            return await RunAttemptsAsync(task, ctx, host, p, attempts, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return steps.Result(task, attempts, end: ExerciseEndReason.Interrupted);   // отмена урока = прерывание; прочие исключения — ошибки
        }
    }

    private async Task<ExerciseResult> RunAttemptsAsync(
        TaskSpec task, ExerciseContext ctx, IExerciseHost host, MemoryParams p, List<AttemptRecord> attempts, CancellationToken ct)
    {
        for (int i = 0; i < p.Attempts.Max && !steps.PolicySaysStop(attempts, p.Attempts.Min, ctx); i++)
        {
            await host.PresentAsync(new ShowModel(task.Target, ModelPosition.Flash, p.FlashMs), ScaffoldSpec.Guides, ct).ConfigureAwait(false);
            await steps.WaitAsync(ctx.Knowledge.MemoryDelay(task.Target), ct).ConfigureAwait(false);
            InkCaptureSpec spec = steps.InkSpec(task, ctx, startDot: task.Level == Core.SupportLevel.L2, CompletionKind.Letter);
            AttemptRecord attempt = await steps.WriteEvaluateFeedbackAsync(task, ctx, host, spec, AttemptEvaluationMode.Memory, i + 1, ct).ConfigureAwait(false);
            attempts.Add(attempt);
            if (attempt.Completion == Ink.InkCompletion.Cancelled)
            {
                return steps.Result(task, attempts, end: ExerciseEndReason.Interrupted);   // прерывание упражнения или потеря устройства
            }

            await host.PresentAsync(new ShowModel(task.Target, ModelPosition.AboveLine, CompareWithLast: true), ScaffoldSpec.Guides, ct).ConfigureAwait(false);
        }

        return steps.Result(task, attempts);
    }
}
