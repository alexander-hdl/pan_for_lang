namespace PenForLang.Lesson.Exercises.Scenarios;

/// <summary>
/// E37 «Знакомство со словом» (ARCHITECTURE.md §5.5): звук слова одним голосом (повторы — из <c>params.json</c>), картинка с переводом
/// и звуком, печатное слово с анимацией, «Дальше», копия. Оценивается только ось исполнения (<see cref="ExerciseCards.ExecutionOnly"/>);
/// значение слова не оценивается, коробку значения не меняет — это забота сервиса. Обратная связь — как придёт от шва оценки.
/// </summary>
public sealed class FirstEncounterWordScenario(ExerciseSteps steps) : IExerciseScenario
{
    /// <inheritdoc />
    public string Code => "E37";

    /// <inheritdoc />
    public IReadOnlySet<ItemKind> Targets { get; } = new HashSet<ItemKind> { ItemKind.Word };

    /// <inheritdoc />
    public Task<ExerciseResult> RunAsync(TaskSpec task, ExerciseContext ctx, IExerciseHost host, CancellationToken ct)
    {
        var attempts = new List<AttemptRecord>();
        return steps.GuardedAsync(task, attempts, async () =>
        {
            FirstEncounterParams p = ctx.Params.For<FirstEncounterParams>(Code);
            var key = ExerciseAudioKeys.Word(task.Target.Value);
            for (int i = 0; i < p.AudioRepeats; i++)
            {
                await host.PresentAsync(new PlayAudio(ScenarioKit.Keys(key), VoicePolicy.Fixed), ScaffoldSpec.Guides, ct).ConfigureAwait(false);
            }

            await host.PresentAsync(
                ScenarioKit.Set(new ShowImage(task.Target, ImageTiming.AsPrompt, ShowTranslation: true), new PlayAudio(ScenarioKit.Keys(key), VoicePolicy.Fixed)),
                ScaffoldSpec.Guides, ct).ConfigureAwait(false);
            await host.PresentAsync(
                ScenarioKit.Set(
                    new ShowPrinted(task.Target, VisibleWhileWriting: true),
                    new AnimateModel(task.Target, Arrows: false, Numbers: false, LabelKey: null, HighlightJoinIndex: null, Slow: false)),
                ScaffoldSpec.Guides, ct).ConfigureAwait(false);
            await host.WaitContinueAsync(new ContinueSpec(), ct).ConfigureAwait(false);

            InkCaptureSpec spec = steps.InkSpec(task, ctx, startDot: false, CompletionKind.Word);
            for (int i = 0; i < p.CopyAttempts; i++)
            {
                AttemptRecord attempt = await steps.WriteEvaluateFeedbackAsync(task, ctx, host, spec, AttemptEvaluationMode.Copy, i + 1, ct).ConfigureAwait(false);
                attempts.Add(attempt);
                if (attempt.Completion == Ink.InkCompletion.Cancelled)
                {
                    return steps.Result(task, attempts, end: ExerciseEndReason.Interrupted);
                }
            }

            return steps.Result(task, attempts);
        }, ct);
    }
}
