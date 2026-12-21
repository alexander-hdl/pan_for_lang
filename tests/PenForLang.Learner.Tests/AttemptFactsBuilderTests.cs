using System.Collections.Immutable;
using PenForLang.Core;
using PenForLang.Core.Config;
using static PenForLang.Learner.Tests.LeitnerTestSupport;

namespace PenForLang.Learner.Tests;

/// <summary>
/// Сборщик фактов (ARCHITECTURE.md §4.1, §4.3; М §8.1, §8.3). Числа ожиданий выписаны из методики: латентность 3 с / 6 с,
/// порог формы «изучается» 0,60, полоса «медленно» 0,10 (М §8.5).
/// </summary>
public class AttemptFactsBuilderTests
{
    private static readonly ItemId CatWord = new("word/cat");
    private static readonly ItemId LetterC = new("letter/zaner-bloser/c");
    private static readonly ItemId LetterA = new("letter/zaner-bloser/a");
    private static readonly ItemId LetterT = new("letter/zaner-bloser/t");
    private static readonly ItemId JoinJf2 = new("join/zaner-bloser/JF2");

    private static readonly ErrorFinding L1Stop = new("L1", FindingAxis.Selection, true);
    private static readonly ErrorFinding J1Stop = new("J1", FindingAxis.Execution, true);
    private static readonly ErrorFinding P1Stop = new("P1", FindingAxis.Execution, true);

    private static readonly AttemptFactsBuilder Builder = AttemptFactsBuilder.FromSnapshot(RealSnapshot());

    private static AttemptContext Context(AttemptMode mode = AttemptMode.Dictation, ItemId? target = null, string code = "E16", bool measurementOnly = false) => new()
    {
        ExerciseCode = code,
        Mode = mode,
        Target = target ?? CatWord,
        Level = SupportLevel.L1,
        MeasurementOnly = measurementOnly,
    };

    private static ElementEvaluation El(ItemId item, params ErrorFinding[] findings) => new() { Item = item, Findings = [.. findings] };

    private static ElementEvaluation Letter(ItemId item, LetterContext context, string? prev, string? next, params ErrorFinding[] findings) => new()
    {
        Item = item,
        Findings = [.. findings],
        LetterContext = context,
        PreviousLetter = prev,
        NextLetter = next,
    };

    private static AttemptEvaluationInput Word(ElementEvaluation target, params ElementEvaluation[] components) => new()
    {
        LocalDate = Today,
        Target = target,
        Components = [.. components],
    };

    private static AttemptFacts Explicit(AttemptContext context, AttemptEvaluationInput input, AttemptFactsBuilder? builder = null)
    {
        var facts = (builder ?? Builder).Build(context, input);
        Assert.False(facts[0].Implicit);
        return facts[0];
    }

    private static AttemptFactsBuilder WithConfig(string key, string rawJson) => AttemptFactsBuilder.FromSnapshot(With(key, rawJson));

    // --- Две оси диктанта: все четыре сочетания ---

    [Theory]
    [InlineData(false, false, AxisOutcome.Ok, AxisOutcome.Ok, AttemptOutcome.Correct)]
    [InlineData(true, false, AxisOutcome.Failed, AxisOutcome.Ok, AttemptOutcome.Wrong)]
    [InlineData(false, true, AxisOutcome.Ok, AxisOutcome.Failed, AttemptOutcome.Wrong)]
    [InlineData(true, true, AxisOutcome.Failed, AxisOutcome.Failed, AttemptOutcome.Wrong)]
    public void Dictation_CreditsBothAxes_AllFourCombinations(bool selectionError, bool executionError, AxisOutcome selection, AxisOutcome execution, AttemptOutcome outcome)
    {
        var findings = new List<ErrorFinding>();
        if (selectionError)
        {
            findings.Add(L1Stop);
        }

        if (executionError)
        {
            findings.Add(J1Stop);
        }

        var fact = Explicit(Context(), Word(El(CatWord, [.. findings])));
        Assert.Equal(CardKind.WriteWord, fact.Card);
        Assert.Equal(selection, fact.Selection);
        Assert.Equal(execution, fact.Execution);
        Assert.Equal(outcome, fact.Outcome);
    }

