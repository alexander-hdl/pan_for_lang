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
    [InlineData(StopErrorKind.Other, MasteryStatus.Mastered)]    // стоп-ошибка в окне 10
    [InlineData(StopErrorKind.Process, MasteryStatus.Mastered)]  // процессная тоже не даёт продвинуться (мягкий режим)
    public void Letter_Stable_BlockedByStopErrorInLast10(StopErrorKind stop, MasteryStatus expected)
    {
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

        set.AddRange(StableSet(8).Skip(6));   // без предыстории: окно «устойчива» здесь образуют ошибка, прокладки и четыре попытки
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
        set.Insert(set.Count - 1, At(90, 13, SupportLevel.L0, AttemptMode.Sprint, form: 0.9, processOk: false, session: 99));
        Reindex(set);
        Assert.Equal(MasteryStatus.Stable, Rules().EvaluateLetter(Letter(set, box: 4, contexts: 3)).Status);
    }

    [Fact]
    public void Letter_Automated_TwoSprintAttemptsInOneSession_AreOneSprint()
    {
        var set = StableSet(8);
        set.Add(At(5, 11, SupportLevel.L0, AttemptMode.Sprint, processOk: true, session: 20));
        set.Add(At(6, 11, SupportLevel.L0, AttemptMode.Sprint, processOk: true, session: 20));
        Assert.Equal(MasteryStatus.Stable, Rules().EvaluateLetter(Letter(set, box: 4, contexts: 3)).Status);
        set.Add(At(7, 12, SupportLevel.L0, AttemptMode.Sprint, processOk: true, session: 21));
        Assert.Equal(MasteryStatus.Automated, Rules().EvaluateLetter(Letter(set, box: 4, contexts: 3)).Status);
    }

    [Fact]
    public void Letter_Automated_SprintsWithoutSession_DoNotCount()
    {
        var set = StableSet(8);
        set.Add(At(5, 11, SupportLevel.L0, AttemptMode.Sprint, processOk: true, noSession: true));
        set.Add(At(6, 12, SupportLevel.L0, AttemptMode.Sprint, processOk: true, noSession: true));
        Assert.Equal(MasteryStatus.Stable, Rules().EvaluateLetter(Letter(set, box: 4, contexts: 3)).Status);
    }

    [Fact]
    public void Letter_Automated_SprintsBeforeEnteringStable_DoNotCount()
    {
        // на момент входа в «устойчива» — попытка 10; спринты 5 и 6 были раньше
        var before = new List<StatusAttempt>
        {
            At(5, 11, SupportLevel.L0, AttemptMode.Sprint, processOk: true),
            At(6, 12, SupportLevel.L0, AttemptMode.Sprint, processOk: true),
            At(11, 20, SupportLevel.L0, AttemptMode.Sprint, processOk: true),
        };
        var d = Rules().EvaluateLetter(Letter(before, current: MasteryStatus.Stable, box: 4, contexts: 3, stableSince: 10, lastProcessed: 6));
        Assert.Equal(MasteryStatus.Stable, d.Status);   // один спринт после входа
        Assert.Equal(10, d.StableSinceAttemptId);
        before.Add(At(12, 21, SupportLevel.L0, AttemptMode.Sprint, processOk: true));
        Assert.Equal(MasteryStatus.Automated, Rules().EvaluateLetter(Letter(before, current: MasteryStatus.Stable, box: 4, contexts: 3, stableSince: 10, lastProcessed: 6)).Status);
        // тот же набор, если «устойчива» наступила до спринтов (граница — 0): Automated уже на втором спринте
        Assert.Equal(MasteryStatus.Automated, Rules().EvaluateLetter(Letter(before.Take(2).ToList(), current: MasteryStatus.Stable, box: 4, contexts: 3, stableSince: 4)).Status);
    }

    [Fact]
    public void Letter_NoJumpFromMasteredToAutomated_InOneCall()
    {
        // три предыдущих спринта уже есть; новая попытка 10 впервые выполняет критерий «устойчива»
        List<StatusAttempt> history = [.. Enumerable.Range(-5, 6).Select(i => At(i, 0, outcome: AttemptOutcome.Slow)), .. MasteredSet(),
            At(4, 3, SupportLevel.L0, AttemptMode.Sprint, processOk: true),
            At(5, 4, SupportLevel.L0, AttemptMode.Sprint, processOk: true),
            At(10, 20, SupportLevel.L0, interval: 8)];
        var d = Rules().EvaluateLetter(Letter(history, current: MasteryStatus.Mastered, box: 4, contexts: 3, lastProcessed: 5));
        Assert.Equal(MasteryStatus.Stable, d.Status);
        Assert.Equal(10, d.StableSinceAttemptId);
    }

    [Fact]
    public void Letter_StableSince_IsClearedOnDemotion()
    {
        var d = Rules().EvaluateLetter(Letter([At(11, 30, SupportLevel.L0, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other)],
            current: MasteryStatus.Stable, box: 4, stableSince: 10, lastProcessed: 10));
        Assert.Equal(MasteryStatus.Mastered, d.Status);
        Assert.Null(d.StableSinceAttemptId);
    }

    [Fact]
    public void Letter_StableSince_IsReturnedWhenFirstStable()
    {
        var d = Rules().EvaluateLetter(Letter(StableSet(8), box: 4, contexts: 3));
        Assert.Equal(MasteryStatus.Stable, d.Status);
        Assert.Equal(4, d.StableSinceAttemptId);
        Assert.Equal(4, d.LastProcessedAttemptId);
    }

    // --- интервал головной карточки (М §8.2, «устойчива») ---

    [Fact]
    public void Letter_Stable_ReachableForFrequentLetter_WithOneWeeklyReview()
    {
        var set = new List<StatusAttempt>();
        for (int i = 0; i < 57; i++)
        {
            set.Add(At(i + 1, i, SupportLevel.L0, i == 1 ? AttemptMode.Dictation : AttemptMode.Memory, interval: i == 30 ? 8 : (i % 2 == 0 ? 1 : null)));
        }

        var d = Rules().EvaluateLetter(Letter(set, box: 4, contexts: 3));
        Assert.Equal(MasteryStatus.Stable, d.Status);
        Assert.Equal(31, d.StableSinceAttemptId);   // вход — на попытке с интервалом 8
    }

    [Fact]
    public void Letter_Stable_NotReached_WhenNoReviewHadSevenDays()
    {
        var set = new List<StatusAttempt>();
        for (int i = 0; i < 57; i++)
        {
            set.Add(At(i + 1, i, SupportLevel.L0, i == 1 ? AttemptMode.Dictation : AttemptMode.Memory, interval: i % 3 == 0 ? 6 : null));
        }

        Assert.Equal(MasteryStatus.Mastered, Rules().EvaluateLetter(Letter(set, box: 4, contexts: 3)).Status);
    }

    // --- пакет попыток и каскад ---

    [Fact]
    public void Batch_StopThenCorrect_DemotesStable_AndSecondCallDoesNothing()
    {
        var batch = new List<StatusAttempt>
        {
            At(1, 0),
            At(2, 30, SupportLevel.L0, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other),
            At(3, 31, SupportLevel.L0),
        };
        var d = Rules().EvaluateLetter(Letter(batch, current: MasteryStatus.Stable, box: 4, contexts: 3, lastProcessed: 1));
        Assert.Equal(MasteryStatus.Mastered, d.Status);
        Assert.Equal(StatusReason.DemotedStopErrorOnL0, d.Reason);
        Assert.Equal(2, d.HistoryCutoffId);
        Assert.Equal(3, d.LastProcessedAttemptId);

        var again = Rules().EvaluateLetter(Letter(batch, current: d.Status, box: 4, contexts: 3, cutoff: d.HistoryCutoffId, lastProcessed: d.LastProcessedAttemptId));
        Assert.Equal(d.Status, again.Status);
        Assert.Equal(StatusReason.Unchanged, again.Reason);
        Assert.Equal(3, again.LastProcessedAttemptId);
    }

    [Fact]
    public void Batch_ProcessedAttempts_AreNotReplayed()
    {
        // стоп-ошибка на L0 уже обработана (id 2): повторная передача того же пакета её не наказывает второй раз
        var batch = new List<StatusAttempt> { At(1, 0), At(2, 30, SupportLevel.L0, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other) };
        var d = Rules().EvaluateLetter(Letter(batch, current: MasteryStatus.Stable, lastProcessed: 2));
        Assert.Equal(MasteryStatus.Stable, d.Status);
    }

    [Fact]
    public void Cascade_AfterDemotion_StaysMasteredUntilNCleanAttemptsFollowTheError()
    {
        // R1 п.1: окно «последние N без стоп-ошибок» берёт всю учтённую историю; стоп-ошибка id 4 держит «освоена»,
        // пока после неё не набрано N = 10 чистых попыток; на десятой (при прочих условиях) — «устойчива».
        var attempts = new List<StatusAttempt>
        {
            At(1, 0), At(2, 1, mode: AttemptMode.Dictation), At(3, 2),
            At(4, 40, SupportLevel.L0, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other),
        };
        for (int i = 0; i < 9; i++)
        {
            attempts.Add(At(5 + i, 50 + i, SupportLevel.L0, interval: 10));
            var d = Rules().EvaluateLetter(Letter(attempts, current: MasteryStatus.Mastered, box: 4, contexts: 3, cutoff: 4, lastProcessed: 4));
            Assert.Equal(MasteryStatus.Mastered, d.Status);   // чистых после ошибки: i + 1 < 10
        }

        attempts.Add(At(14, 60, SupportLevel.L0, interval: 10));
        var last = Rules().EvaluateLetter(Letter(attempts, current: MasteryStatus.Mastered, box: 4, contexts: 3, cutoff: 4, lastProcessed: 4));
        Assert.Equal(MasteryStatus.Stable, last.Status);
        Assert.Equal(14, last.StableSinceAttemptId);
    }

    [Fact]
    public void Stable_IncompleteWindow_IsNotMet()
    {
        // R1 п.1: учтённых попыток меньше N — критерий не выполнен, хотя остальные условия есть
        var d = Rules().EvaluateLetter(Letter(StableSet(8).Skip(6).ToList(), box: 4, contexts: 3));
        Assert.Equal(MasteryStatus.Mastered, d.Status);
    }

    [Fact]
    public void Cascade_CorrectAttemptsDroppedFromWindow_DoNotHurt()
    {
        // в переданной истории трёх верных с диктантом нет вовсе — статус «освоена» уже достигнут; окно из 10 попыток заполнено чистыми
        var window = Enumerable.Range(0, 9).Select(i => At(10 + i, 50 + i, SupportLevel.L0, interval: 9)).ToList();
        var d = Rules().EvaluateLetter(Letter([.. window, At(19, 60, SupportLevel.L0, interval: 9)], current: MasteryStatus.Mastered, box: 4, contexts: 3, lastProcessed: 9));
        Assert.Equal(MasteryStatus.Stable, d.Status);
    }

    [Fact]
    public void Dictation_OfIsolatedLetter_IsNotAWordDictation()
    {
        List<StatusAttempt> a = [At(1, 0), At(2, 1, mode: AttemptMode.Dictation, context: LetterContext.Isolated), At(3, 2)];
        Assert.Equal(MasteryStatus.Familiar, Rules().EvaluateLetter(Letter(a)).Status);
        a[1] = At(2, 1, mode: AttemptMode.Dictation, context: LetterContext.WordFirst);
        Assert.Equal(MasteryStatus.Mastered, Rules().EvaluateLetter(Letter(a)).Status);
    }

    // --- даты и занятия ---

    [Fact]
    public void Dates_DescendingWithAscendingIds_AreProcessedByIdOrder()
    {
        List<StatusAttempt> a = [At(1, 5), At(2, 4, mode: AttemptMode.Dictation), At(3, 3)];
        Assert.Equal(MasteryStatus.Mastered, Rules().EvaluateLetter(Letter(a)).Status);
    }

    [Fact]
    public void SessionAcrossMidnight_TwoDatesOneSession_AreTwoDays()
    {
        List<StatusAttempt> a = [At(1, 0, session: 1), At(2, 0, mode: AttemptMode.Dictation, session: 1), At(3, 1, session: 1)];
        Assert.Equal(MasteryStatus.Mastered, Rules().EvaluateLetter(Letter(a)).Status);
    }

    [Fact]
    public void StopErrorsWithoutSession_AreNotInARow()
    {
        List<StatusAttempt> a =
        [
            At(1, 5, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other, noSession: true),
            At(2, 5, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other, noSession: true),
        ];
        Assert.Equal(MasteryStatus.Mastered, Rules().EvaluateLetter(Letter(a, current: MasteryStatus.Mastered)).Status);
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
        Assert.Equal(Rules().EvaluateLetter(input), Rules().EvaluateDigraph(input));   // решения сравниваются и по Transitions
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
    [InlineData(1, 1, MasteryStatus.Familiar)]   // две подряд в одной сессии
    [InlineData(1, 2, MasteryStatus.Mastered)]   // в разных сессиях
    public void Demote_MasteredToFamiliar_TwoStopErrorsInRowInOneSession(int s1, int s2, MasteryStatus expected)
    {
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
        Assert.Equal(11, d1.HistoryCutoffId);
        Assert.Equal(11, d1.LastProcessedAttemptId);
        // повтор на тех же данных: границей и обработанной попыткой; три верных до ошибок не воскрешают «освоена»
        var d2 = Rules().EvaluateLetter(Letter(attempts, current: d1.Status, cutoff: d1.HistoryCutoffId, lastProcessed: d1.LastProcessedAttemptId));
        Assert.Equal(MasteryStatus.Familiar, d2.Status);
        Assert.Equal(StatusReason.Unchanged, d2.Reason);
        // даже без LastProcessed одна граница истории не даёт повысить по старым попыткам
        Assert.Equal(MasteryStatus.Familiar, Rules().EvaluateLetter(Letter(attempts, current: d1.Status, cutoff: d1.HistoryCutoffId)).Status);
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
    public void UnorderedAttempts_AreRejected()
    {
        List<StatusAttempt> bad = [At(2, 0), At(1, 1)];
        Assert.Throws<ArgumentException>(() => Rules().EvaluateLetter(Letter(bad)));
    }

    [Fact]
    public void Letter_StatusAboveKindMax_IsRejected_ForCapitalAndJoin()
    {
        Assert.Throws<ArgumentException>(() => Rules().EvaluateCapital(new CapitalStatusInput(MasteryStatus.Stable, [], true, true, true)));
        Assert.Throws<ArgumentException>(() => Rules().EvaluateJoin(new JoinStatusInput(MasteryStatus.Automated, [], true, true, false, true)));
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
        Assert.Single(ex.Issues);   // одна запись о ключе, без побочных «значение вне диапазона»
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
    public void Config_NegativeLiftsAndAnotherProblem_AreBothReported()
    {
        var bad = With(StatusConfig.Keys.WordExtraLiftsAllowed, "-1").Overlay(new Dictionary<string, string> { [StatusConfig.Keys.MasteredCorrect] = "0" });
        Assert.Equal(2, Assert.Throws<ConfigException>(() => StatusConfig.FromSnapshot(bad)).Issues.Length);
    }

    [Fact]
    public void Config_AllProblemsInOneException()
    {
        var bad = With(StatusConfig.Keys.MasteredCorrect, "0").Overlay(new Dictionary<string, string> { [StatusConfig.Keys.CapitalMinForm] = "9" });
        var ex = Assert.Throws<ConfigException>(() => StatusConfig.FromSnapshot(bad));
        Assert.Equal(2, ex.Issues.Length);
    }

    public static TheoryData<string> AllKeys() => [.. AllKeysList];

    // --- R1: переходы пакета, проверка входа, спринт с исходом wrong ---

    [Fact]
    public void Transitions_StableThenStopErrorAndCorrect_DemotionIsListed()
    {
        // R1 п.2: «устойчива», пакет [стоп-ошибка на L0, верная]: понижение видно в списке, итог — «освоена»
        var batch = new List<StatusAttempt>
        {
            At(11, 30, SupportLevel.L0, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other),
            At(12, 31, SupportLevel.L0, interval: 9),
        };
        var d = Rules().EvaluateLetter(Letter(batch, current: MasteryStatus.Stable, box: 4, contexts: 3, stableSince: 4, lastProcessed: 10));
        Assert.Contains(d.Transitions, t => t.AttemptId == 11 && t.From == MasteryStatus.Stable && t.To == MasteryStatus.Mastered && t.Reason == StatusReason.DemotedStopErrorOnL0);
        Assert.Equal(MasteryStatus.Mastered, d.Status);
        Assert.Equal(StatusReason.DemotedStopErrorOnL0, d.Reason);
    }

    [Fact]
    public void Transitions_DemoteThenReturn_ReasonIsUnchanged_ButBothStepsListed()
    {
        // R1 п.2: «освоена» → «знакома» (две стоп-ошибки в одной сессии), затем три верные по памяти с диктантом после границы возвращают «освоена»:
        // итоговый статус тот же, Reason не «повышена», а оба шага — в Transitions
        var batch = new List<StatusAttempt>
        {
            At(21, 40, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other, session: 9),
            At(22, 40, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other, session: 9),
            At(23, 41), At(24, 42, mode: AttemptMode.Dictation), At(25, 43),
        };
        var d = Rules().EvaluateLetter(Letter(batch, current: MasteryStatus.Mastered, lastProcessed: 20, stableSince: null));
        Assert.Equal(MasteryStatus.Mastered, d.Status);
        Assert.Equal(StatusReason.Unchanged, d.Reason);
        Assert.Equal(
            [(22L, MasteryStatus.Mastered, MasteryStatus.Familiar, StatusReason.DemotedStopErrorsInRow), (25L, MasteryStatus.Familiar, MasteryStatus.Mastered, StatusReason.Promoted)],
            d.Transitions.Select(t => (t.AttemptId!.Value, t.From, t.To, t.Reason)));
    }

    [Fact]
    public void Transitions_Empty_WhenNothingChanged() =>
        Assert.Empty(Rules().EvaluateLetter(Letter([At(1, 0, outcome: AttemptOutcome.Wrong)], current: MasteryStatus.Learning)).Transitions);

    [Fact]
    public void Transitions_LockedToLearning_HasNoAttempt()
    {
        var d = Rules().EvaluateLetter(Letter([]));
        var t = Assert.Single(d.Transitions);
        Assert.Null(t.AttemptId);
        Assert.Equal((MasteryStatus.Locked, MasteryStatus.Learning), (t.From, t.To));
    }

    [Theory]
    [InlineData(MasteryStatus.Familiar)]
    [InlineData(MasteryStatus.Mastered)]
    [InlineData(MasteryStatus.Stable)]
    [InlineData(MasteryStatus.Automated)]
    public void LastProcessedNull_AboveLearning_Throws(MasteryStatus current)
    {
        var input = new LetterStatusInput(current, [At(1, 0)], true, true, 4, 3, true, null, null, 1);
        Assert.Throws<ArgumentException>(() => Rules().EvaluateLetter(input));
    }

    [Theory]
    [InlineData(MasteryStatus.Locked)]
    [InlineData(MasteryStatus.Learning)]
    public void LastProcessedNull_ForNewElement_IsAllowed(MasteryStatus current) =>
        Rules().EvaluateLetter(new LetterStatusInput(current, [At(1, 0)], true, true, 1, 0, true));

    [Theory]
    [InlineData(MasteryStatus.Stable)]
    [InlineData(MasteryStatus.Automated)]
    public void StableSinceNull_AtStableOrAbove_Throws(MasteryStatus current)
    {
        var input = new LetterStatusInput(current, [At(11, 0)], true, true, 4, 3, true, null, 10, null);
        Assert.Throws<ArgumentException>(() => Rules().EvaluateLetter(input));
    }

    [Fact]
    public void StableSinceNull_BelowStable_IsAllowed() =>
        Rules().EvaluateLetter(new LetterStatusInput(MasteryStatus.Mastered, [At(11, 0)], true, true, 4, 3, true, null, 10, null));

    [Fact]
    public void LastProcessedNull_ForCapitalAndJoin_AboveLearning_Throws()
    {
        Assert.Throws<ArgumentException>(() => Rules().EvaluateCapital(new CapitalStatusInput(MasteryStatus.Mastered, [At(1, 0)], true, true, true)));
        Assert.Throws<ArgumentException>(() => Rules().EvaluateJoin(new JoinStatusInput(MasteryStatus.Familiar, [At(1, 0)], true, true, false, true)));
    }

    [Fact]
    public void HistoryGap_WithIncompleteHistory_Throws_ButCompleteOrContiguousIsFine()
    {
        // последняя обработанная — 10, самая ранняя переданная — 15: попытки 11–14 неизвестны
        var gap = new List<StatusAttempt> { At(15, 30), At(16, 31) };
        Assert.Throws<ArgumentException>(() => Rules().EvaluateLetter(new LetterStatusInput(MasteryStatus.Familiar, gap, true, true, 1, 0, false, null, 10)));
        Rules().EvaluateLetter(new LetterStatusInput(MasteryStatus.Familiar, gap, true, true, 1, 0, true, null, 10));
        var contiguous = new List<StatusAttempt> { At(11, 30) };
        Rules().EvaluateLetter(new LetterStatusInput(MasteryStatus.Familiar, contiguous, true, true, 1, 0, false, null, 10));
        var overlapping = new List<StatusAttempt> { At(8, 30), At(9, 31), At(11, 32) };
        Rules().EvaluateLetter(new LetterStatusInput(MasteryStatus.Familiar, overlapping, true, true, 1, 0, false, null, 10));
        Assert.Throws<ArgumentException>(() => Rules().EvaluateCapital(new CapitalStatusInput(MasteryStatus.Familiar, gap, true, true, false, null, 10)));
        Assert.Throws<ArgumentException>(() => Rules().EvaluateJoin(new JoinStatusInput(MasteryStatus.Familiar, gap, true, true, false, false, null, 10)));
    }

    [Fact]
    public void Automated_WrongSprint_IsNotCounted()
    {
        // R1 п.5: спринт с исходом wrong (процесс верен, стоп-ошибки нет, форма в норме) в «автоматизирована» не засчитывается
        var set = AutomatedSet(2, 0.9, true);
        set[^1] = set[^1] with { Outcome = AttemptOutcome.Wrong };
        Assert.Equal(MasteryStatus.Stable, Rules().EvaluateLetter(Letter(set, box: 4, contexts: 3)).Status);
        set[^1] = set[^1] with { Outcome = AttemptOutcome.Correct };
        Assert.Equal(MasteryStatus.Automated, Rules().EvaluateLetter(Letter(set, box: 4, contexts: 3)).Status);
    }
}
