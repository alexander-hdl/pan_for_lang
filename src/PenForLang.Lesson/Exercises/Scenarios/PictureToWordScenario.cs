using PenForLang.Ink;
using PenForLang.Lesson.Feedback;

namespace PenForLang.Lesson.Exercises.Scenarios;

/// <summary>
/// E39 «Картинка → слово прописью» (ARCHITECTURE.md §5.5): картинка с переводом (на ступени 2 — первые n букв), письмо ×1 без таймера
/// с кнопкой «Не помню», режим <see cref="AttemptEvaluationMode.Dictation"/>. «Не помню» и ошибка — <see cref="FeedbackPolicyKind.RevealAnswer"/>
/// (слово и его звук; это ответ, а не подсказка) и <see cref="Requeue"/>; нет оценки (<c>U0</c>) — один повтор сразу.
/// </summary>
public sealed class PictureToWordScenario(ExerciseSteps steps) : IExerciseScenario
{
    private static readonly RevealAnswerPlan Reveal = new(ShowWord: true, PlaySound: true, ShowPicture: false, ShowTranslation: false);

    /// <inheritdoc />
    public string Code => "E39";

    /// <inheritdoc />
    public IReadOnlySet<ItemKind> Targets { get; } = new HashSet<ItemKind> { ItemKind.Word };

    /// <inheritdoc />
    public Task<ExerciseResult> RunAsync(TaskSpec task, ExerciseContext ctx, IExerciseHost host, CancellationToken ct)
    {
        var attempts = new List<AttemptRecord>();
        return steps.GuardedAsync(task, attempts, async () =>
        {
            PictureToWordParams p = ctx.Params.For<PictureToWordParams>(Code);
            var parts = new List<StimulusSpec> { new ShowImage(task.Target, ImageTiming.AsPrompt, ShowTranslation: true) };
            if (p.FirstLetters > 0)
            {
                parts.Add(new ShowPrinted(task.Target, VisibleWhileWriting: true, FirstLetters: p.FirstLetters));
            }

            await host.PresentAsync(ScenarioKit.Set([.. parts]), ScaffoldSpec.Guides, ct).ConfigureAwait(false);
            CompletionPolicy policy = CompletionPolicy.ForWord(ctx.Pauses, ctx.Completion) with { Timer = null, AllowGiveUp = true };
            InkCaptureSpec spec = steps.InkSpec(task, startDot: false, policy, multiline: false);
            AttemptRecord attempt = await steps.WriteEvaluateFeedbackAsync(task, ctx, host, spec, AttemptEvaluationMode.Dictation, 1, ct).ConfigureAwait(false);
            if (attempt.Completion == InkCompletion.Cancelled)
            {
                attempts.Add(attempt);
                return steps.Result(task, attempts, end: ExerciseEndReason.Interrupted);
            }

            var followUps = new List<FollowUpAction>();
            if (attempt.Completion == InkCompletion.GiveUp || ScenarioKit.HasWrong(attempt))
            {
                if (attempt.Feedback is not { Policy: FeedbackPolicyKind.RevealAnswer })
                {
                    var plan = new FeedbackPlan(FeedbackPolicyKind.RevealAnswer, null, [], null, Reveal, []);
                    await host.ShowFeedbackAsync(plan, ct).ConfigureAwait(false);
                    attempt = attempt with { Feedback = plan };
                }

                followUps.Add(new Requeue(p.RequeueMin, p.RequeueMax));
            }

            attempts.Add(attempt);
            followUps.AddRange(ScenarioKit.RetryIfUnrecognized(task, attempts));
            return steps.Result(task, attempts, followUps);
        }, ct);
    }
}