    [Fact]
    public void NonStopFinding_DoesNotFailAnAxis()
    {
        var fact = Explicit(Context(), Word(El(CatWord, new ErrorFinding("L2", FindingAxis.Selection, false), new ErrorFinding("D4", FindingAxis.None, true))));
        Assert.Equal(AttemptOutcome.Correct, fact.Outcome);
        Assert.Equal(AxisOutcome.Ok, fact.Selection);
        Assert.Equal(AxisOutcome.Ok, fact.Execution);
    }

    // --- Копирование: только исполнение ---

    [Fact]
    public void Copy_CreditsOnlyExecution_SelectionErrorIsNotCounted()
    {
        var fact = Explicit(Context(AttemptMode.Copy, code: "E15"), Word(El(CatWord, L1Stop)));
        Assert.Equal(AxisOutcome.NotCredited, fact.Selection);
        Assert.Equal(AxisOutcome.Ok, fact.Execution);
        Assert.Equal(AttemptOutcome.Correct, fact.Outcome);
    }

    [Fact]
    public void Copy_ExecutionErrorStillFailsTheExecutionAxis()
    {
        var fact = Explicit(Context(AttemptMode.Copy, code: "E15"), Word(El(CatWord, J1Stop)));
        Assert.Equal(AxisOutcome.NotCredited, fact.Selection);
        Assert.Equal(AxisOutcome.Failed, fact.Execution);
        Assert.Equal(AttemptOutcome.Wrong, fact.Outcome);
    }

    [Fact]
    public void Copy_ImplicitFacts_AlsoCreditOnlyExecution()
    {
        var facts = Builder.Build(Context(AttemptMode.Copy, code: "E15"),
            Word(El(CatWord), Letter(LetterC, LetterContext.WordFirst, null, "a", L1Stop)));
        Assert.Equal(AxisOutcome.NotCredited, facts[1].Selection);
        Assert.Equal(AxisOutcome.Ok, facts[1].Execution);
        Assert.Equal(AttemptOutcome.Correct, facts[1].Outcome);
    }

    [Theory]
    [InlineData(AttemptMode.Dictation, true)]
    [InlineData(AttemptMode.Memory, true)]
    [InlineData(AttemptMode.Sprint, true)]
    [InlineData(AttemptMode.Copy, false)]
    [InlineData(AttemptMode.Trace, false)]
    public void AxesFor_FollowsTheConfiguredSets(AttemptMode mode, bool selection)
    {
        var axes = Builder.AxesFor(mode);
        Assert.Equal(selection, axes.Selection);
        Assert.True(axes.Execution);
    }

    [Fact]
    public void ChoiceAnswer_Wrong_FailsSelection_AndKeepsChosenOption()
    {
        var context = Context(AttemptMode.Memory, LetterA, "E17") with { ChoiceCorrect = false, ChosenOption = "o" };
        var fact = Explicit(context, Word(El(LetterA)));
        Assert.Equal(AxisOutcome.Failed, fact.Selection);
        Assert.Equal("o", fact.ChosenOption);
        Assert.Equal(CardKind.WriteSoundCursive, fact.Card);
    }

    [Fact]
    public void ChoiceAnswer_Wrong_IsIgnored_WhenSelectionIsNotCredited()
    {
        var context = Context(AttemptMode.Trace, LetterA, "E06") with { ChoiceCorrect = false };
        Assert.Equal(AxisOutcome.NotCredited, Explicit(context, Word(El(LetterA))).Selection);
    }

    // --- Процессные ошибки: мягкий и жёсткий режим ---

    [Fact]
    public void ProcessError_Soft_IsOnlyProcessOkFalse_OutcomeAndExecutionStayClean()
    {
        var fact = Explicit(Context(), Word(El(CatWord, P1Stop)));
        Assert.False(fact.ProcessOk);
        Assert.Equal(AxisOutcome.Ok, fact.Execution);
        Assert.Equal(AttemptOutcome.Correct, fact.Outcome);
    }

    [Fact]
    public void ProcessError_Hard_FailsExecutionAndOutcome()
    {
        var hard = WithConfig("thresholds.processErrorsHard", "true");
        var fact = Explicit(Context(), Word(El(CatWord, P1Stop)), hard);
        Assert.False(fact.ProcessOk);
        Assert.Equal(AxisOutcome.Failed, fact.Execution);
        Assert.Equal(AttemptOutcome.Wrong, fact.Outcome);
    }

