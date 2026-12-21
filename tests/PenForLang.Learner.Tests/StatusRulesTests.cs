using PenForLang.Core;
using PenForLang.Core.Config;
using static PenForLang.Learner.Tests.StatusTestSupport;

namespace PenForLang.Learner.Tests;

/// <summary>Табличные тесты правил статусов по М §8.2 (T1.20): буква, диграф, понижения.</summary>
public sealed class StatusRulesTests
{
    // --- ступени буквы ---

    [Theory]
    [InlineData(false, false, MasteryStatus.Locked)]
    [InlineData(true, false, MasteryStatus.Locked)]
    [InlineData(false, true, MasteryStatus.Locked)]
    [InlineData(true, true, MasteryStatus.Learning)]
    public void Letter_LockedOrLearning_ByDemoAndCopy(bool demo, bool copy, MasteryStatus expected)
    {
        var d = Rules().EvaluateLetter(Letter([], demo: demo, copy: copy));
        Assert.Equal(expected, d.Status);
    }

    [Theory]
    [InlineData(SupportLevel.L1, AttemptMode.Memory, AttemptOutcome.Correct, MasteryStatus.Familiar)]
    [InlineData(SupportLevel.L0, AttemptMode.Dictation, AttemptOutcome.Correct, MasteryStatus.Familiar)]
    [InlineData(SupportLevel.L2, AttemptMode.Memory, AttemptOutcome.Correct, MasteryStatus.Learning)]   // опора выше L1 — не по памяти
    [InlineData(SupportLevel.L1, AttemptMode.Copy, AttemptOutcome.Correct, MasteryStatus.Learning)]
    [InlineData(SupportLevel.L1, AttemptMode.Trace, AttemptOutcome.Correct, MasteryStatus.Learning)]
    [InlineData(SupportLevel.L1, AttemptMode.Diagnostic, AttemptOutcome.Correct, MasteryStatus.Learning)]
    [InlineData(SupportLevel.L1, AttemptMode.Memory, AttemptOutcome.Slow, MasteryStatus.Learning)]
    [InlineData(SupportLevel.L1, AttemptMode.Memory, AttemptOutcome.Wrong, MasteryStatus.Learning)]
    public void Letter_Familiar_NeedsCorrectFromMemory(SupportLevel level, AttemptMode mode, AttemptOutcome outcome, MasteryStatus expected)
    {
        var d = Rules().EvaluateLetter(Letter([At(1, 0, level, mode, outcome)]));
        Assert.Equal(expected, d.Status);
    }

    [Fact]
    public void Letter_Mastered_Baseline()
    {
        var d = Rules().EvaluateLetter(Letter(MasteredSet()));
        Assert.Equal(MasteryStatus.Mastered, d.Status);
        Assert.Equal(StatusReason.Promoted, d.Reason);
        Assert.True(d.Promoted);
    }

    [Fact]
    public void Letter_Mastered_FormBoundary_BothSides()
    {
        Assert.Equal(MasteryStatus.Mastered, Rules().EvaluateLetter(Letter(MasteredSet(formOfThird: 0.70))).Status);
        Assert.Equal(MasteryStatus.Familiar, Rules().EvaluateLetter(Letter(MasteredSet(formOfThird: 0.69))).Status);
        Assert.Equal(MasteryStatus.Familiar, Rules().EvaluateLetter(Letter(MasteredSet(formOfThird: null))).Status);
    }

    [Fact]
    public void Letter_Mastered_NeedsThreeCorrect()
    {
        var two = MasteredSet().Take(2).ToList();
        Assert.Equal(MasteryStatus.Familiar, Rules().EvaluateLetter(Letter(two)).Status);
    }

    [Fact]
    public void Letter_Mastered_NeedsTwoDays()
    {
        List<StatusAttempt> oneDay = [At(1, 0), At(2, 0, mode: AttemptMode.Dictation), At(3, 0)];
        List<StatusAttempt> twoDays = [At(1, 0), At(2, 0, mode: AttemptMode.Dictation), At(3, 1)];
        Assert.Equal(MasteryStatus.Familiar, Rules().EvaluateLetter(Letter(oneDay)).Status);
        Assert.Equal(MasteryStatus.Mastered, Rules().EvaluateLetter(Letter(twoDays)).Status);
    }

