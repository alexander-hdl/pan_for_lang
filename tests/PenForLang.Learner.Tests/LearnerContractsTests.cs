using System.Collections.Immutable;
using System.Text.Json;
using PenForLang.Core;
using PenForLang.Learner;

namespace PenForLang.Learner.Tests;

/// <summary>Контракты Learner: round-trip DTO через source-generated контекст (R7).</summary>
public class LearnerContractsTests
{
    [Fact]
    public void AttemptContext_RoundTrips()
    {
        var context = new AttemptContext
        {
            ExerciseCode = "E17",
            Mode = AttemptMode.Dictation,
            Target = new ItemId("word/ship"),
            Level = SupportLevel.L1,
            LetterContext = LetterContext.WordInner,
            ChosenOption = "sheep",
            ChoiceCorrect = false,
            Experiments = new ExperimentConditions(["H5"], ImmutableDictionary<string, string>.Empty.Add("k", "false")),
        };

        string json = JsonSerializer.Serialize(context, LearnerJsonContext.Default.AttemptContext);
        AttemptContext back = JsonSerializer.Deserialize(json, LearnerJsonContext.Default.AttemptContext)!;

        Assert.Equal(json, JsonSerializer.Serialize(back, LearnerJsonContext.Default.AttemptContext));
        Assert.Equal("sheep", back.ChosenOption);
        Assert.Equal(["H5"], back.Experiments.Ids);
    }

    [Fact]
    public void AttemptFacts_RoundTrips_AllFieldsIncludingNewOnes()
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
            Confidence = Confidence.Low,
            ChosenOption = "dog",
            LatencyMs = 4200,
            GaveUp = true,
        };

        string json = JsonSerializer.Serialize(facts, LearnerJsonContext.Default.AttemptFacts);
        AttemptFacts back = JsonSerializer.Deserialize(json, LearnerJsonContext.Default.AttemptFacts)!;

        Assert.Equal(json, JsonSerializer.Serialize(back, LearnerJsonContext.Default.AttemptFacts));
        Assert.Equal(new DateOnly(2026, 12, 21), back.LocalDate);
        Assert.Equal(Confidence.Low, back.Confidence);
        Assert.Equal("dog", back.ChosenOption);
        Assert.Equal("recall:meaning>word", JsonDocument.Parse(json).RootElement.GetProperty("Card").GetString());
    }

    [Fact]
    public void AttemptFacts_RejectsJsonWithoutRequiredFields()
    {
        // required init: чтение без обязательных полей — ошибка, а не молчаливые значения по умолчанию.
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize("{\"ExerciseCode\":\"E39\"}", LearnerJsonContext.Default.AttemptFacts));
    }

    [Fact]
    public void AttemptFacts_RejectsEmptyItemId() =>
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(
            new AttemptFacts
            {
                Item = default,
                Card = CardKind.WriteWord,
                ExerciseCode = "E16",
                Level = SupportLevel.L0,
                LocalDate = new DateOnly(2026, 1, 1),
                Outcome = AttemptOutcome.Correct,
                Selection = AxisOutcome.Ok,
                Execution = AxisOutcome.Ok,
                Confidence = Confidence.High,
            },
            LearnerJsonContext.Default.AttemptFacts));
}
