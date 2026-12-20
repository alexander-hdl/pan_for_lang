using System.Collections.Immutable;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using PenForLang.Core;
using PenForLang.Ink;
using PenForLang.Learner;
using PenForLang.Lesson;
using PenForLang.Lesson.Exercises;
using PenForLang.Lesson.Feedback;

namespace PenForLang.Lesson.Tests;

/// <summary>Контракты Lesson: round-trip DTO (R7) и решения ревью T0.9a.</summary>
public class LessonContractsTests
{
    private static ItemRef Word(string text = "cat") => new(ItemKind.Word, text, null);

    private static T RoundTrip<T>(T value, JsonTypeInfo<T> info)
    {
        string json = JsonSerializer.Serialize(value, info);
        T back = JsonSerializer.Deserialize(json, info)!;
        Assert.Equal(json, JsonSerializer.Serialize(back, info));
        return back;
    }

    private static IEnumerable<StimulusSpec> OneOfEveryStimulus()
    {
        yield return new AnimateModel(Word(), Arrows: true, Numbers: true, "label.key", 1, Slow: false);
        yield return new ShowModel(Word(), ModelPosition.Flash, 2000, CompareWithLast: true);
        yield return new ShowPrinted(Word(), VisibleWhileWriting: true, FirstLetters: 2);
        yield return new ShowText(new ItemRef(ItemKind.Text, "mini-1", null));
        yield return new PlayAudio([new AudioKey("word/cat")], VoicePolicy.Fixed, ReplayButton: true);
        yield return new ShowImage(Word(), ImageTiming.AsPrompt, ShowTranslation: true);
        yield return new ShowContrast("т", "t", "sound/t");
        yield return new ReplayInk(ReplaySource.CollectionThumbnail, 3, Slow: true, WithModelAnimation: true, HighlightDifferences: false);
        yield return new ShowIllustration("err/t-print");
        yield return new StimulusSet([new ShowImage(Word(), ImageTiming.AsPrompt), new PlayAudio([new AudioKey("word/cat")])]);
    }

    [Fact]
    public void EveryStimulusKind_RoundTripsPolymorphically_AndKeepsItsType()
    {
        foreach (StimulusSpec stimulus in OneOfEveryStimulus())
        {
            StimulusSpec back = RoundTrip(stimulus, LessonJsonContext.Default.StimulusSpec);
            Assert.Equal(stimulus.GetType(), back.GetType());
        }
    }

    [Fact]
    public void StimulusSet_KeepsNestedPartsInOrder()
    {
        var set = new StimulusSet([new ShowIllustration("a"), new ShowImage(Word(), ImageTiming.AfterAnswer)]);

        var back = Assert.IsType<StimulusSet>(RoundTrip<StimulusSpec>(set, LessonJsonContext.Default.StimulusSpec));

        Assert.IsType<ShowIllustration>(back.Parts[0]);
        Assert.Equal(ImageTiming.AfterAnswer, Assert.IsType<ShowImage>(back.Parts[1]).When);
    }