    [Fact]
    public void Letter_Mastered_NeedsDictation_UnlessConfigSaysNo()
    {
        List<StatusAttempt> noDictation = [At(1, 0), At(2, 1), At(3, 2)];
        Assert.Equal(MasteryStatus.Familiar, Rules().EvaluateLetter(Letter(noDictation)).Status);
        var relaxed = Rules(With(StatusConfig.Keys.MasteredRequiresDictation, "false"));
        Assert.Equal(MasteryStatus.Mastered, relaxed.EvaluateLetter(Letter(noDictation)).Status);
    }

    [Theory]
    [InlineData(4, 3, 8, MasteryStatus.Stable)]
    [InlineData(3, 3, 8, MasteryStatus.Mastered)]   // коробка 3 < 4
    [InlineData(4, 2, 8, MasteryStatus.Mastered)]   // контекстов 2 < 3
    [InlineData(4, 3, 7, MasteryStatus.Stable)]     // интервал ровно 7 дней
    [InlineData(4, 3, 6, MasteryStatus.Mastered)]   // интервал 6 < 7
    public void Letter_Stable_Boundaries(int box, int contexts, int gapDays, MasteryStatus expected)
    {
        var d = Rules().EvaluateLetter(Letter(StableSet(gapDays), box: box, contexts: contexts));
        Assert.Equal(expected, d.Status);
    }

    [Fact]
    public void Letter_Stable_NeedsL0_NotL1()
    {
        var set = StableSet(8);
        set[^1] = set[^1] with { Level = SupportLevel.L1 };
        Assert.Equal(MasteryStatus.Mastered, Rules().EvaluateLetter(Letter(set, box: 4, contexts: 3)).Status);
    }

    [Theory]
    [InlineData(StopErrorKind.Other, 0, MasteryStatus.Mastered)]    // стоп-ошибка в окне 10
    [InlineData(StopErrorKind.Process, 0, MasteryStatus.Mastered)]  // процессная тоже не даёт продвинуться (мягкий режим)
    public void Letter_Stable_BlockedByStopErrorInLast10(StopErrorKind stop, int unused, MasteryStatus expected)
    {
        _ = unused;
        var set = StableSet(8);
        set.Insert(1, At(100, 0, mode: AttemptMode.Memory, outcome: AttemptOutcome.Wrong, stop: stop));
        Reindex(set);
        Assert.Equal(expected, Rules().EvaluateLetter(Letter(set, box: 4, contexts: 3)).Status);
    }

    [Theory]
    [InlineData(6, MasteryStatus.Stable)]   // стоп-ошибка 11-я с конца: вне окна
    [InlineData(5, MasteryStatus.Mastered)] // 10-я с конца: в окне
    public void Letter_Stable_StopErrorWindowBoundary(int fillers, MasteryStatus expected)
    {
        var set = new List<StatusAttempt> { At(1, 0, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other) };
        for (int i = 0; i < fillers; i++)
        {
            set.Add(At(2 + i, 0, outcome: AttemptOutcome.Slow));
        }

        set.AddRange(StableSet(8));
        Reindex(set);
        Assert.Equal(expected, Rules().EvaluateLetter(Letter(set, box: 4, contexts: 3)).Status);
    }

    [Fact]
    public void Letter_Stable_BlockedByCrossAlphabetSubstitution()
    {
        var set = StableSet(8);
        set.Insert(1, At(100, 0, outcome: AttemptOutcome.Slow) with { CrossAlphabetSubstitution = true });
        Reindex(set);
        Assert.Equal(MasteryStatus.Mastered, Rules().EvaluateLetter(Letter(set, box: 4, contexts: 3)).Status);
    }

    [Theory]
    [InlineData(2, 0.60, true, MasteryStatus.Automated)]
    [InlineData(2, 0.59, true, MasteryStatus.Stable)]     // форма второго спринта ниже порога
    [InlineData(1, 0.90, true, MasteryStatus.Stable)]     // один спринт
    [InlineData(2, 0.90, false, MasteryStatus.Stable)]    // процесс неверен
    public void Letter_Automated_Boundaries(int sprints, double formOfLast, bool processOk, MasteryStatus expected)
    {
        var set = AutomatedSet(sprints, formOfLast, processOk);
        Assert.Equal(expected, Rules().EvaluateLetter(Letter(set, box: 4, contexts: 3)).Status);
    }