    [Fact]
    public void ProcessError_Soft_DoesNotHideOtherStopErrors()
    {
        var fact = Explicit(Context(), Word(El(CatWord, P1Stop, J1Stop)));
        Assert.False(fact.ProcessOk);
        Assert.Equal(AxisOutcome.Failed, fact.Execution);
        Assert.Equal(AttemptOutcome.Wrong, fact.Outcome);
    }

    [Theory]
    [InlineData("P1")]
    [InlineData("P2")]
    [InlineData("P3")]
    public void ProcessOk_IsFalse_ForStopCodesP1ToP3(string code)
    {
        Assert.False(Explicit(Context(), Word(El(CatWord, new ErrorFinding(code, FindingAxis.Execution, true)))).ProcessOk);
    }

    [Fact]
    public void ExtraStroke_P4_IsNotAProcessErrorAndDoesNotDemote_V22()
    {
        var hard = WithConfig("thresholds.processErrorsHard", "true");
        var fact = Explicit(Context(), Word(El(CatWord, new ErrorFinding("P4", FindingAxis.Execution, true))), hard);
        Assert.True(fact.ProcessOk);
        Assert.Equal(AttemptOutcome.Correct, fact.Outcome);
    }

    [Fact]
    public void ProcessOk_IsTrue_WithoutProcessErrors_AndNull_WhenExecutionIsNotCredited()
    {
        Assert.True(Explicit(Context(), Word(El(CatWord))).ProcessOk);
        var noExecution = WithConfig("learner.implicitCredit.copyAxes", "[]");
        Assert.Null(Explicit(Context(AttemptMode.Copy, code: "E15"), Word(El(CatWord)), noExecution).ProcessOk);
    }

    // --- Форма, медленно, латентность, подсказка ---

    private static AttemptEvaluationInput WithForm(double form, FormBand band = FormBand.Learning) =>
        Word(new ElementEvaluation { Item = CatWord, Form = form, FormBand = band });

    [Theory]
    [InlineData(0.60, AttemptOutcome.Correct, AxisOutcome.Ok)]    // ровно порог
    [InlineData(0.59, AttemptOutcome.Slow, AxisOutcome.Ok)]       // ниже на 0,01
    [InlineData(0.50, AttemptOutcome.Slow, AxisOutcome.Ok)]       // ниже ровно на 0,10 — ещё «медленно»
    [InlineData(0.49, AttemptOutcome.Wrong, AxisOutcome.Failed)]  // ниже больше чем на 0,10
    public void Form_AgainstThresholdAndSlowBand(double form, AttemptOutcome outcome, AxisOutcome execution)
    {
        var fact = Explicit(Context(), WithForm(form));
        Assert.Equal(outcome, fact.Outcome);
        Assert.Equal(execution, fact.Execution);
    }

    [Fact]
    public void Form_UsesTheThresholdOfItsBand()
    {
        // 0,65 при пороге «освоено» 0,70 — медленно; при пороге «изучается» 0,60 — верно.
        Assert.Equal(AttemptOutcome.Slow, Explicit(Context(), WithForm(0.65, FormBand.Mastered)).Outcome);
        Assert.Equal(AttemptOutcome.Correct, Explicit(Context(), WithForm(0.65, FormBand.Learning)).Outcome);
        Assert.Equal(AttemptOutcome.Slow, Explicit(Context(), WithForm(0.60, FormBand.Mastered)).Outcome);   // 0,70 − 0,10: граница полосы
    }

    [Fact]
    public void Form_WithoutBand_IsRejected()
    {
        var input = Word(new ElementEvaluation { Item = CatWord, Form = 0.9 });
        Assert.Throws<ArgumentException>(() => Builder.Build(Context(), input));
    }

    [Theory]
    [InlineData(6000, AttemptOutcome.Correct)]   // ровно порог слова
    [InlineData(6001, AttemptOutcome.Slow)]
    public void Latency_Word_Over6Seconds_IsSlow(int ms, AttemptOutcome outcome)
    {
        Assert.Equal(outcome, Explicit(Context(), Word(El(CatWord)) with { LatencyMs = ms }).Outcome);
    }