    [Fact]
    public void Test_covers_every_StimulusSpec_subclass()
    {
        // Страж: добавили новый вид стимула и забыли тест или JsonDerivedType — тест падает.
        var all = typeof(StimulusSpec).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(StimulusSpec))).ToHashSet();
        var tested = OneOfEveryStimulus().Select(s => s.GetType()).ToHashSet();
        var registered = typeof(StimulusSpec).GetCustomAttributes<JsonDerivedTypeAttribute>().Select(a => a.DerivedType).ToHashSet();

        Assert.Equal(all, tested);
        Assert.Equal(all, registered);
    }

    [Fact]
    public void UnknownStimulusDiscriminator_IsRejected() =>
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize("{\"kind\":\"nope\"}", LessonJsonContext.Default.StimulusSpec));

    private static IEnumerable<FollowUpAction> OneOfEveryFollowUp()
    {
        yield return new Requeue(2, 4);
        yield return new RetryNowOnce();
        yield return new InsertExercise("E32");
        yield return new RaiseSupport();
        yield return new DeferItem();
    }

    [Fact]
    public void EveryFollowUpAction_RoundTrips_AndTestCoversAllSubclasses()
    {
        foreach (FollowUpAction action in OneOfEveryFollowUp())
        {
            FollowUpAction back = RoundTrip(action, LessonJsonContext.Default.FollowUpAction);
            Assert.Equal(action, back);
        }

        var all = typeof(FollowUpAction).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(FollowUpAction))).ToHashSet();
        Assert.Equal(all, OneOfEveryFollowUp().Select(a => a.GetType()).ToHashSet());
    }

    [Fact]
    public void ShowImage_CarriesNoPathOrUserText()
    {
        // Пользовательского текста и путей в контракте нет (R8): файл и перевод хост берёт из пакета.
        Assert.DoesNotContain(typeof(ShowImage).GetProperties(), p => p.PropertyType == typeof(string));
    }

    [Fact]
    public void TaskSpec_RoundTrips_AndRequiresMandatoryFields()
    {
        var spec = new TaskSpec
        {
            Id = new TaskId(7),
            ExerciseCode = "E37",
            Target = new ItemRef(ItemKind.Word, "cat", new StyleId("zaner-bloser")),
            Level = SupportLevel.L3,
            Scenario = ScenarioMode.FirstEncounter,
            FeedbackPolicy = FeedbackPolicyKind.RevealAnswer,
            Handedness = Handedness.Left,
            Seed = ulong.MaxValue,
            Origin = TaskOrigin.FirstEncounter,
        };

        TaskSpec back = RoundTrip(spec, LessonJsonContext.Default.TaskSpec);

        Assert.Equal(ulong.MaxValue, back.Seed);
        Assert.Equal(new StyleId("zaner-bloser"), back.Target.Style);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize("{\"ExerciseCode\":\"E37\"}", LessonJsonContext.Default.TaskSpec));
    }

    [Fact]
    public void FeedbackPlan_WithRevealAnswerAndFollowUps_RoundTrips()
    {
        var plan = new FeedbackPlan(FeedbackPolicyKind.RevealAnswer, null,
            [new FeedbackHighlight(HighlightSurface.Model, 1, null)], null,
            new RevealAnswerPlan(ShowWord: true, PlaySound: true, ShowPicture: true, ShowTranslation: true),
            [new Requeue(2, 4), new InsertExercise("E32")]);

        FeedbackPlan back = RoundTrip(plan, LessonJsonContext.Default.FeedbackPlan);

        Assert.NotNull(back.Reveal);
        Assert.Equal("E32", Assert.IsType<InsertExercise>(back.FollowUps[1]).ExerciseCode);
    }

    [Fact]
    public void CompletionPolicy_AllowGiveUp_AndNullTimer_RoundTrip()
    {
        var policy = new CompletionPolicy(CompletionKind.Phrase, TimeSpan.FromSeconds(3), 0.8, true,
            TimeSpan.FromSeconds(6), 0.5, true, true, Timer: null, AllowGiveUp: true);

        CompletionPolicy back = RoundTrip(policy, LessonJsonContext.Default.CompletionPolicy);

        Assert.True(back.AllowGiveUp);
        Assert.Null(back.Timer);
        Assert.Equal(CompletionKind.Phrase, back.Kind);
    }

    [Fact]
    public void ExerciseResult_RoundTrips_AndGiveUpIsOnlyInInkCompletion()
    {
        var facts = new AttemptFacts
        {
            Item = new ItemId("word/cat"),
            Card = CardKind.RecallMeaningWord,
            ExerciseCode = "E39",
            Level = SupportLevel.L1,
            LocalDate = new DateOnly(2026, 12, 21),
            Outcome = AttemptOutcome.Wrong,
            Selection = AxisOutcome.Failed,
            Execution = AxisOutcome.NotCredited,
            Confidence = Confidence.High,
            GaveUp = true,
        };
        var attempt = new AttemptRecord
        {
            Task = new TaskId(1),
            AttemptNo = 1,
            ExerciseCode = "E39",
            Target = Word(),
            Level = SupportLevel.L1,
            StartedAt = new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero),
            Facts = [facts],
            Completion = InkCompletion.GiveUp,
        };
        var result = new ExerciseResult(new TaskId(1), [attempt], ExerciseEndReason.Completed, [new Requeue(2, 4)]);

        ExerciseResult back = RoundTrip(result, LessonJsonContext.Default.ExerciseResult);

        Assert.Equal(InkCompletion.GiveUp, back.Attempts[0].Completion);
        Assert.True(back.Attempts[0].Facts[0].GaveUp);
        Assert.DoesNotContain(Enum.GetNames<ExerciseEndReason>(), n => n.Contains("GiveUp", StringComparison.OrdinalIgnoreCase) || n.Contains("GaveUp", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void IExerciseHost_HasWaitContinue_ForNoneAnswer() =>
        Assert.NotNull(typeof(IExerciseHost).GetMethod(nameof(IExerciseHost.WaitContinueAsync)));

    [Theory]
    [InlineData(ItemKind.Letter, "a", "zaner-bloser", "letter/zaner-bloser/a")]
    [InlineData(ItemKind.Capital, "A", "zaner-bloser", "capital/zaner-bloser/A")]
    [InlineData(ItemKind.Word, "cat", null, "word/cat")]
    [InlineData(ItemKind.Word, "cat", "zaner-bloser", "word/cat")]
    [InlineData(ItemKind.Grapheme, "sh", null, "digraph/sh")]
    public void ItemRef_ToItemId_FollowsSection35(ItemKind kind, string value, string? style, string expected)
    {
        var item = new ItemRef(kind, value, style is null ? null : new StyleId(style));

        Assert.Equal(new ItemId(expected), item.ToItemId());
    }

    [Theory]
    [InlineData(ItemKind.Letter)]
    [InlineData(ItemKind.Capital)]
    public void ItemRef_ToItemId_RequiresStyleForLetters(ItemKind kind) =>
        Assert.Throws<InvalidOperationException>(() => new ItemRef(kind, "a", null).ToItemId());

    [Theory]
    [InlineData(ItemKind.Phrase)]
    [InlineData(ItemKind.Text)]
    [InlineData(ItemKind.Sequence)]
    [InlineData(ItemKind.VowelSet)]
    [InlineData(ItemKind.Sound)]
    [InlineData(ItemKind.None)]
    [InlineData(ItemKind.Pair)]
    public void ItemRef_ToItemId_RejectsKindsWithoutKnowledgeItem(ItemKind kind) =>
        Assert.Throws<InvalidOperationException>(() => new ItemRef(kind, "x", new StyleId("zaner-bloser")).ToItemId());
}
