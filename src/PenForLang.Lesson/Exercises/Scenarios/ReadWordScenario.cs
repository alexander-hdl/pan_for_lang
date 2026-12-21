using System.Collections.Immutable;

namespace PenForLang.Lesson.Exercises.Scenarios;

/// <summary>
/// E14 «Чтение печатного слова» (ARCHITECTURE.md §5.5): печатное слово → выбор перевода из <c>OptionCount</c> текстовых вариантов.
/// Верный вариант и дистракторы берутся из <see cref="CurriculumView"/> (строит тот, кто формирует задание); верный стоит первым, порядок для
/// ребёнка перемешивает хост по seed задания. После ответа — звук и картинка слова. Факты по выбору строит сервис из
/// <see cref="AttemptRecord.ChosenIndex"/>, <see cref="AttemptRecord.ChoiceCorrect"/> и <see cref="AttemptRecord.ChoiceLatencyMs"/>.
/// Ошибка — <see cref="Requeue"/>.
/// </summary>
public sealed class ReadWordScenario(ExerciseSteps steps) : IExerciseScenario
{
    /// <summary>Индекс верного варианта в исходном порядке (до перемешивания).</summary>
    private const int CorrectIndex = 0;

    /// <inheritdoc />
    public string Code => "E14";

    /// <inheritdoc />
    public IReadOnlySet<ItemKind> Targets { get; } = new HashSet<ItemKind> { ItemKind.Word };

    /// <inheritdoc />
    public Task<ExerciseResult> RunAsync(TaskSpec task, ExerciseContext ctx, IExerciseHost host, CancellationToken ct)
    {
        var attempts = new List<AttemptRecord>();
        return steps.GuardedAsync(task, attempts, async () =>
        {
            ReadWordParams p = ctx.Params.For<ReadWordParams>(Code);
            ChoiceSpec choice = BuildChoice(task, ctx, p);
            await host.PresentAsync(new ShowPrinted(task.Target, VisibleWhileWriting: true), ScaffoldSpec.Guides, ct).ConfigureAwait(false);
            DateTimeOffset startedAt = steps.Now;
            ChoiceResponse response = await host.CaptureChoiceAsync(choice, ct).ConfigureAwait(false);
            bool correct = response.SelectedIndex == choice.CorrectIndex;
            await host.PresentAsync(
                ScenarioKit.Set(
                    new ShowImage(task.Target, ImageTiming.AfterAnswer),
                    new PlayAudio(ScenarioKit.Keys(ExerciseAudioKeys.Word(task.Target.Value)), VoicePolicy.Fixed)),
                ScaffoldSpec.Guides, ct).ConfigureAwait(false);
            attempts.Add(new AttemptRecord
            {
                Task = task.Id,
                AttemptNo = 1,
                ExerciseCode = task.ExerciseCode,
                Target = task.Target,
                Level = task.Level,
                StartedAt = startedAt,
                ChosenIndex = response.SelectedIndex,
                ChoiceCorrect = correct,
                ChoiceLatencyMs = response.LatencyMs,
            });
            var followUps = new List<FollowUpAction>();
            if (!correct)
            {
                followUps.Add(new Requeue(p.RequeueMin, p.RequeueMax));
            }

            return steps.Result(task, attempts, followUps);
        }, ct);
    }

    private static ChoiceSpec BuildChoice(TaskSpec task, ExerciseContext ctx, ReadWordParams p)
    {
        string correct = ctx.Curriculum.CorrectOption(task.Target)
            ?? throw new InvalidOperationException($"E14: the curriculum view has no choice options for word '{task.Target.Value}'.");
        IReadOnlyList<string> distractors = ctx.Curriculum.Distractors(task.Target);
        int needed = p.OptionCount - 1;
        if (distractors.Count < needed)
        {
            throw new InvalidOperationException(
                $"E14: word '{task.Target.Value}' has {distractors.Count} distractors, {needed} are needed.");
        }

        ImmutableArray<ChoiceOption> options =
        [
            new ChoiceOption(ChoiceOptionKind.Text, correct),
            .. distractors.Take(needed).Select(d => new ChoiceOption(ChoiceOptionKind.Text, d)),
        ];
        return new ChoiceSpec(options, CorrectIndex, ShuffleBySeed: true);
    }
}
