using PenForLang.Core;
using PenForLang.Core.Config;

namespace PenForLang.Learner.Tests;

/// <summary>Правила опоры М §4.1 (адаптивный режим), задержки «по памяти» и статистика пауз (T1.21).</summary>
public class SupportTests
{
    private static SupportRules Rules(ConfigSnapshot? s = null) => new(SupportConfig.FromSnapshot(s ?? LeitnerTestSupport.RealSnapshot()));

    private static SupportAttempt Good(SupportLevel level, double form = 0.9) => new(level, true, form);

    private static SupportAttempt ProcessError(SupportLevel level) => new(level, false, 0.9);

    /// <summary>Подаёт попытки по одной; счётчик ступеней сессии ведёт сам по <c>CountsAsStepDown</c>.</summary>
    private static SupportDecision Run(SupportState st, IEnumerable<SupportAttempt> attempts, string status = "learning", bool adaptive = true, int down = 0, SupportRules? r = null)
    {
        r ??= Rules();
        SupportDecision d = new(st, SupportReason.NoChange);
        foreach (SupportAttempt a in attempts)
        {
            d = r.Decide(d.State, a, status, adaptive, down);
            if (d.CountsAsStepDown)
            {
                down++;
            }
        }

        return d;
    }

    private static IEnumerable<SupportAttempt> Rep(int n, SupportAttempt a) => Enumerable.Repeat(a, n);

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
        SupportDecision d = Run(new(from), Rep(3, Good(from)));
        Assert.Equal(new SupportState(to), d.State);
        Assert.Equal(SupportReason.StepDown, d.Reason);
        Assert.True(d.CountsAsStepDown);
    }

    [Fact]
    public void TwoGood_IsNotEnough_AndAnOldErrorBeforeThreeDoesNotMatter()
    {
        SupportDecision two = Run(new(SupportLevel.L3), Rep(2, Good(SupportLevel.L3)));
        Assert.Equal(SupportReason.NoChange, two.Reason);
        Assert.Equal(2, two.State.GoodInRow);
        var withOld = new[] { ProcessError(SupportLevel.L3) }.Concat(Rep(3, Good(SupportLevel.L3)));
        Assert.Equal(SupportReason.StepDown, Run(new(SupportLevel.L3), withOld).Reason);
    }

    [Fact]
    public void BadAttemptInTheMiddle_BreaksTheStreak()
    {
        const SupportLevel L = SupportLevel.L3;
        Assert.Equal(SupportReason.NoChange, Run(new(L), [Good(L), new(L, false, 0.9), Good(L), Good(L)]).Reason);
        Assert.Equal(SupportReason.NoChange, Run(new(L), [Good(L), new(L, null, 0.9), Good(L), Good(L)]).Reason);
        Assert.Equal(SupportReason.NoChange, Run(new(L), [Good(L), new(L, true, null), Good(L), Good(L)]).Reason);
    }

    [Theory]
    [InlineData("learning", 0.60)]
    [InlineData("mastered", 0.70)]
    [InlineData("stable", 0.75)]
    [InlineData("automated", 0.75)]
    public void FormThreshold_BothSidesOfTheBoundary_ByStatus(string status, double threshold)
    {
        const SupportLevel L = SupportLevel.L3;
        Assert.Equal(SupportReason.StepDown, Run(new(L), Rep(3, Good(L, threshold)), status).Reason);
        Assert.Equal(SupportReason.NoChange, Run(new(L), [Good(L, threshold), Good(L, threshold - 0.01), Good(L, threshold)], status).Reason);
    }

    [Fact]
    public void Automated_UsesStableThreshold_AndDoesNotThrow()
    {
        SupportDecision d = Run(new(SupportLevel.L0), Rep(2, ProcessError(SupportLevel.L0)), "automated");
        Assert.Equal(SupportLevel.L1, d.State.Level);
    }

    [Fact]
    public void L1_RaisesMemoryDelayStepBeforeGoingToL0()
    {
        var three = Rep(3, Good(SupportLevel.L1)).ToArray();
        SupportDecision d = Run(new(SupportLevel.L1, 0), three);
        Assert.Equal(new SupportState(SupportLevel.L1, 1), d.State);
        Assert.Equal(SupportReason.MemoryDelayRaised, d.Reason);
        Assert.Equal(new SupportState(SupportLevel.L1, 3), Run(new(SupportLevel.L1, 2), three).State);
        SupportDecision last = Run(new(SupportLevel.L1, 3), three);
        Assert.Equal(new SupportState(SupportLevel.L0, 0), last.State);
        Assert.Equal(SupportReason.StepDown, last.Reason);
    }

    [Fact]
    public void AfterMemoryDelayRaised_OneGoodAttemptDoesNothing_NeedsFullSeries()
    {
        SupportRules r = Rules();
        SupportDecision raised = Run(new(SupportLevel.L1, 0), Rep(3, Good(SupportLevel.L1)), r: r);
        Assert.Equal(0, raised.State.GoodInRow);
        SupportDecision one = r.Decide(raised.State, Good(SupportLevel.L1), "learning", true, 1);
        Assert.Equal(SupportReason.NoChange, one.Reason);
        Assert.Equal(new SupportState(SupportLevel.L1, 1, 1), one.State);
        Assert.Equal(SupportReason.MemoryDelayRaised, Run(raised.State, Rep(3, Good(SupportLevel.L1)), down: 1, r: r).Reason);
    }

    [Fact]
    public void L1_LastStep_GoesToL0_UnderSessionLimit()
    {
        SupportDecision d = Run(new(SupportLevel.L1, 3), Rep(3, Good(SupportLevel.L1)), down: 1);
        Assert.Equal(new SupportState(SupportLevel.L0), d.State);
        SupportDecision blocked = Run(new(SupportLevel.L1, 3), Rep(3, Good(SupportLevel.L1)), down: 2);
        Assert.Equal(SupportReason.SessionDownLimit, blocked.Reason);
        Assert.Equal(SupportLevel.L1, blocked.State.Level);
    }

    // --- вверх ---

    [Theory]
    [InlineData(SupportLevel.L0, SupportLevel.L1)]
    [InlineData(SupportLevel.L1, SupportLevel.L2)]
    [InlineData(SupportLevel.L3, SupportLevel.L4)]
    public void TwoProcessErrorsInRow_StepsUp(SupportLevel from, SupportLevel to)
    {
        SupportDecision d = Run(new(from, 0), Rep(2, ProcessError(from)));
        Assert.Equal(new SupportState(to), d.State);
        Assert.Equal(SupportReason.StepUpProcessErrors, d.Reason);
        Assert.False(d.CountsAsStepDown);
    }

    [Fact]
    public void OneProcessError_OrNonConsecutive_DoesNotStepUp()
    {
        const SupportLevel L = SupportLevel.L2;
        Assert.Equal(SupportReason.NoChange, Run(new(L), [ProcessError(L)]).Reason);
        Assert.Equal(SupportReason.NoChange, Run(new(L), [ProcessError(L), Good(L), ProcessError(L)]).Reason);
    }

    [Fact]
    public void StepUp_FromL1WithRaisedDelay_ResetsDelayStep()
    {
        Assert.Equal(new SupportState(SupportLevel.L2, 0), Run(new(SupportLevel.L1, 2), Rep(2, ProcessError(SupportLevel.L1))).State);
        Assert.Equal(new SupportState(SupportLevel.L1, 0), Run(new(SupportLevel.L0, 0), Rep(2, ProcessError(SupportLevel.L0))).State);
    }

    [Theory]
    [InlineData(SupportLevel.L0, SupportLevel.L1)]
    [InlineData(SupportLevel.L3, SupportLevel.L4)]
    [InlineData(SupportLevel.L2, SupportLevel.L3)]
    public void Substitution_StepsUpAtOnce_AndBeatsGoodStreak(SupportLevel from, SupportLevel to)
    {
        var seq = Rep(2, Good(from)).Append(new SupportAttempt(from, true, 0.95, Substitution: true));
        SupportDecision d = Run(new(from), seq);
        Assert.Equal(new SupportState(to), d.State);
        Assert.Equal(SupportReason.StepUpSubstitution, d.Reason);
    }

    [Fact]
    public void Substitution_OnAnotherLevelAttempt_StillStepsUp()
    {
        SupportDecision d = Run(new(SupportLevel.L1), [new SupportAttempt(SupportLevel.L3, true, 0.9, Substitution: true)]);
        Assert.Equal(SupportLevel.L2, d.State.Level);
    }

    // --- границы ---

    [Fact]
    public void LevelNeverLeavesL4L0Range()
    {
        SupportDecision top = Run(new(SupportLevel.L4), Rep(2, ProcessError(SupportLevel.L4)));
        Assert.Equal(SupportLevel.L4, top.State.Level);
        Assert.Equal(SupportReason.AtTop, top.Reason);
        SupportDecision bottom = Run(new(SupportLevel.L0, 0), Rep(3, Good(SupportLevel.L0)));
        Assert.Equal(SupportLevel.L0, bottom.State.Level);
        Assert.Equal(SupportReason.AtBottom, bottom.Reason);
        Assert.Equal(SupportReason.AtTop, Run(new(SupportLevel.L4), [new SupportAttempt(SupportLevel.L4, false, 0.9, Substitution: true)]).Reason);
    }

    [Fact]
    public void SessionLimit_TwoDownSteps_ThirdBlocked_ButUpStillWorks()
    {
        var good = Rep(3, Good(SupportLevel.L3)).ToArray();
        Assert.Equal(SupportReason.StepDown, Run(new(SupportLevel.L3), good, down: 1).Reason);
        SupportDecision blocked = Run(new(SupportLevel.L3), good, down: 2);
        Assert.Equal(SupportReason.SessionDownLimit, blocked.Reason);
        Assert.Equal(SupportLevel.L3, blocked.State.Level);
        Assert.Equal(SupportReason.StepUpProcessErrors, Run(new(SupportLevel.L3), Rep(2, ProcessError(SupportLevel.L3)), down: 2).Reason);
    }

    [Fact]
    public void SessionLimit_CountsMemoryDelayRaise_AsDownStep()
    {
        // L1: рост задержки (1-й шаг вниз), ещё рост (2-й), третий блокирован лимитом.
        SupportDecision d = Run(new(SupportLevel.L1, 0), Rep(9, Good(SupportLevel.L1)));
        Assert.Equal(new SupportState(SupportLevel.L1, 2, 3), d.State);
        Assert.Equal(SupportReason.SessionDownLimit, d.Reason);
        Assert.Equal(SupportReason.MemoryDelayRaised, Run(new(SupportLevel.L1, 0), Rep(3, Good(SupportLevel.L1)), down: 1).Reason);
    }

    // --- режим и какие попытки считаются ---

    [Fact]
    public void NotAdaptive_FirstEncounter_NeverMoves()
    {
        SupportDecision d = Run(new(SupportLevel.L3), Rep(3, Good(SupportLevel.L3)), adaptive: false);
        Assert.Equal(new SupportState(SupportLevel.L3), d.State);
        Assert.Equal(SupportReason.NotAdaptive, d.Reason);
        Assert.Equal(SupportReason.NotAdaptive, Run(new(SupportLevel.L3), Rep(2, ProcessError(SupportLevel.L3)), adaptive: false).Reason);
    }

    [Fact]
    public void IgnoredAttempts_NeitherCountNorBreakTheSeries()
    {
        const SupportLevel L = SupportLevel.L3;
        SupportAttempt[] noise =
        [
            new(L, false, 0.1, MeasurementOnly: true),
            new(L, false, 0.1, Implicit: true),
            new(L, false, 0.1, LowConfidence: true),
            new(L, false, 0.1, GaveUp: true),
            new(SupportLevel.L1, false, 0.1),
        ];
        var seq = new[] { Good(L), noise[0], Good(L), noise[1], noise[2], noise[3], noise[4], Good(L) };
        Assert.Equal(SupportReason.StepDown, Run(new(L), seq).Reason);
        SupportDecision ignored = Run(new(L, 0, 2, 0), [noise[0]]);
        Assert.Equal(SupportReason.Ignored, ignored.Reason);
        Assert.Equal(new SupportState(L, 0, 2, 0), ignored.State);
    }

    [Fact]
    public void Hint_BreaksGoodSeries_ButIsNotProcessError()
    {
        const SupportLevel L = SupportLevel.L3;
        var hint = new SupportAttempt(L, true, 0.95, HintUsed: true);
        Assert.Equal(SupportReason.NoChange, Run(new(L), [Good(L), Good(L), hint, Good(L)]).Reason);
        SupportDecision afterErr = Run(new(L), [ProcessError(L), hint]);
        Assert.Equal(0, afterErr.State.ProcessErrorsInRow);
        Assert.Equal(SupportReason.NoChange, Run(new(L), [ProcessError(L), hint, ProcessError(L)]).Reason);
    }

    [Fact]
    public void AttemptsOnAnotherLevel_AreSkipped()
    {
        SupportDecision d = Run(new(SupportLevel.L1), Rep(3, Good(SupportLevel.L3)));
        Assert.Equal(new SupportState(SupportLevel.L1), d.State);
        Assert.Equal(SupportReason.Ignored, d.Reason);
        Assert.Equal(SupportReason.Ignored, Run(new(SupportLevel.L1), Rep(2, ProcessError(SupportLevel.L3))).Reason);
    }

    [Fact]
    public void UnknownStatusKey_AndNegativeStep_Throw()
    {
        Assert.Throws<ArgumentException>(() => Run(new(SupportLevel.L3), [Good(SupportLevel.L3)], "nope"));
        Assert.Throws<ArgumentException>(() => Run(new(SupportLevel.L1, -1), [Good(SupportLevel.L1)]));
    }

    [Fact]
    public void StepBeyondList_IsClampedToLast_AndNonL1StepIsNormalized()
    {
        SupportDecision clamped = Run(new(SupportLevel.L1, 9), [ProcessError(SupportLevel.L1)]);
        Assert.Equal(3, clamped.State.MemoryDelayStep);
        Assert.Equal(SupportLevel.L0, Run(new(SupportLevel.L1, 9), Rep(3, Good(SupportLevel.L1))).State.Level);
        SupportDecision norm = Run(new(SupportLevel.L3, 2), [Good(SupportLevel.L3)]);
        Assert.Equal(0, norm.State.MemoryDelayStep);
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
        Assert.Equal(SupportReason.StepDown, Run(new(SupportLevel.L3), Rep(2, Good(SupportLevel.L3)), r: r).Reason);
        Assert.Equal(700, r.MemoryDelayMs(SupportLevel.L1, 1));
        SupportRules strict = Rules(Modified(("\"mastered\": 0.70, \"stable\"", "\"mastered\": 0.80, \"stable\"")));
        Assert.Equal(SupportReason.NoChange, Run(new(SupportLevel.L3), Rep(3, Good(SupportLevel.L3, 0.75)), "mastered", r: strict).Reason);
    }

    [Fact]
    public void ShorterDelayList_ClampsStoredStep()
    {
        SupportRules r = Rules(Modified(("[1000, 3000, 6000, 10000]", "[1000, 3000]")));
        SupportDecision d = Run(new(SupportLevel.L1, 3), [ProcessError(SupportLevel.L1)], r: r);
        Assert.Equal(1, d.State.MemoryDelayStep);
    }

    [Fact]
    public void MissingKey_AndWrongType_ThrowConfigException()
    {
        ConfigException missing = Assert.Throws<ConfigException>(() => SupportConfig.FromSnapshot(Modified(("\"maxDownStepsPerSession\"", "\"maxDownStepsPerSessionX\""))));
        Assert.Contains("maxDownStepsPerSession", missing.Message);
        Assert.Throws<ConfigException>(() => SupportConfig.FromSnapshot(Modified(("\"upAfterProcessErrorsInRow\": 2", "\"upAfterProcessErrorsInRow\": \"two\""))));
        // Ключа окна в thresholds.json и схеме пока нет (добавит оркестратор): чтение даёт ConfigException со своим ключом.
        ConfigException noWindow = Assert.Throws<ConfigException>(() => PauseLedgerConfig.FromSnapshot(LeitnerTestSupport.RealSnapshot()));
        Assert.Contains("pauseStatsWindowSamples", noWindow.Message);
    }

    [Theory]
    [InlineData("\"downAfterCorrectInRow\": 3", "\"downAfterCorrectInRow\": 0")]
    [InlineData("\"upAfterProcessErrorsInRow\": 2", "\"upAfterProcessErrorsInRow\": 0")]
    [InlineData("\"maxDownStepsPerSession\": 2", "\"maxDownStepsPerSession\": -1")]
    [InlineData("[1000, 3000, 6000, 10000]", "[]")]
    [InlineData("[1000, 3000, 6000, 10000]", "[-1, 3000]")]
    [InlineData("[1000, 3000, 6000, 10000]", "[3000, 1000]")]
    [InlineData("\"learning\": 0.60", "\"learning\": 1.5")]
    [InlineData("\"learning\": 0.60", "\"learning\": 0")]
    public void InvalidSupportConfig_Throws(string from, string to) =>
        Assert.Throws<ConfigException>(() => SupportConfig.FromSnapshot(Modified((from, to))));

    // --- паузы ---

    // Окно задаём напрямую: ключа нет в схеме, загрузчик конфигурации его не примет. Порог паузы — из настоящего снимка.
    private static PauseLedger Ledger(int window = 5, int? minPauseMs = null) =>
        PauseLedger.Create(new PauseLedgerConfig(window, minPauseMs ?? LeitnerTestSupport.RealSnapshot().GetInt(SupportConfigKeys.PauseInsideWordMs)));

    [Fact]
    public void Pauses_EmptyAndSingle()
    {
        PauseLedger l = Ledger();
        Assert.Equal(new PauseSummary(0, null), l.Summary(PauseKind.Word));
        PauseSummary one = l.Add(PauseKind.Word, [400]).Summary(PauseKind.Word);
        Assert.Equal(1, one.Samples);
        Assert.Equal(TimeSpan.FromMilliseconds(400), one.Median);
    }

    [Fact]
    public void Pauses_OddAndEvenMedian_Unsorted()
    {
        PauseLedger l = Ledger(50);
        Assert.Equal(TimeSpan.FromMilliseconds(500), l.Add(PauseKind.Word, [900, 300, 500]).Summary(PauseKind.Word).Median);
        PauseSummary even = l.Add(PauseKind.Word, [900, 300, 500, 700]).Summary(PauseKind.Word);
        Assert.Equal(4, even.Samples);
        Assert.Equal(TimeSpan.FromMilliseconds(600), even.Median);
    }

    [Fact]
    public void Pauses_SeparateByKind_AndImmutable()
    {
        PauseLedger a = Ledger().Add(PauseKind.Word, [1000, 2000]);
        PauseLedger b = a.Add(PauseKind.Letter, [300]).Add(PauseKind.Word, [3000]);
        Assert.Equal(2, a.Summary(PauseKind.Word).Samples);
        Assert.Equal(0, a.Summary(PauseKind.Letter).Samples);
        Assert.Equal(TimeSpan.FromMilliseconds(2000), b.Summary(PauseKind.Word).Median);
        Assert.Equal(TimeSpan.FromMilliseconds(300), b.Summary(PauseKind.Letter).Median);
        Assert.Equal(PauseSummary.Empty, b.Summary(PauseKind.Phrase));
        Assert.Same(a, a.Add(PauseKind.Word, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => a.Add(PauseKind.Word, [-1]));
    }

    [Fact]
    public void Pauses_Window_KeepsLastN_OldOnesDropped()
    {
        PauseLedger l = Ledger().Add(PauseKind.Word, [300, 400, 500, 600, 700, 800, 900]);
        Assert.Equal([500, 600, 700, 800, 900], l.Samples(PauseKind.Word));
        Assert.Equal(5, l.Summary(PauseKind.Word).Samples);
        Assert.Equal(TimeSpan.FromMilliseconds(700), l.Summary(PauseKind.Word).Median);
        Assert.Equal(7, Ledger(7).Add(PauseKind.Word, [300, 400, 500, 600, 700, 800, 900]).Summary(PauseKind.Word).Samples);
    }

    [Fact]
    public void Pauses_ShorterThanInsideWordThreshold_AreRejected_BoundaryAccepted()
    {
        PauseLedger l = Ledger().Add(PauseKind.Word, [249, 250, 100]);
        Assert.Equal([250], l.Samples(PauseKind.Word));
        Assert.Equal(2, Ledger(minPauseMs: 100).Add(PauseKind.Word, [249, 100, 99]).Summary(PauseKind.Word).Samples);
    }

    [Fact]
    public void Pauses_RoundTrip_ThroughStoredSamples()
    {
        PauseLedger l = Ledger().Add(PauseKind.Word, [300, 400, 500]).Add(PauseKind.Letter, [260]);
        PauseLedger back = Ledger().Restore(PauseKind.Word, l.Samples(PauseKind.Word)).Restore(PauseKind.Letter, l.Samples(PauseKind.Letter));
        Assert.Equal(l.Summary(PauseKind.Word), back.Summary(PauseKind.Word));
        Assert.Equal(l.Summary(PauseKind.Letter), back.Summary(PauseKind.Letter));
        Assert.Equal(l.Samples(PauseKind.Word), back.Samples(PauseKind.Word));
        Assert.Equal([500, 600, 700, 800, 900], Ledger().Restore(PauseKind.Word, [300, 400, 500, 600, 700, 800, 900]).Samples(PauseKind.Word));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ledger().Restore(PauseKind.Word, [-5]));
    }
}
