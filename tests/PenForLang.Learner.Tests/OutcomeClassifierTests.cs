using PenForLang.Core;
using static PenForLang.Learner.Tests.LeitnerTestSupport;

namespace PenForLang.Learner.Tests;

/// <summary>Классификатор исхода (М §8.3): на каждое правило — тест, где оно срабатывает, и тест, где нет.</summary>
public class OutcomeClassifierTests
{
    private static OutcomeVerdict Classify(AttemptFacts facts, bool hard = false) => new OutcomeClassifier(hard).Classify(facts);

    [Fact]
    public void Correct_OnAllAxes_Advances()
    {
        Assert.Equal(new OutcomeVerdict(CardDecision.Advance, DecisionReason.Correct), Classify(Facts()));
    }

    [Fact]
    public void Slow_Keeps_AndDoesNotDemote()
    {
        Assert.Equal(new OutcomeVerdict(CardDecision.Keep, DecisionReason.Slow), Classify(Facts(AttemptOutcome.Slow)));
    }

    [Fact]
    public void Wrong_Demotes()
    {
        Assert.Equal(new OutcomeVerdict(CardDecision.Demote, DecisionReason.Wrong), Classify(Facts(AttemptOutcome.Wrong)));
    }

    [Fact]
    public void HintUsed_Correct_Keeps_ButWithoutHint_Advances()
    {
        Assert.Equal(DecisionReason.HintUsed, Classify(Facts(hint: true)).Reason);
        Assert.Equal(CardDecision.Keep, Classify(Facts(hint: true)).Decision);
        Assert.Equal(CardDecision.Advance, Classify(Facts(hint: false)).Decision);
    }

    [Theory]
    [InlineData(AxisOutcome.Failed, AxisOutcome.Ok, CardDecision.Demote, DecisionReason.SelectionFailed)]
    [InlineData(AxisOutcome.Ok, AxisOutcome.Failed, CardDecision.Demote, DecisionReason.ExecutionFailed)]
    [InlineData(AxisOutcome.Failed, AxisOutcome.Failed, CardDecision.Demote, DecisionReason.SelectionFailed)]
    [InlineData(AxisOutcome.Ok, AxisOutcome.Ok, CardDecision.Advance, DecisionReason.Correct)]
    [InlineData(AxisOutcome.NotCredited, AxisOutcome.Ok, CardDecision.Advance, DecisionReason.Correct)]
    [InlineData(AxisOutcome.Ok, AxisOutcome.NotCredited, CardDecision.Advance, DecisionReason.Correct)]
    [InlineData(AxisOutcome.NotCredited, AxisOutcome.NotCredited, CardDecision.Advance, DecisionReason.Correct)]
    public void TwoAxes_WorstWins_NotCreditedAxisDoesNotCount(AxisOutcome selection, AxisOutcome execution, CardDecision decision, DecisionReason reason)
    {
        // Общий исход «верно», но ось не пройдена: коробка меняется по худшей оси.
        Assert.Equal(new OutcomeVerdict(decision, reason), Classify(Facts(selection: selection, execution: execution)));
    }

    [Fact]
    public void ProcessError_Hard_WithWrongOutcomeAndOkAxes_DemotesWithReasonProcessHard()
    {
        // Так сборщик (T1.19) передаёт процессную стоп-ошибку жёсткого режима.
        Assert.Equal(new OutcomeVerdict(CardDecision.Demote, DecisionReason.ProcessHard), Classify(Facts(AttemptOutcome.Wrong, processOk: false), hard: true));
        // Мягкий режим или процесс верен — причина прежняя.
        Assert.Equal(DecisionReason.Wrong, Classify(Facts(AttemptOutcome.Wrong, processOk: false), hard: false).Reason);
        Assert.Equal(DecisionReason.Wrong, Classify(Facts(AttemptOutcome.Wrong, processOk: true), hard: true).Reason);
    }

    [Fact]
    public void ProcessError_Soft_OnlyBlocksAdvance_WhenOutcomeIsCorrect()
    {
        Assert.Equal(new OutcomeVerdict(CardDecision.Keep, DecisionReason.ProcessSoft), Classify(Facts(processOk: false)));
        Assert.Equal(CardDecision.Advance, Classify(Facts(processOk: true)).Decision);
    }