    [Theory]
    [InlineData(3000, AttemptOutcome.Correct)]
    [InlineData(3001, AttemptOutcome.Slow)]
    public void Latency_Letter_Over3Seconds_IsSlow(int ms, AttemptOutcome outcome)
    {
        var fact = Explicit(Context(AttemptMode.Memory, LetterA, "E17"), Word(El(LetterA)) with { LatencyMs = ms });
        Assert.Equal(outcome, fact.Outcome);
        Assert.Equal(ms, fact.LatencyMs);
    }

    [Fact]
    public void Latency_OfTheWord_DoesNotMakeImplicitLettersSlow()
    {
        var facts = Builder.Build(Context(), Word(El(CatWord), Letter(LetterC, LetterContext.WordFirst, null, "a")) with { LatencyMs = 9000 });
        Assert.Equal(AttemptOutcome.Slow, facts[0].Outcome);
        Assert.Equal(AttemptOutcome.Correct, facts[1].Outcome);
        Assert.Null(facts[1].LatencyMs);
    }

    [Fact]
    public void Hint_MakesOutcomeSlow_FlagIsSet_AndWithoutHintNot()
    {
        var withHint = Explicit(Context(), Word(El(CatWord)) with { HintUsed = true });
        Assert.True(withHint.HintUsed);
        Assert.Equal(AttemptOutcome.Slow, withHint.Outcome);
        var without = Explicit(Context(), Word(El(CatWord)));
        Assert.False(without.HintUsed);
        Assert.Equal(AttemptOutcome.Correct, without.Outcome);
    }

    [Fact]
    public void Hint_WithAStopError_StaysWrong()
    {
        Assert.Equal(AttemptOutcome.Wrong, Explicit(Context(), Word(El(CatWord, J1Stop)) with { HintUsed = true }).Outcome);
    }

    [Fact]
    public void Hint_OfTheWord_IsCarriedToImplicitFacts()
    {
        var facts = Builder.Build(Context(), Word(El(CatWord), El(LetterC)) with { HintUsed = true });
        Assert.All(facts, f => Assert.True(f.HintUsed));
        Assert.Equal(AttemptOutcome.Slow, facts[1].Outcome);
    }

    // --- «Не помню» ---

    [Fact]
    public void GaveUp_OnMeaningCard_IsWrong_WithoutAxes_AndWithoutImplicitFacts()
    {
        var facts = Builder.Build(Context(code: "E39"), Word(El(CatWord), El(LetterC)) with { GaveUp = true });
        var fact = Assert.Single(facts);
        Assert.Equal(CardKind.RecallMeaningWord, fact.Card);
        Assert.True(fact.GaveUp);
        Assert.Equal(AttemptOutcome.Wrong, fact.Outcome);
        Assert.Equal(AxisOutcome.NotCredited, fact.Selection);
        Assert.Equal(AxisOutcome.NotCredited, fact.Execution);
    }

    [Fact]
    public void GaveUp_OnAnotherCard_IsNotApplicable()
    {
        var fact = Assert.Single(Builder.Build(Context(), Word(El(CatWord)) with { GaveUp = true }));
        Assert.Equal(CardKind.WriteWord, fact.Card);
        Assert.Equal(AttemptOutcome.NotApplicable, fact.Outcome);
        Assert.True(fact.GaveUp);
    }

    // --- Уверенность и нераспознанная попытка ---

    [Fact]
    public void LowConfidence_GivesOneNotApplicableFact_WithoutImplicitCredit()
    {
        var facts = Builder.Build(Context(), Word(El(CatWord, J1Stop), El(LetterC)) with { Confidence = Confidence.Low });
        var fact = Assert.Single(facts);
        Assert.Equal(Confidence.Low, fact.Confidence);
        Assert.Equal(AttemptOutcome.NotApplicable, fact.Outcome);
        Assert.Equal(AxisOutcome.NotCredited, fact.Selection);
        Assert.Equal(AxisOutcome.NotCredited, fact.Execution);
        Assert.Null(fact.ProcessOk);
    }

    [Fact]
    public void MediumConfidence_IsEvaluatedNormally_AndConfidenceIsKept()
    {
        var facts = Builder.Build(Context(), Word(El(CatWord), El(LetterC)) with { Confidence = Confidence.Medium });
        Assert.Equal(2, facts.Length);
        Assert.All(facts, f => Assert.Equal(Confidence.Medium, f.Confidence));
        Assert.Equal(AttemptOutcome.Correct, facts[0].Outcome);
    }

