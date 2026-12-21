namespace PenForLang.Lesson.Exercises.Scenarios;

/// <summary>
/// E07 «Звук → буква» (ARCHITECTURE.md §5.5): звук буквы, письмо под диктовку (<see cref="AttemptEvaluationMode.Dictation"/>).
/// Если оценки нет (<c>U0</c>), сценарий просит один повтор сразу (<see cref="RetryNowOnce"/>).
/// </summary>
public sealed class SoundToLetterScenario(ExerciseSteps steps) : IExerciseScenario
{
    /// <inheritdoc />
    public string Code => "E07";

    /// <inheritdoc />
    public IReadOnlySet<ItemKind> Targets { get; } = new HashSet<ItemKind> { ItemKind.Letter };

    /// <inheritdoc />
    public Task<ExerciseResult> RunAsync(TaskSpec task, ExerciseContext ctx, IExerciseHost host, CancellationToken ct)
    {
        var attempts = new List<AttemptRecord>();
        return steps.GuardedAsync(task, attempts, async () =>
        {
            SoundToLetterParams p = ctx.Params.For<SoundToLetterParams>(Code);
            await host.PresentAsync(
                new PlayAudio(ScenarioKit.Keys(ExerciseAudioKeys.LetterPhoneme(task.Target.Value))), ScaffoldSpec.Guides, ct).ConfigureAwait(false);
            InkCaptureSpec spec = steps.InkSpec(task, ctx, startDot: false, ExerciseSteps.CompletionKindOf(task.Target.Kind));
            bool finished = await steps.WriteSeriesAsync(task, ctx, host, p.Attempts, spec, AttemptEvaluationMode.Dictation, attempts, ct).ConfigureAwait(false);
            return steps.Result(
                task, attempts, [.. ScenarioKit.RetryIfUnrecognized(task, attempts)],
                finished ? ExerciseEndReason.Completed : ExerciseEndReason.Interrupted);
        }, ct);
    }
}
