namespace PenForLang.Lesson.Exercises.Scenarios;

/// <summary>
/// E16 «Диктант слова» (ARCHITECTURE.md §5.5): звук слова (голоса чередуются, есть «ещё раз»), письмо ×1 в режиме
/// <see cref="AttemptEvaluationMode.Dictation"/>; политика обратной связи приходит в задании (<see cref="FeedbackPolicyKind.StopOnly"/>).
/// Нет оценки (<c>U0</c>) — просьба об одном повторе сразу; ошибка — <see cref="Requeue"/> (диапазон из <c>params.json</c>).
/// </summary>
public sealed class DictationScenario(ExerciseSteps steps) : IExerciseScenario
{
    /// <inheritdoc />
    public string Code => "E16";

    /// <inheritdoc />
    public IReadOnlySet<ItemKind> Targets { get; } = new HashSet<ItemKind> { ItemKind.Word };

    /// <inheritdoc />
    public Task<ExerciseResult> RunAsync(TaskSpec task, ExerciseContext ctx, IExerciseHost host, CancellationToken ct)
    {
        var attempts = new List<AttemptRecord>();
        return steps.GuardedAsync(task, attempts, async () =>
        {
            DictationParams p = ctx.Params.For<DictationParams>(Code);
            await host.PresentAsync(
                new PlayAudio(ScenarioKit.Keys(ExerciseAudioKeys.Word(task.Target.Value)), VoicePolicy.Rotate, ReplayButton: true),
                ScaffoldSpec.Guides, ct).ConfigureAwait(false);
            InkCaptureSpec spec = steps.InkSpec(task, ctx, startDot: false, CompletionKind.Word);
            bool finished = await steps.WriteSeriesAsync(task, ctx, host, new AttemptRange(1, 1), spec, AttemptEvaluationMode.Dictation, attempts, ct).ConfigureAwait(false);

            var followUps = new List<FollowUpAction>(ScenarioKit.RetryIfUnrecognized(task, attempts));
            if (attempts.Any(ScenarioKit.HasWrong))
            {
                followUps.Add(new Requeue(p.RequeueMin, p.RequeueMax));
            }

            return steps.Result(task, attempts, followUps, finished ? ExerciseEndReason.Completed : ExerciseEndReason.Interrupted);
        }, ct);
    }
}