    [Fact]
    public void Unrecognized_U0_IsLowConfidenceNotApplicable()
    {
        var fact = Assert.Single(Builder.Build(Context(), Word(El(CatWord), El(LetterC)) with { Recognized = false }));
        Assert.Equal(AttemptOutcome.NotApplicable, fact.Outcome);
        Assert.Equal(Confidence.Low, fact.Confidence);
    }

    // --- Бумага и пробная попытка ---

    [Fact]
    public void Paper_MarksEveryFactMeasurementOnly()
    {
        var facts = Builder.Build(Context(code: "E34"), Word(El(CatWord), El(LetterC), El(JoinJf2)) with { OnPaper = true });
        Assert.Equal(3, facts.Length);
        Assert.All(facts, f => Assert.True(f.MeasurementOnly));
    }

    [Fact]
    public void OnScreen_IsNotMeasurementOnly_ButTrialAttemptIs()
    {
        var screen = Builder.Build(Context(), Word(El(CatWord), El(LetterC)));
        Assert.All(screen, f => Assert.False(f.MeasurementOnly));
        var trial = Builder.Build(Context(measurementOnly: true), Word(El(CatWord), El(LetterC)));
        Assert.All(trial, f => Assert.True(f.MeasurementOnly));
    }

    // --- Неявное зачисление: состав ---

    [Fact]
    public void Implicit_Composition_WordLettersJoinsAndDigraphs()
    {
        var digraph = new ItemId("digraph/sh");
        var ship = new ItemId("word/ship");
        var facts = Builder.Build(Context(target: ship), Word(
            El(ship),
            Letter(new ItemId("letter/zaner-bloser/s"), LetterContext.WordFirst, null, "h"),
            Letter(new ItemId("letter/zaner-bloser/h"), LetterContext.WordInner, "s", "i"),
            El(digraph),
            El(JoinJf2)));

        Assert.Equal(5, facts.Length);
        Assert.Equal([CardKind.WriteWord, CardKind.WriteSoundCursive, CardKind.WriteSoundCursive, CardKind.WriteSoundDigraph, CardKind.WriteJoin],
            facts.Select(f => f.Card));
        Assert.Equal([false, true, true, true, true], facts.Select(f => f.Implicit));
        Assert.All(facts, f => Assert.Equal("E16", f.ExerciseCode));
        Assert.All(facts, f => Assert.Equal(Today, f.LocalDate));
        Assert.All(facts, f => Assert.Equal(SupportLevel.L1, f.Level));
        Assert.Equal(LetterContext.WordFirst, facts[1].LetterContext);
        Assert.Equal("s", facts[2].PreviousLetter);
        Assert.Equal("i", facts[2].NextLetter);
        Assert.Null(facts[3].LetterContext);
    }

    [Fact]
    public void NoComponents_NoImplicitFacts()
    {
        var facts = Builder.Build(Context(AttemptMode.Memory, LetterA, "E17"), Word(El(LetterA)));
        Assert.Single(facts);
    }

    [Fact]
    public void Implicit_ErrorInOneLetter_FailsOnlyThatLetter()
    {
        var facts = Builder.Build(Context(), Word(
            El(CatWord, L1Stop),
            Letter(LetterC, LetterContext.WordFirst, null, "a"),
            Letter(LetterA, LetterContext.WordInner, "c", "t", L1Stop),
            Letter(LetterT, LetterContext.WordInner, "a", null)));

        Assert.Equal(AttemptOutcome.Wrong, facts[0].Outcome);
        Assert.Equal(AttemptOutcome.Correct, facts[1].Outcome);
        Assert.Equal(AttemptOutcome.Wrong, facts[2].Outcome);
        Assert.Equal(AxisOutcome.Failed, facts[2].Selection);
        Assert.Equal(AttemptOutcome.Correct, facts[3].Outcome);
    }

    [Fact]
    public void Implicit_JoinExecutionError_DoesNotTouchLetters_AndSelectionStaysOk()
    {
        var facts = Builder.Build(Context(), Word(El(CatWord), El(LetterC), El(JoinJf2, J1Stop)));
        Assert.Equal(AttemptOutcome.Correct, facts[1].Outcome);
        Assert.Equal(AxisOutcome.Failed, facts[2].Execution);
        Assert.Equal(AxisOutcome.Ok, facts[2].Selection);
    }