    [Fact]
    public void Letter_Automated_SprintsMustBeInRow()
    {
        var set = AutomatedSet(2, 0.9, true);
        set.Insert(set.Count - 1, At(90, 11, SupportLevel.L0, AttemptMode.Sprint, form: 0.9, processOk: false));
        Reindex(set);
        Assert.Equal(MasteryStatus.Stable, Rules().EvaluateLetter(Letter(set, box: 4, contexts: 3)).Status);
    }

    [Fact]
    public void Letter_StatusNeverDropsByLackOfEvidence()
    {
        var d = Rules().EvaluateLetter(Letter([], current: MasteryStatus.Stable, box: 1));
        Assert.Equal(MasteryStatus.Stable, d.Status);
        Assert.Equal(StatusReason.Unchanged, d.Reason);
    }

    [Fact]
    public void Digraph_UsesLetterLadder()
    {
        var input = Letter(StableSet(8), box: 4, contexts: 3);
        Assert.Equal(Rules().EvaluateLetter(input), Rules().EvaluateDigraph(input));
        Assert.Equal(MasteryStatus.Stable, Rules().EvaluateDigraph(input).Status);
        Assert.Equal(MasteryStatus.Mastered, Rules().EvaluateDigraph(Letter(MasteredSet())).Status);
        Assert.Equal(MasteryStatus.Learning, Rules().EvaluateDigraph(Letter([])).Status);
    }

    // --- понижения ---

    [Theory]
    [InlineData(MasteryStatus.Stable, SupportLevel.L0, StopErrorKind.Other, MasteryStatus.Mastered)]
    [InlineData(MasteryStatus.Automated, SupportLevel.L0, StopErrorKind.Other, MasteryStatus.Mastered)]   // две ступени вниз за раз
    [InlineData(MasteryStatus.Stable, SupportLevel.L1, StopErrorKind.Other, MasteryStatus.Stable)]        // не на L0
    [InlineData(MasteryStatus.Stable, SupportLevel.L0, StopErrorKind.None, MasteryStatus.Stable)]         // нет ошибки
    [InlineData(MasteryStatus.Stable, SupportLevel.L0, StopErrorKind.Process, MasteryStatus.Stable)]      // FR-7: точность не подтверждена
    public void Demote_StableToMastered_OnStopErrorAtL0_SoftMode(MasteryStatus current, SupportLevel level, StopErrorKind stop, MasteryStatus expected)
    {
        var d = Rules().EvaluateLetter(Letter([At(1, 0), At(2, 20, level, outcome: stop == StopErrorKind.None ? AttemptOutcome.Correct : AttemptOutcome.Wrong, stop: stop)], current: current, box: 5));
        Assert.Equal(expected, d.Status);
        Assert.Equal(expected < current, d.Demoted);
    }

    [Fact]
    public void Demote_ProcessStopErrorAtL0_WhenHard()
    {
        var hard = Rules(With("thresholds.processErrorsHard", "true"));
        var attempts = new List<StatusAttempt> { At(1, 0), At(2, 20, SupportLevel.L0, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Process) };
        var d = hard.EvaluateLetter(Letter(attempts, current: MasteryStatus.Stable, box: 5));
        Assert.Equal(MasteryStatus.Mastered, d.Status);
        Assert.Equal(StatusReason.DemotedStopErrorOnL0, d.Reason);
        Assert.Equal(2, d.HistoryCutoffId);
    }

    [Theory]
    [InlineData(true, StopErrorKind.Process, MasteryStatus.Mastered)]
    [InlineData(false, StopErrorKind.Process, MasteryStatus.Stable)]   // мягкий режим: не понижает
    [InlineData(true, StopErrorKind.None, MasteryStatus.Stable)]       // процесс верен
    public void Demote_ProcessErrorInSprint(bool hard, StopErrorKind stop, MasteryStatus expected)
    {
        var rules = Rules(With("thresholds.processErrorsHard", hard ? "true" : "false"));
        var attempts = new List<StatusAttempt>
        {
            At(1, 0),
            At(2, 20, SupportLevel.L1, AttemptMode.Sprint, stop == StopErrorKind.None ? AttemptOutcome.Correct : AttemptOutcome.Slow, stop: stop, processOk: stop == StopErrorKind.None),
        };
        var d = rules.EvaluateLetter(Letter(attempts, current: MasteryStatus.Stable, box: 5));
        Assert.Equal(expected, d.Status);
        if (expected == MasteryStatus.Mastered)
        {
            Assert.Equal(StatusReason.DemotedProcessErrorInSprint, d.Reason);
        }
    }