    [Fact]
    public void ProcessError_Soft_DoesNotSoften_ExecutionFailedOrWrong()
    {
        Assert.Equal(CardDecision.Demote, Classify(Facts(AttemptOutcome.Correct, execution: AxisOutcome.Failed, processOk: false)).Decision);
        Assert.Equal(CardDecision.Demote, Classify(Facts(AttemptOutcome.Wrong, selection: AxisOutcome.NotCredited, execution: AxisOutcome.Failed, processOk: false)).Decision);
        Assert.Equal(CardDecision.Demote, Classify(Facts(AttemptOutcome.Wrong, execution: AxisOutcome.NotCredited, processOk: false)).Decision);
    }

    [Fact]
    public void ProcessError_Hard_Demotes_EvenWithCorrectOutcome()
    {
        Assert.Equal(new OutcomeVerdict(CardDecision.Demote, DecisionReason.ProcessHard), Classify(Facts(processOk: false), hard: true));
        Assert.Equal(CardDecision.Advance, Classify(Facts(processOk: true), hard: true).Decision);
    }

    [Fact]
    public void ProcessError_Soft_DoesNotSoftenSelectionFailure()
    {
        Assert.Equal(CardDecision.Demote,
            Classify(Facts(AttemptOutcome.Wrong, selection: AxisOutcome.Failed, execution: AxisOutcome.Failed, processOk: false)).Decision);
    }

    [Fact]
    public void GaveUp_DemotesMeaningCard_EvenIfOutcomeSaysCorrect_AndEvenWithLowConfidence()
    {
        Assert.Equal(new OutcomeVerdict(CardDecision.Demote, DecisionReason.GaveUp),
            Classify(Facts(kind: CardKind.RecallMeaningWord, gaveUp: true)));
        Assert.Equal(CardDecision.Demote, Classify(Facts(kind: CardKind.RecallMeaningWord, gaveUp: true, confidence: Confidence.Low)).Decision);
        Assert.Equal(CardDecision.Advance, Classify(Facts(kind: CardKind.RecallMeaningWord, gaveUp: false)).Decision);
    }

    [Theory]
    [InlineData(CardKind.WriteWord)]
    [InlineData(CardKind.WriteSoundCursive)]
    public void GaveUp_OtherCard_ChangesNothing(CardKind kind)
    {
        var verdict = Classify(Facts(kind: kind, gaveUp: true));
        Assert.Equal(new OutcomeVerdict(CardDecision.Keep, DecisionReason.GaveUpOtherCard), verdict);
        Assert.True(verdict.IsNoOp);
        Assert.True(Classify(Facts(kind: kind, gaveUp: true, confidence: Confidence.Low)).IsNoOp);
    }

    [Fact]
    public void MeasurementOnly_ChangesNothing_EvenWhenWrongOrGaveUp()
    {
        var verdict = Classify(Facts(AttemptOutcome.Wrong, gaveUp: true, measurementOnly: true));
        Assert.Equal(DecisionReason.MeasurementOnly, verdict.Reason);
        Assert.True(verdict.IsNoOp);
        Assert.False(Classify(Facts(AttemptOutcome.Wrong)).IsNoOp);
    }

    [Fact]
    public void LowConfidence_ChangesNothing_ButMediumDoes()
    {
        var low = Classify(Facts(AttemptOutcome.Wrong, confidence: Confidence.Low));
        Assert.Equal(new OutcomeVerdict(CardDecision.Keep, DecisionReason.LowConfidence), low);
        Assert.True(low.IsNoOp);
        Assert.Equal(CardDecision.Advance, Classify(Facts(confidence: Confidence.Medium)).Decision);
    }

    [Fact]
    public void NotApplicableOutcome_ChangesNothing()
    {
        var verdict = Classify(Facts(AttemptOutcome.NotApplicable));
        Assert.Equal(DecisionReason.NotEvaluated, verdict.Reason);
        Assert.True(verdict.IsNoOp);
    }

    [Fact]
    public void ImplicitAttempt_ClassifiedLikeExplicit()
    {
        Assert.Equal(Classify(Facts(AttemptOutcome.Wrong)), Classify(Facts(AttemptOutcome.Wrong, isImplicit: true)));
        Assert.Equal(Classify(Facts()), Classify(Facts(isImplicit: true)));
    }

    [Fact]
    public void ProcessErrorsHard_ComesFromConfiguration()
    {
        var facts = Facts(processOk: false);
        var soft = OutcomeClassifier.FromSnapshot(RealSnapshot());
        var hard = OutcomeClassifier.FromSnapshot(With("thresholds.processErrorsHard", "true"));
        Assert.False(soft.ProcessErrorsHard);
        Assert.Equal(CardDecision.Keep, soft.Classify(facts).Decision);
        Assert.True(hard.ProcessErrorsHard);
        Assert.Equal(CardDecision.Demote, hard.Classify(facts).Decision);
    }
}
