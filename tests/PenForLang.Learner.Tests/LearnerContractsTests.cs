using System.Collections.Immutable;
using System.Text.Json;
using PenForLang.Core;
using PenForLang.Learner;

namespace PenForLang.Learner.Tests;

/// <summary>Контракты Learner: round-trip DTO через source-generated контекст (R7) и состав видов карточек (v1.3).</summary>
public class LearnerContractsTests
{
    private static ExperimentConditions Experiments() =>
        new(["H5"], ImmutableDictionary<string, string>.Empty.Add("feedback.instantCues", "false"));

    [Fact]
    public void AttemptContext_RoundTrips()
    {
        var context = new AttemptContext("E39", AttemptMode.Dictation, new ItemId("word/cat"), SupportLevel.L1,
            LetterContext.WordInner, MeasurementOnly: false, ChoiceCorrect: true, Experiments());

        string json = JsonSerializer.Serialize(context, LearnerJsonContext.Default.AttemptContext);
        AttemptContext back = JsonSerializer.Deserialize(json, LearnerJsonContext.Default.AttemptContext)!;

        Assert.Equal(json, JsonSerializer.Serialize(back, LearnerJsonContext.Default.AttemptContext));
        Assert.Equal(new ItemId("word/cat"), back.Target);
        Assert.Equal(["H5"], back.Experiments.Ids);
        Assert.Contains("\"Dictation\"", json);
    }

    [Fact]
    public void AttemptFacts_RoundTrips_ForMeaningCardGiveUp()
    {
        var facts = new AttemptFacts(new ItemId("word/cat"), CardKind.RecallMeaningWord, "E39", SupportLevel.L1,
            null, null, null, AttemptOutcome.Wrong, AxisOutcome.Failed, AxisOutcome.NotCredited,
            Implicit: false, MeasurementOnly: false, ProcessOk: null, LatencyMs: 4200, DurationMs: null,
            HintUsed: false, GaveUp: true, ExperimentConditions.None);

        string json = JsonSerializer.Serialize(facts, LearnerJsonContext.Default.AttemptFacts);
        AttemptFacts back = JsonSerializer.Deserialize(json, LearnerJsonContext.Default.AttemptFacts)!;

        Assert.Equal(json, JsonSerializer.Serialize(back, LearnerJsonContext.Default.AttemptFacts));
        Assert.Equal(CardKind.RecallMeaningWord, back.Card);
        Assert.True(back.GaveUp);
        Assert.Null(back.ProcessOk);
    }

    [Fact]
    public void CardKind_HasV13MeaningCardAndPassiveListenTask()
    {
        Assert.Contains(CardKind.RecallMeaningWord, Enum.GetValues<CardKind>());
        Assert.Contains(CardKind.ListenWordPicture, Enum.GetValues<CardKind>());
    }
}
