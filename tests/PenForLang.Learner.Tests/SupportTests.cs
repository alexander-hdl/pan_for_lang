using System.Collections.Immutable;
using PenForLang.Core;
using PenForLang.Core.Config;

namespace PenForLang.Learner.Tests;

/// <summary>Правила опоры М §4.1 (адаптивный режим), задержки «по памяти» и статистика пауз (T1.21).</summary>
public class SupportTests
{
    private static SupportRules Rules(ConfigSnapshot? s = null) => new(SupportConfig.FromSnapshot(s ?? LeitnerTestSupport.RealSnapshot()));

    private static SupportAttempt Good(double form = 0.9) => new(true, form);

    private static SupportAttempt ProcessError() => new(false, 0.9);

    private static ImmutableArray<SupportAttempt> H(params SupportAttempt[] a) => [.. a];

    private static SupportDecision Decide(SupportState st, ImmutableArray<SupportAttempt> h, string status = "learning", bool adaptive = true, int down = 0, SupportRules? r = null) =>
        (r ?? Rules()).Decide(st, h, status, adaptive, down);

    private static ConfigSnapshot Modified(params (string From, string To)[] edits)
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "PenForLang.sln")))
        {
            root = Path.GetDirectoryName(root)!;
        }

        var source = new InMemoryContentSource();
        foreach (string file in Directory.GetFiles(Path.Combine(root, "content", "config"), "*.json"))
        {
            string text = File.ReadAllText(file);
            foreach ((string from, string to) in edits)
            {
                text = text.Replace(from, to, StringComparison.Ordinal);
            }

            source.Add("config/" + Path.GetFileName(file), text);
        }

        return ConfigLoader.Load(source);
    }

    // --- вниз ---

    [Theory]
    [InlineData(SupportLevel.L4, SupportLevel.L3)]
    [InlineData(SupportLevel.L3, SupportLevel.L2)]
    [InlineData(SupportLevel.L2, SupportLevel.L1)]
    public void ThreeGoodInRow_StepsDown(SupportLevel from, SupportLevel to)
    {
        SupportDecision d = Decide(new(from), H(Good(), Good(), Good()));
        Assert.Equal(new SupportState(to), d.State);
        Assert.Equal(SupportReason.StepDown, d.Reason);
    }

    [Fact]
    public void TwoGood_IsNotEnough_AndAnOldErrorBeforeThreeDoesNotMatter()
    {
        Assert.Equal(SupportReason.NoChange, Decide(new(SupportLevel.L3), H(Good(), Good())).Reason);
        Assert.Equal(SupportReason.StepDown, Decide(new(SupportLevel.L3), H(ProcessError(), Good(), Good(), Good())).Reason);
    }

    [Fact]
    public void BadAttemptInTheMiddle_BreaksTheStreak()
    {
        Assert.Equal(SupportReason.NoChange, Decide(new(SupportLevel.L3), H(Good(), new(false, 0.9), Good(), Good())).Reason);
        Assert.Equal(SupportReason.NoChange, Decide(new(SupportLevel.L3), H(Good(), new(null, 0.9), Good(), Good())).Reason);
    }

    [Theory]
    [InlineData("learning", 0.60)]
    [InlineData("mastered", 0.70)]
    [InlineData("stable", 0.75)]
    public void FormThreshold_BothSidesOfTheBoundary_ByStatus(string status, double threshold)
    {
        var at = H(Good(threshold), Good(threshold), Good(threshold));
        Assert.Equal(SupportReason.StepDown, Decide(new(SupportLevel.L3), at, status).Reason);
        var below = H(Good(threshold), Good(threshold - 0.01), Good(threshold));
        Assert.Equal(SupportReason.NoChange, Decide(new(SupportLevel.L3), below, status).Reason);
    }

    [Fact]
    public void FormUnknown_BreaksTheStreak()
    {
        Assert.Equal(SupportReason.NoChange, Decide(new(SupportLevel.L3), H(Good(), new(true, null), Good())).Reason);
    }

    [Fact]
    public void L1_RaisesMemoryDelayStepBeforeGoingToL0()
    {
        var h = H(Good(), Good(), Good());
        SupportDecision d = Decide(new(SupportLevel.L1, 0), h);
        Assert.Equal(new SupportState(SupportLevel.L1, 1), d.State);
        Assert.Equal(SupportReason.MemoryDelayRaised, d.Reason);
        Assert.Equal(new SupportState(SupportLevel.L1, 3), Decide(new(SupportLevel.L1, 2), h).State);
        SupportDecision last = Decide(new(SupportLevel.L1, 3), h);
        Assert.Equal(new SupportState(SupportLevel.L0, 0), last.State);
        Assert.Equal(SupportReason.StepDown, last.Reason);
    }

    // --- вверх ---

    [Theory]
    [InlineData(SupportLevel.L0, SupportLevel.L1)]
    [InlineData(SupportLevel.L1, SupportLevel.L2)]
    [InlineData(SupportLevel.L3, SupportLevel.L4)]
    public void TwoProcessErrorsInRow_StepsUp(SupportLevel from, SupportLevel to)
    {
        SupportDecision d = Decide(new(from, 0), H(ProcessError(), ProcessError()));
        Assert.Equal(new SupportState(to), d.State);
        Assert.Equal(SupportReason.StepUpProcessErrors, d.Reason);
    }

    [Fact]
    public void OneProcessError_OrNonConsecutive_DoesNotStepUp()
    {
        Assert.Equal(SupportReason.NoChange, Decide(new(SupportLevel.L2), H(ProcessError())).Reason);
        Assert.Equal(SupportReason.NoChange, Decide(new(SupportLevel.L2), H(ProcessError(), Good(), ProcessError())).Reason);
    }

    [Fact]
    public void StepUp_FromL1WithRaisedDelay_ResetsDelayStep()
    {
        Assert.Equal(new SupportState(SupportLevel.L2, 0), Decide(new(SupportLevel.L1, 2), H(ProcessError(), ProcessError())).State);
        Assert.Equal(new SupportState(SupportLevel.L1, 0), Decide(new(SupportLevel.L0, 0), H(ProcessError(), ProcessError())).State);
    }

    [Fact]
    public void Substitution_StepsUpAtOnce_AndBeatsGoodStreak()
    {
        SupportDecision d = Decide(new(SupportLevel.L2), H(Good(), Good(), new SupportAttempt(true, 0.95, Substitution: true)));
        Assert.Equal(new SupportState(SupportLevel.L3), d.State);
        Assert.Equal(SupportReason.StepUpSubstitution, d.Reason);
    }

    // --- границы ---

    [Fact]
    public void AboveL4_AndBelowL0_NoMovement()
    {
        SupportDecision top = Decide(new(SupportLevel.L4), H(ProcessError(), ProcessError()));
        Assert.Equal(new SupportState(SupportLevel.L4), top.State);
        Assert.Equal(SupportReason.AtTop, top.Reason);
        SupportDecision bottom = Decide(new(SupportLevel.L0, 0), H(Good(), Good(), Good()));
        Assert.Equal(new SupportState(SupportLevel.L0), bottom.State);
        Assert.Equal(SupportReason.AtBottom, bottom.Reason);
        Assert.Equal(SupportReason.AtTop, Decide(new(SupportLevel.L4), H(new SupportAttempt(false, 0.9, Substitution: true))).Reason);
    }

    [Fact]
    public void SessionLimit_TwoStepsDown_ThirdBlocked_ButUpStillWorks()
    {
        var good = H(Good(), Good(), Good());
        Assert.Equal(SupportReason.StepDown, Decide(new(SupportLevel.L4), good, down: 1).Reason);
        SupportDecision blocked = Decide(new(SupportLevel.L3), good, down: 2);
        Assert.Equal(SupportReason.SessionDownLimit, blocked.Reason);
        Assert.Equal(new SupportState(SupportLevel.L3), blocked.State);
        Assert.Equal(SupportReason.StepUpProcessErrors, Decide(new(SupportLevel.L3), H(ProcessError(), ProcessError()), down: 2).Reason);
        // рост задержки на L1 — не ступень уровня
        Assert.Equal(SupportReason.MemoryDelayRaised, Decide(new(SupportLevel.L1, 0), good, down: 2).Reason);
    }

    // --- режим ---

    [Fact]
    public void NotAdaptive_FirstEncounter_NeverMoves()
    {
        SupportDecision d = Decide(new(SupportLevel.L3), H(Good(), Good(), Good()), adaptive: false);
        Assert.Equal(new SupportState(SupportLevel.L3), d.State);
        Assert.Equal(SupportReason.NotAdaptive, d.Reason);
        Assert.Equal(SupportReason.NotAdaptive, Decide(new(SupportLevel.L3), H(ProcessError(), ProcessError()), adaptive: false).Reason);
    }

    [Fact]
    public void MeasurementOnly_AndImplicit_AreIgnored()
    {
        var h = H(Good(), new SupportAttempt(false, 0.1, MeasurementOnly: true), Good(), new SupportAttempt(false, 0.1, Implicit: true), Good());
        Assert.Equal(SupportReason.StepDown, Decide(new(SupportLevel.L3), h).Reason);
        var onlyIgnored = H(new SupportAttempt(false, 0, MeasurementOnly: true), new SupportAttempt(false, 0, MeasurementOnly: true));
        Assert.Equal(SupportReason.NoChange, Decide(new(SupportLevel.L3), onlyIgnored).Reason);
        Assert.Equal(SupportReason.NoChange, Decide(new(SupportLevel.L3), default).Reason);
    }

    [Fact]
    public void UnknownStatusKey_AndBadDelayStep_Throw()
    {
        Assert.Throws<ArgumentException>(() => Decide(new(SupportLevel.L3), H(Good()), "nope"));
        Assert.Throws<ArgumentException>(() => Decide(new(SupportLevel.L1, 4), H(Good())));
    }

    // --- задержки ---

    [Theory]
    [InlineData(0, 1000)]
    [InlineData(1, 3000)]
    [InlineData(2, 6000)]
    [InlineData(3, 10000)]
    [InlineData(9, 10000)]
    public void MemoryDelay_L1_ByStep_FromConfig(int step, int expected) =>
        Assert.Equal(expected, Rules().MemoryDelayMs(SupportLevel.L1, step));

    [Fact]
    public void MemoryDelay_OtherLevels()
    {
        SupportRules r = Rules();
        Assert.Equal(1000, r.MemoryDelayMs(SupportLevel.L2));
        Assert.Null(r.MemoryDelayMs(SupportLevel.L4));
        Assert.Null(r.MemoryDelayMs(SupportLevel.L3));
        Assert.Null(r.MemoryDelayMs(SupportLevel.L0));
    }

    // --- конфигурация ---

    [Fact]
    public void ChangedSnapshot_ChangesResult()
    {
        SupportRules r = Rules(Modified(("\"downAfterCorrectInRow\": 3", "\"downAfterCorrectInRow\": 2"), ("[1000, 3000, 6000, 10000]", "[500, 700, 900, 1100]")));
        Assert.Equal(SupportReason.StepDown, Decide(new(SupportLevel.L3), H(Good(), Good()), r: r).Reason);
        Assert.Equal(700, r.MemoryDelayMs(SupportLevel.L1, 1));
        SupportRules strict = Rules(Modified(("\"mastered\": 0.70, \"stable\"", "\"mastered\": 0.80, \"stable\"")));
        Assert.Equal(SupportReason.NoChange, Decide(new(SupportLevel.L3), H(Good(0.75), Good(0.75), Good(0.75)), "mastered", r: strict).Reason);
    }

    [Fact]
    public void MissingKey_AndWrongType_ThrowConfigException()
    {
        ConfigException missing = Assert.Throws<ConfigException>(() => SupportConfig.FromSnapshot(Modified(("\"maxDownStepsPerSession\"", "\"maxDownStepsPerSessionX\""))));
        Assert.Contains("maxDownStepsPerSession", missing.Message);
        Assert.Throws<ConfigException>(() => SupportConfig.FromSnapshot(Modified(("\"upAfterProcessErrorsInRow\": 2", "\"upAfterProcessErrorsInRow\": \"two\""))));
        Assert.Throws<ConfigException>(() => SupportConfig.FromSnapshot(Modified(("[1000, 3000, 6000, 10000]", "[1000, 500]"))));
        Assert.Throws<ConfigException>(() => PauseStatsConfig.FromSnapshot(Modified(("\"pauseStatsMinSamples\": 10", "\"pauseStatsMinSamples\": 0"))));
        Assert.Throws<ConfigException>(() => PauseStatsConfig.FromSnapshot(Modified(("\"pauseStatsMinSamples\": 10", "\"pauseStatsMinSamplesX\": 10"))));
        Assert.Throws<ConfigException>(() => PauseStatsConfig.FromSnapshot(Modified(("\"pauseStatsMinSamples\": 10", "\"pauseStatsMinSamples\": true"))));
    }

    // --- паузы ---

    [Fact]
    public void Pauses_EmptyAndSingle()
    {
        Assert.Equal(new PauseSummary(0, null), PauseLedger.Empty.Summary(PauseKind.Word));
        PauseSummary one = PauseLedger.Empty.Add(PauseKind.Word, [400]).Summary(PauseKind.Word);
        Assert.Equal(1, one.Samples);
        Assert.Equal(TimeSpan.FromMilliseconds(400), one.Median);
    }

    [Fact]
    public void Pauses_OddAndEvenMedian_Unsorted()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(300), PauseLedger.Empty.Add(PauseKind.Word, [900, 100, 300]).Summary(PauseKind.Word).Median);
        PauseSummary even = PauseLedger.Empty.Add(PauseKind.Word, [900, 100, 300, 500]).Summary(PauseKind.Word);
        Assert.Equal(4, even.Samples);
        Assert.Equal(TimeSpan.FromMilliseconds(400), even.Median);
    }

    [Fact]
    public void Pauses_SeparateByKind_AndImmutable()
    {
        PauseLedger a = PauseLedger.Empty.Add(PauseKind.Word, [1000, 2000]);
        PauseLedger b = a.Add(PauseKind.Letter, [100]).Add(PauseKind.Word, [3000]);
        Assert.Equal(2, a.Summary(PauseKind.Word).Samples);
        Assert.Equal(0, a.Summary(PauseKind.Letter).Samples);
        Assert.Equal(TimeSpan.FromMilliseconds(2000), b.Summary(PauseKind.Word).Median);
        Assert.Equal(TimeSpan.FromMilliseconds(100), b.Summary(PauseKind.Letter).Median);
        Assert.Equal(PauseSummary.Empty, b.Summary(PauseKind.Phrase));
        Assert.Same(a, a.Add(PauseKind.Word, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => a.Add(PauseKind.Word, [-1]));
    }

    [Fact]
    public void Pauses_MinSamples_BothSides_AndChangedConfig()
    {
        PauseStatsConfig cfg = PauseStatsConfig.FromSnapshot(LeitnerTestSupport.RealSnapshot());
        Assert.Equal(10, cfg.MinSamples);
        PauseLedger nine = PauseLedger.Empty.Add(PauseKind.Word, Enumerable.Repeat(300, 9));
        Assert.False(cfg.IsReliable(nine.Summary(PauseKind.Word)));
        Assert.True(cfg.IsReliable(nine.Add(PauseKind.Word, [300]).Summary(PauseKind.Word)));
        Assert.False(cfg.IsReliable(PauseSummary.Empty));
        PauseStatsConfig loose = PauseStatsConfig.FromSnapshot(Modified(("\"pauseStatsMinSamples\": 10", "\"pauseStatsMinSamples\": 5")));
        Assert.True(loose.IsReliable(nine.Summary(PauseKind.Word)));
    }
}
