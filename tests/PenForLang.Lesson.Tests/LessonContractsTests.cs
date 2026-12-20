using System.Collections.Immutable;
using System.Text.Json;
using PenForLang.Core;
using PenForLang.Learner;
using PenForLang.Lesson;
using PenForLang.Lesson.Exercises;
using PenForLang.Lesson.Feedback;

namespace PenForLang.Lesson.Tests;

/// <summary>Контракты Lesson: round-trip DTO (R7) и аддитивные изменения v1.3.</summary>
public class LessonContractsTests
{
    private static readonly JsonSerializerOptions Options = LessonJsonContext.Default.Options;

    private static T RoundTrip<T>(T value, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info, out string json)
    {
        json = JsonSerializer.Serialize(value, info);
        T back = JsonSerializer.Deserialize(json, info)!;
        Assert.Equal(json, JsonSerializer.Serialize(back, info));
        return back;
    }

    [Fact]
    public void TaskSpec_RoundTrips()
    {
        var spec = new TaskSpec(new TaskId(7), "E37", new ItemRef(ItemKind.Word, "cat", new StyleId("zaner-bloser")),
            SupportLevel.L3, ScenarioMode.FirstEncounter, FeedbackPolicyKind.RevealAnswer, InstantCues: false,
            MeasurementOnly: false, Handedness.Left, ExperimentConditions.None, Seed: ulong.MaxValue, TaskOrigin.FirstEncounter);

        TaskSpec back = RoundTrip(spec, LessonJsonContext.Default.TaskSpec, out string json);

        Assert.Equal(ulong.MaxValue, back.Seed);
        Assert.Equal(new StyleId("zaner-bloser"), back.Target.Style);
        Assert.Contains("\"RevealAnswer\"", json);
    }

    [Fact]
    public void StimulusSpec_V13Additions_RoundTripPolymorphically()
    {
        StimulusSpec image = new ShowImage("media/cat.webp", ImageTiming.AsPrompt, "кот");
        StimulusSpec audio = new PlayAudio(["word/cat#v1", "word/cat#v1"], VoicePolicy.Fixed);
        StimulusSpec printed = new ShowPrinted(new ItemRef(ItemKind.Word, "cat", null), VisibleWhileWriting: true, FirstLetters: 2);

        ShowImage backImage = Assert.IsType<ShowImage>(RoundTrip(image, LessonJsonContext.Default.StimulusSpec, out _));
        PlayAudio backAudio = Assert.IsType<PlayAudio>(RoundTrip(audio, LessonJsonContext.Default.StimulusSpec, out _));
        ShowPrinted backPrinted = Assert.IsType<ShowPrinted>(RoundTrip(printed, LessonJsonContext.Default.StimulusSpec, out _));

        Assert.Equal(ImageTiming.AsPrompt, backImage.When);
        Assert.Equal("кот", backImage.Caption);
        Assert.Equal(VoicePolicy.Fixed, backAudio.Voice);
        Assert.Equal(2, backPrinted.FirstLetters);
    }

    [Fact]
    public void PlayAudio_DefaultsToRotate_ShowImageCaptionOptional()
    {
        Assert.Equal(VoicePolicy.Rotate, new PlayAudio(["k"]).Voice);
        Assert.Null(new ShowImage("p", ImageTiming.AfterAnswer).Caption);
    }

    [Fact]
    public void FeedbackPlan_WithRevealAnswerAndFollowUps_RoundTrips()
    {
        var plan = new FeedbackPlan(FeedbackPolicyKind.RevealAnswer, null,
            [new FeedbackHighlight(HighlightSurface.Model, 1, null)], null,
            new RevealAnswerPlan(ShowWord: true, PlaySound: true, ShowPicture: true, ShowTranslation: true),
            [new Requeue(2, 4), new InsertExercise("E32"), new RetryNowOnce()]);

        FeedbackPlan back = RoundTrip(plan, LessonJsonContext.Default.FeedbackPlan, out _);

        Assert.NotNull(back.Reveal);
        Assert.Equal(3, back.FollowUps.Length);
        Assert.IsType<Requeue>(back.FollowUps[0]);
        Assert.Equal("E32", Assert.IsType<InsertExercise>(back.FollowUps[1]).ExerciseCode);
    }

    [Fact]
    public void CompletionPolicy_AllowGiveUpDefaultsToFalse_TimerMayBeNull()
    {
        var policy = new CompletionPolicy(CompletionKind.Word, TimeSpan.FromSeconds(3), 0.8, true,
            TimeSpan.FromSeconds(6), 0.5, true, true, Timer: null);

        Assert.False(policy.AllowGiveUp);
        CompletionPolicy back = RoundTrip(policy with { AllowGiveUp = true }, LessonJsonContext.Default.CompletionPolicy, out _);
        Assert.True(back.AllowGiveUp);
        Assert.Null(back.Timer);
    }

    [Fact]
    public void ExerciseResult_RoundTrips_WithFacts()
    {
        var facts = new AttemptFacts(new ItemId("word/cat"), CardKind.WriteWord, "E16", SupportLevel.L0, null, null, null,
            AttemptOutcome.Correct, AxisOutcome.Ok, AxisOutcome.Ok, Implicit: false, MeasurementOnly: false, true, 900, 5000,
            HintUsed: false, GaveUp: false, ExperimentConditions.None);
        var attempt = new AttemptRecord(new TaskId(1), 1, "E16", new ItemRef(ItemKind.Word, "cat", null), SupportLevel.L0,
            new DateTimeOffset(2026, 1, 5, 10, 0, 0, TimeSpan.Zero), [facts], null, false, false, 0, null);
        var result = new ExerciseResult(new TaskId(1), [attempt], ExerciseEndReason.Completed, [new DeferItem()]);

        ExerciseResult back = RoundTrip(result, LessonJsonContext.Default.ExerciseResult, out _);

        Assert.Single(back.Attempts);
        Assert.Equal(CardKind.WriteWord, back.Attempts[0].Facts[0].Card);
        Assert.IsType<DeferItem>(back.FollowUps[0]);
    }

    [Fact]
    public void ScaffoldSpec_Guides_IsFlagsValue() =>
        Assert.True(ScaffoldSpec.Guides.Kinds.HasFlag(ScaffoldKind.Guides));

    [Fact]
    public void ChoiceSpec_RoundTrips()
    {
        var spec = new ChoiceSpec([new ChoiceOption(ChoiceOptionKind.Picture, "a.webp"), new ChoiceOption(ChoiceOptionKind.Picture, "b.webp")], 1, true);
        ChoiceSpec back = RoundTrip(spec, LessonJsonContext.Default.ChoiceSpec, out _);
        Assert.Equal(1, back.CorrectIndex);
    }

    [Fact]
    public void Contracts_AreImplementableByTestDoubles()
    {
        IExerciseScenario scenario = new StubScenario();
        Assert.Equal("E99", scenario.Code);
        Assert.Contains(ItemKind.Letter, scenario.Targets);
    }

    private sealed class StubScenario : IExerciseScenario
    {
        public string Code => "E99";

        public IReadOnlySet<ItemKind> Targets { get; } = new HashSet<ItemKind> { ItemKind.Letter };

        public Task<ExerciseResult> RunAsync(TaskSpec task, ExerciseContext ctx, IExerciseHost host, CancellationToken ct) =>
            Task.FromResult(new ExerciseResult(task.Id, [], ExerciseEndReason.Completed, []));
    }
}