    [Fact]
    public void Demote_ProcessOkFalseWithoutStopFlag_IsProcessErrorInSprint()
    {
        var hard = Rules(With("thresholds.processErrorsHard", "true"));
        var attempts = new List<StatusAttempt> { At(1, 0, SupportLevel.L1, AttemptMode.Sprint, processOk: false) };
        Assert.Equal(MasteryStatus.Mastered, hard.EvaluateLetter(Letter(attempts, current: MasteryStatus.Automated, box: 5)).Status);
    }

    [Theory]
    [InlineData(1, 1, 1, MasteryStatus.Familiar)]   // две подряд в одной сессии
    [InlineData(1, 2, 1, MasteryStatus.Mastered)]   // в разных сессиях
    public void Demote_MasteredToFamiliar_TwoStopErrorsInRowInOneSession(int s1, int s2, int unused, MasteryStatus expected)
    {
        _ = unused;
        var attempts = new List<StatusAttempt>
        {
            At(1, 0),
            At(2, 5, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other, session: s1),
            At(3, 5, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other, session: s2),
        };
        var d = Rules().EvaluateLetter(Letter(attempts, current: MasteryStatus.Mastered));
        Assert.Equal(expected, d.Status);
        if (expected == MasteryStatus.Familiar)
        {
            Assert.Equal(StatusReason.DemotedStopErrorsInRow, d.Reason);
            Assert.Equal(3, d.HistoryCutoffId);
        }
    }

    [Fact]
    public void Demote_MasteredToFamiliar_NotWhenSeparatedByCorrectAttempt()
    {
        var attempts = new List<StatusAttempt>
        {
            At(1, 5, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other),
            At(2, 5),
            At(3, 5, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other),
        };
        Assert.Equal(MasteryStatus.Mastered, Rules().EvaluateLetter(Letter(attempts, current: MasteryStatus.Mastered)).Status);
    }

    [Fact]
    public void Demote_MasteredToFamiliar_ProcessStopErrors_OnlyWhenHard()
    {
        var attempts = new List<StatusAttempt>
        {
            At(1, 5, outcome: AttemptOutcome.Slow, stop: StopErrorKind.Process),
            At(2, 5, outcome: AttemptOutcome.Slow, stop: StopErrorKind.Process),
        };
        Assert.Equal(MasteryStatus.Mastered, Rules().EvaluateLetter(Letter(attempts, current: MasteryStatus.Mastered)).Status);
        var hard = Rules(With("thresholds.processErrorsHard", "true"));
        Assert.Equal(MasteryStatus.Familiar, hard.EvaluateLetter(Letter(attempts, current: MasteryStatus.Mastered)).Status);
    }

    [Fact]
    public void Demote_StopErrorsInRowAcrossStableDemotion_ReachFamiliarOnSecond()
    {
        var first = new List<StatusAttempt> { At(1, 0), At(2, 5, SupportLevel.L0, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other, session: 7) };
        var d1 = Rules().EvaluateLetter(Letter(first, current: MasteryStatus.Stable, box: 5));
        Assert.Equal(MasteryStatus.Mastered, d1.Status);
        var second = new List<StatusAttempt>(first) { At(3, 5, SupportLevel.L0, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other, session: 7) };
        var d2 = Rules().EvaluateLetter(Letter(second, current: d1.Status, box: 2, cutoff: d1.HistoryCutoffId));
        Assert.Equal(MasteryStatus.Familiar, d2.Status);
    }

    [Fact]
    public void Demote_DoesNotRepeat_OnSameHistory_AndDoesNotPromoteBack()
    {
        var attempts = new List<StatusAttempt>(MasteredSet())
        {
            At(10, 5, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other),
            At(11, 5, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other),
        };
        var d1 = Rules().EvaluateLetter(Letter(attempts, current: MasteryStatus.Mastered));
        Assert.Equal(MasteryStatus.Familiar, d1.Status);
        var d2 = Rules().EvaluateLetter(Letter(attempts, current: d1.Status, cutoff: d1.HistoryCutoffId));
        Assert.Equal(MasteryStatus.Familiar, d2.Status);   // три верных до ошибок не воскрешают «освоена»
        Assert.Equal(StatusReason.Unchanged, d2.Reason);
        Assert.Equal(d1.HistoryCutoffId, d2.HistoryCutoffId);
        // без границы истории повышение вернулось бы — граница нужна
        Assert.Equal(MasteryStatus.Mastered, Rules().EvaluateLetter(Letter(attempts, current: MasteryStatus.Familiar)).Status);
    }