    [Fact]
    public void Implicit_Form_IsJudgedPerElement()
    {
        var facts = Builder.Build(Context(), Word(
            El(CatWord),
            new ElementEvaluation { Item = LetterC, Form = 0.9, FormBand = FormBand.Learning },
            new ElementEvaluation { Item = LetterA, Form = 0.3, FormBand = FormBand.Learning }));
        Assert.Equal(AttemptOutcome.Correct, facts[1].Outcome);
        Assert.Equal(AttemptOutcome.Wrong, facts[2].Outcome);
    }

    [Fact]
    public void Implicit_CapitalLetterOfAPhrase_GoesToTheCapitalCard()
    {
        var facts = Builder.Build(Context(target: new ItemId("word/cat")), Word(El(CatWord), El(new ItemId("capital/zaner-bloser/C"))));
        Assert.Equal(CardKind.WriteCapital, facts[1].Card);
    }

    [Fact]
    public void Implicit_UnknownItemPrefix_IsRejected()
    {
        Assert.Throws<ArgumentException>(() => Builder.Build(Context(), Word(El(CatWord), El(new ItemId("phrase/hi")))));
    }

    // --- Прочее ---

    [Fact]
    public void E39_WritesTheMeaningCard_AndOtherExercisesTheWordCard()
    {
        Assert.Equal(CardKind.RecallMeaningWord, Explicit(Context(code: "E39"), Word(El(CatWord))).Card);
        Assert.Equal(CardKind.WriteWord, Explicit(Context(code: "E16"), Word(El(CatWord))).Card);
        Assert.Equal(CardKind.WriteWord, Explicit(Context(code: "E22"), Word(El(CatWord))).Card);
    }

    [Fact]
    public void TargetMismatch_IsRejected()
    {
        Assert.Throws<ArgumentException>(() => Builder.Build(Context(), Word(El(new ItemId("word/dog")))));
    }

    [Fact]
    public void ExperimentConditions_AndDuration_ArePassedThrough()
    {
        var fact = Explicit(Context(), Word(El(CatWord)) with { DurationMs = 4200 });
        Assert.Equal(4200, fact.DurationMs);
        Assert.Equal(ExperimentConditions.None, fact.Experiments);
    }

    // --- Конфигурация ---

    [Fact]
    public void Config_ReadsNumbersFromTheSnapshot()
    {
        var config = AttemptFactsBuilderConfig.FromSnapshot(RealSnapshot());
        Assert.False(config.ProcessErrorsHard);
        Assert.Equal(new CreditedAxes(true, true), config.DictationAxes);
        Assert.Equal(new CreditedAxes(false, true), config.CopyAxes);
        Assert.Equal(0.60, config.FormForCorrect[(int)FormBand.Learning]);
        Assert.Equal(0.65, config.FormForCorrect[(int)FormBand.Capital]);
        Assert.Equal(0.10, config.SlowBand);
        Assert.Equal(3000, config.LatencyLetterMs);
        Assert.Equal(6000, config.LatencyWordMs);
    }

    [Fact]
    public void Config_ChangedFile_ChangesBehaviour_NoLiteralsInCode()
    {
        var strict = WithConfig("thresholds.latencyMs.word", "1000");
        Assert.Equal(AttemptOutcome.Slow, Explicit(Context(), Word(El(CatWord)) with { LatencyMs = 1500 }, strict).Outcome);
        var copyWithSelection = WithConfig("learner.implicitCredit.copyAxes", "[\"selection\",\"execution\"]");
        Assert.Equal(AxisOutcome.Failed, Explicit(Context(AttemptMode.Copy, code: "E15"), Word(El(CatWord, L1Stop)), copyWithSelection).Selection);
    }

    [Theory]
    [InlineData("learner.implicitCredit.paperChangesBoxes", "true")]
    [InlineData("learner.implicitCredit.onlyIfDue", "false")]
    [InlineData("learner.implicitCredit.maxAdvancesPerDay", "2")]
    [InlineData("learner.implicitCredit.dictationAxes", "[\"selectoin\"]")]
    public void Config_ValuesTheCodeCannotHonour_AreRejected(string key, string raw)
    {
        var snapshot = With(key, raw);
        var ex = Assert.Throws<ConfigException>(() => AttemptFactsBuilderConfig.FromSnapshot(snapshot));
        Assert.Contains(key, ex.Message);
    }
}