    [Fact]
    public void Demote_FreshEvidenceAfterCutoff_PromotesAgain()
    {
        var attempts = new List<StatusAttempt>(MasteredSet())
        {
            At(10, 5, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other),
            At(11, 5, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other),
            At(12, 6), At(13, 7, mode: AttemptMode.Dictation), At(14, 8),
        };
        var d = Rules().EvaluateLetter(Letter(attempts, current: MasteryStatus.Familiar, cutoff: 11));
        Assert.Equal(MasteryStatus.Mastered, d.Status);
    }

    [Fact]
    public void LowConfidenceAndMeasurementOnly_ChangeNothing()
    {
        // не повышают
        var ignored = MasteredSet().Select(a => a with { Confidence = Confidence.Low }).ToList();
        Assert.Equal(MasteryStatus.Learning, Rules().EvaluateLetter(Letter(ignored)).Status);
        var probe = MasteredSet().Select(a => a with { MeasurementOnly = true }).ToList();
        Assert.Equal(MasteryStatus.Learning, Rules().EvaluateLetter(Letter(probe)).Status);

        // не понижают (В21, R11)
        var stopLow = new List<StatusAttempt> { At(1, 0, SupportLevel.L0, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other) with { Confidence = Confidence.Low } };
        Assert.Equal(MasteryStatus.Stable, Rules().EvaluateLetter(Letter(stopLow, current: MasteryStatus.Stable, box: 5)).Status);
        var stopProbe = new List<StatusAttempt> { At(1, 0, SupportLevel.L0, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other) with { MeasurementOnly = true } };
        Assert.Equal(MasteryStatus.Stable, Rules().EvaluateLetter(Letter(stopProbe, current: MasteryStatus.Stable, box: 5)).Status);
    }

    [Fact]
    public void MediumConfidence_Counts()
    {
        var set = MasteredSet().Select(a => a with { Confidence = Confidence.Medium }).ToList();
        Assert.Equal(MasteryStatus.Mastered, Rules().EvaluateLetter(Letter(set)).Status);
    }

    [Fact]
    public void Demotion_DoesNotTouchBoxes_ByContract()
    {
        // правило получает коробку только на чтение: решение не содержит поля коробки
        Assert.DoesNotContain(typeof(StatusDecision).GetProperties(), p => p.Name.Contains("Box", StringComparison.Ordinal));
    }

    [Fact]
    public void UnorderedAttempts_AreRejected()
    {
        List<StatusAttempt> bad = [At(2, 0), At(1, 1)];
        Assert.Throws<ArgumentException>(() => Rules().EvaluateLetter(Letter(bad)));
    }

    [Fact]
    public void Letter_StatusAboveKindMax_IsRejected_ForCapitalAndJoin()
    {
        Assert.Throws<ArgumentException>(() => Rules().EvaluateCapital(new CapitalStatusInput(MasteryStatus.Stable, [], true, true)));
        Assert.Throws<ArgumentException>(() => Rules().EvaluateJoin(new JoinStatusInput(MasteryStatus.Automated, [], true, true, false)));
    }

    // --- числа берутся из конфигурации ---

    [Fact]
    public void Numbers_ComeFromConfig_Letter()
    {
        var strict = Rules(With(StatusConfig.Keys.MasteredCorrect, "4"));
        Assert.Equal(MasteryStatus.Familiar, strict.EvaluateLetter(Letter(MasteredSet())).Status);
        var minForm = Rules(With(StatusConfig.Keys.MasteredMinForm, "0.95"));
        Assert.Equal(MasteryStatus.Familiar, minForm.EvaluateLetter(Letter(MasteredSet())).Status);
        var box = Rules(With(StatusConfig.Keys.StableHeadMinBox, "5"));
        Assert.Equal(MasteryStatus.Mastered, box.EvaluateLetter(Letter(StableSet(8), box: 4, contexts: 3)).Status);
        var interval = Rules(With(StatusConfig.Keys.StableHeadMinIntervalDays, "9"));
        Assert.Equal(MasteryStatus.Mastered, interval.EvaluateLetter(Letter(StableSet(8), box: 4, contexts: 3)).Status);
        var familiar = Rules(With(StatusConfig.Keys.FamiliarCorrect, "2"));
        Assert.Equal(MasteryStatus.Learning, familiar.EvaluateLetter(Letter([At(1, 0)])).Status);
        var rowRule = Rules(With(StatusConfig.Keys.DemoteStopErrorsInRow, "3"));
        List<StatusAttempt> two = [At(1, 5, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other), At(2, 5, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other)];
        Assert.Equal(MasteryStatus.Mastered, rowRule.EvaluateLetter(Letter(two, current: MasteryStatus.Mastered)).Status);
    }

    [Fact]
    public void Numbers_ComeFromConfig_Automated()
    {
        var three = Rules(With(StatusConfig.Keys.AutomatedSprintsInRow, "3"));
        Assert.Equal(MasteryStatus.Stable, three.EvaluateLetter(Letter(AutomatedSet(2, 0.9, true), box: 4, contexts: 3)).Status);
        var form = Rules(With(StatusConfig.Keys.AutomatedMinForm, "0.95"));
        Assert.Equal(MasteryStatus.Stable, form.EvaluateLetter(Letter(AutomatedSet(2, 0.9, true), box: 4, contexts: 3)).Status);
    }

    [Fact]
    public void ProcessErrorsHard_ComesFromConfig()
    {
        Assert.False(StatusConfig.FromSnapshot(RealSnapshotCached()).ProcessErrorsHard);
        Assert.True(StatusConfig.FromSnapshot(With("thresholds.processErrorsHard", "true")).ProcessErrorsHard);
    }

    // --- конфигурация: отсутствующий ключ и неверный тип ---

    [Fact]
    public void Config_RealFiles_Load()
    {
        var c = StatusConfig.FromSnapshot(RealSnapshotCached());
        Assert.Equal(3, c.MasteredCorrect);
        Assert.Equal(10, c.CapitalProcessWindow);
        Assert.Equal(0.65, c.CapitalMinForm);
    }

    [Theory]
    [MemberData(nameof(AllKeys))]
    public void Config_MissingKey_IsReported(string key)
    {
        var all = new Dictionary<string, string>();
        foreach (string k in AllKeysList)
        {
            if (k != key)
            {
                all[k] = k == ConfigKeys.ProcessErrorsHard || k == StatusConfig.Keys.MasteredRequiresDictation ? "true" : k.Contains("minForm", StringComparison.Ordinal) || k.EndsWith("Share", StringComparison.Ordinal) ? "0.5" : "2";
            }
        }

        var ex = Assert.Throws<ConfigException>(() => StatusConfig.FromSnapshot(ConfigSnapshot.FromRawValues(all)));
        Assert.Contains(key, ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(StatusConfig.Keys.MasteredCorrect, "\"three\"")]
    [InlineData(StatusConfig.Keys.MasteredCorrect, "2.5")]
    [InlineData(StatusConfig.Keys.MasteredMinForm, "\"high\"")]
    [InlineData(StatusConfig.Keys.MasteredRequiresDictation, "1")]
    [InlineData("thresholds.processErrorsHard", "\"no\"")]
    [InlineData(StatusConfig.Keys.CapitalProcessShare, "true")]
    [InlineData(StatusConfig.Keys.WordMeaningBox, "[3]")]
    public void Config_WrongType_IsConfigException(string key, string raw)
    {
        Assert.Throws<ConfigException>(() => StatusConfig.FromSnapshot(With(key, raw)));
    }

    [Theory]
    [InlineData(StatusConfig.Keys.MasteredCorrect, "0")]
    [InlineData(StatusConfig.Keys.MasteredMinForm, "1.5")]
    [InlineData(StatusConfig.Keys.CapitalProcessShare, "0")]
    [InlineData(StatusConfig.Keys.WordExtraLiftsAllowed, "-1")]
    public void Config_OutOfRange_IsConfigException(string key, string raw)
    {
        Assert.Throws<ConfigException>(() => StatusConfig.FromSnapshot(With(key, raw)));
    }

    [Fact]
    public void Config_AllProblemsInOneException()
    {
        var bad = With(StatusConfig.Keys.MasteredCorrect, "0").Overlay(new Dictionary<string, string> { [StatusConfig.Keys.CapitalMinForm] = "9" });
        var ex = Assert.Throws<ConfigException>(() => StatusConfig.FromSnapshot(bad));
        Assert.Equal(2, ex.Issues.Length);
    }

    public static TheoryData<string> AllKeys() => [.. AllKeysList];
}
