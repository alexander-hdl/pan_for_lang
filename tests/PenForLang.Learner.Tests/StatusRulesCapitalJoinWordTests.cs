using PenForLang.Core;
using static PenForLang.Learner.Tests.StatusTestSupport;

namespace PenForLang.Learner.Tests;

/// <summary>Табличные тесты правил статусов по М §8.2 (T1.20): заглавная (сниженный критерий), соединение, слово.</summary>
public sealed class StatusRulesCapitalJoinWordTests
{
    private static CapitalStatusInput Capital(IReadOnlyList<StatusAttempt> a, MasteryStatus current = MasteryStatus.Locked, bool demo = true, bool copy = true, long? cutoff = null) =>
        new(current, a, demo, copy, true, cutoff, NewHistory(current, a));

    // Вся переданная история новая: обработано всё до первой попытки (null допустим только у нового элемента).
    private static long? NewHistory(MasteryStatus current, IReadOnlyList<StatusAttempt> a) =>
        current > MasteryStatus.Learning ? (a.Count > 0 ? a[0].Id : 1) - 1 : null;

    private static StatusAttempt Iso(long id, int day, double? form = 0.9, SupportLevel level = SupportLevel.L1, bool? processOk = true) =>
        At(id, day, level, form: form, processOk: processOk, context: LetterContext.Isolated);

    private static StatusAttempt Phrase(long id, int day, double? form = 0.9, bool? processOk = true, AttemptOutcome outcome = AttemptOutcome.Correct) =>
        At(id, day, SupportLevel.L1, AttemptMode.Dictation, outcome, form, processOk: processOk, context: LetterContext.WordFirst, phraseStart: true);

    /// <summary>Ядро эталона: 2 верных в изоляции в 2 днях + 2 в начале фразы, процесс верен, форма 0,9 (оценённых попыток 4 — окну из 10 мало).</summary>
    private static List<StatusAttempt> CapitalCore() => [Iso(1, 0), Iso(2, 1), Phrase(3, 2), Phrase(4, 3)];

    /// <summary>Дополняет список копиями с верным процессом до окна в 10 оценённых попыток; Id продолжают нумерацию.</summary>
    private static List<StatusAttempt> Pad(IEnumerable<StatusAttempt> core)
    {
        var list = core.ToList();
        long id = list[^1].Id;
        while (list.Count < 10)
        {
            list.Add(At(++id, 20 + (int)id, SupportLevel.L2, AttemptMode.Copy, AttemptOutcome.Slow, 0.9, processOk: true, context: LetterContext.Isolated));
        }

        return list;
    }

    /// <summary>Эталон «освоена»: ядро и копии до полного окна процесса.</summary>
    private static List<StatusAttempt> CapitalMastered() => Pad(CapitalCore());

    [Fact]
    public void Capital_Mastered_Baseline_AndNoStableOrAutomated()
    {
        var d = Rules().EvaluateCapital(Capital(CapitalMastered()));
        Assert.Equal(MasteryStatus.Mastered, d.Status);
        // сколько бы ни было успехов, выше «освоена» заглавная не поднимается
        var many = CapitalMastered();
        for (int i = 0; i < 12; i++)
        {
            many.Add(At(100 + i, 40 + i * 10, SupportLevel.L0, AttemptMode.Sprint, form: 0.95, processOk: true, context: LetterContext.Isolated));
        }

        Assert.Equal(MasteryStatus.Mastered, Rules().EvaluateCapital(Capital(many)).Status);
    }

    [Theory]
    [InlineData(false, false, MasteryStatus.Locked)]
    [InlineData(true, true, MasteryStatus.Learning)]
    public void Capital_LockedAndLearning(bool demo, bool copy, MasteryStatus expected) =>
        Assert.Equal(expected, Rules().EvaluateCapital(Capital([], demo: demo, copy: copy)).Status);

    [Fact]
    public void Capital_Familiar_OnFirstCorrectFromMemory() =>
        Assert.Equal(MasteryStatus.Familiar, Rules().EvaluateCapital(Capital([Iso(1, 0)])).Status);

    [Fact]
    public void Capital_IsolatedCorrect_Boundary()
    {
        var one = Pad(CapitalCore().Where(a => a.Id != 2));   // убрана вторая верная в изоляции
        Assert.Equal(MasteryStatus.Familiar, Rules().EvaluateCapital(Capital(one)).Status);
    }

    [Fact]
    public void Capital_IsolatedMustBeL1OrL0()
    {
        List<StatusAttempt> a = [Iso(1, 0), Iso(2, 1, level: SupportLevel.L2), Phrase(3, 2), Phrase(4, 3)];
        Assert.Equal(MasteryStatus.Familiar, Rules().EvaluateCapital(Capital(a)).Status);
    }

    [Fact]
    public void Capital_IsolatedNeedTwoDays()
    {
        List<StatusAttempt> sameDay = [Iso(1, 0), Iso(2, 0), Phrase(3, 2), Phrase(4, 3)];
        Assert.Equal(MasteryStatus.Familiar, Rules().EvaluateCapital(Capital(sameDay)).Status);
    }

    [Fact]
    public void Capital_PhraseStartUses_Boundary()
    {
        var one = Pad(CapitalCore().Where(a => a.Id != 4));
        Assert.Equal(MasteryStatus.Familiar, Rules().EvaluateCapital(Capital(one)).Status);
        var wrongPhrase = CapitalMastered();
        wrongPhrase[3] = Phrase(4, 3, outcome: AttemptOutcome.Wrong);
        Assert.Equal(MasteryStatus.Familiar, Rules().EvaluateCapital(Capital(wrongPhrase)).Status);
        foreach (var mode in new[] { AttemptMode.Trace, AttemptMode.Diagnostic })
        {
            var excluded = CapitalMastered();
            excluded[3] = excluded[3] with { Mode = mode };
            Assert.Equal(MasteryStatus.Familiar, Rules().EvaluateCapital(Capital(excluded)).Status);
        }
    }

    [Theory]
    [InlineData(0.65, MasteryStatus.Mastered)]
    [InlineData(0.64, MasteryStatus.Familiar)]
    public void Capital_FormBoundary_ReducedCriterion(double form, MasteryStatus expected)
    {
        // порог формы заглавной 0,65 — ниже, чем 0,70 у буквы: сниженный критерий
        var set = CapitalMastered();
        set[1] = Iso(2, 1, form: form);
        set[3] = Phrase(4, 3, form: form);
        var d = Rules().EvaluateCapital(Capital(set));
        // при 0,64 засчитывается лишь половина попыток — изоляции и фразы не хватает
        Assert.Equal(expected, d.Status);
    }

    [Fact]
    public void Capital_FormBetweenLetterAndCapitalThreshold_MasteredForCapitalOnly()
    {
        var set = CapitalMastered().Select(a => a with { Form = 0.67 }).ToList();
        Assert.Equal(MasteryStatus.Mastered, Rules().EvaluateCapital(Capital(set)).Status);
        // та же форма 0,67 не дала бы «освоена» букве (порог 0,70)
        List<StatusAttempt> letter = [At(1, 0, form: 0.67), At(2, 1, mode: AttemptMode.Dictation, form: 0.67), At(3, 2, form: 0.67)];
        Assert.Equal(MasteryStatus.Familiar, Rules().EvaluateLetter(Letter(letter)).Status);
    }

    [Fact]
    public void Capital_NullForm_DoesNotCount()
    {
        var set = CapitalMastered();
        set[0] = Iso(1, 0, form: null);
        Assert.Equal(MasteryStatus.Familiar, Rules().EvaluateCapital(Capital(set)).Status);
    }

    [Fact]
    public void Capital_ProcessWindow_NotFull_CriterionNotMet()
    {
        Assert.Equal(MasteryStatus.Familiar, Rules().EvaluateCapital(Capital(CapitalCore())).Status);   // оценённых 4 < 10
        var unevaluated = CapitalMastered().Select(a => a.Mode == AttemptMode.Copy ? a with { ProcessOk = null } : a).ToList();
        Assert.Equal(MasteryStatus.Familiar, Rules().EvaluateCapital(Capital(unevaluated)).Status);   // неоценённые в окно не входят
    }

    [Theory]
    [InlineData(2, MasteryStatus.Mastered)]   // 8 из 10 = 80% — ровно порог
    [InlineData(3, MasteryStatus.Familiar)]   // 7 из 10 = 70%
    public void Capital_ProcessShare_Boundary_InLast10(int processFailures, MasteryStatus expected)
    {
        var set = CapitalCore();                          // 4 попытки, процесс верен
        for (int i = 0; i < 6; i++)
        {
            bool fail = i < processFailures;
            set.Add(At(10 + i, 5 + i, SupportLevel.L2, AttemptMode.Copy, AttemptOutcome.Slow, 0.9, processOk: !fail, context: LetterContext.Isolated));
        }

        Assert.Equal(10, set.Count);
        Assert.Equal(expected, Rules().EvaluateCapital(Capital(set)).Status);
    }

    [Fact]
    public void Capital_ProcessWindow_OnlyLastTen()
    {
        var set = new List<StatusAttempt>();
        for (int i = 0; i < 5; i++)
        {
            set.Add(At(1 + i, 0, SupportLevel.L2, AttemptMode.Copy, AttemptOutcome.Slow, 0.9, processOk: false, context: LetterContext.Isolated));   // старые провалы вне окна
        }

        for (int i = 0; i < 4; i++)
        {
            set.Add(CapitalCore()[i] with { Id = 10 + i, Date = Date(5 + i), Session = 5 + i });
        }

        for (int i = 0; i < 6; i++)
        {
            set.Add(At(20 + i, 10 + i, SupportLevel.L2, AttemptMode.Copy, AttemptOutcome.Slow, 0.9, processOk: true, context: LetterContext.Isolated));
        }

        Assert.Equal(15, set.Count);   // в окно из 10 попали 4 + 6 — все с верным процессом
        Assert.Equal(MasteryStatus.Mastered, Rules().EvaluateCapital(Capital(set)).Status);
    }

    [Fact]
    public void Capital_Demotion_MasteredToFamiliar_TwoStopsInRow()
    {
        var set = CapitalMastered();
        set.Add(Iso(11, 6, processOk: true) with { Outcome = AttemptOutcome.Wrong, Stop = StopErrorKind.Other, Session = 9 });
        set.Add(Iso(12, 6, processOk: true) with { Outcome = AttemptOutcome.Wrong, Stop = StopErrorKind.Other, Session = 9 });
        var d = Rules().EvaluateCapital(Capital(set, current: MasteryStatus.Mastered));
        Assert.Equal(MasteryStatus.Familiar, d.Status);
        Assert.Equal(StatusReason.DemotedStopErrorsInRow, d.Reason);
        set.RemoveAt(set.Count - 1);
        Assert.Equal(MasteryStatus.Mastered, Rules().EvaluateCapital(Capital(set, current: MasteryStatus.Mastered)).Status);   // одна ошибка — без понижения
    }

    [Fact]
    public void Numbers_ComeFromConfig_Capital()
    {
        Assert.Equal(MasteryStatus.Familiar, Rules(With(StatusConfig.Keys.CapitalIsolatedCorrect, "3")).EvaluateCapital(Capital(CapitalMastered())).Status);
        Assert.Equal(MasteryStatus.Familiar, Rules(With(StatusConfig.Keys.CapitalPhraseStartUses, "3")).EvaluateCapital(Capital(CapitalMastered())).Status);
        Assert.Equal(MasteryStatus.Familiar, Rules(With(StatusConfig.Keys.CapitalMinForm, "0.95")).EvaluateCapital(Capital(CapitalMastered())).Status);
        Assert.Equal(MasteryStatus.Familiar, Rules(With(StatusConfig.Keys.CapitalDistinctDays, "3")).EvaluateCapital(Capital(CapitalMastered())).Status);
        // доля процесса 0,9 при 8/10 — не хватает
        var set = CapitalCore();
        for (int i = 0; i < 6; i++)
        {
            set.Add(At(10 + i, 5 + i, SupportLevel.L2, AttemptMode.Copy, AttemptOutcome.Slow, 0.9, processOk: i >= 2, context: LetterContext.Isolated));
        }

        Assert.Equal(MasteryStatus.Mastered, Rules().EvaluateCapital(Capital(set)).Status);
        Assert.Equal(MasteryStatus.Familiar, Rules(With(StatusConfig.Keys.CapitalProcessShare, "0.9")).EvaluateCapital(Capital(set)).Status);
        // окно 4 — старые провалы не видны
        Assert.Equal(MasteryStatus.Mastered, Rules(With("learner.status.capital.processWindow", "4")).EvaluateCapital(Capital(CapitalCore())).Status);
    }

    // --- соединение ---

    private static List<StatusAttempt> Joins(int instances, int pairs, int days, bool dictation = true)
    {
        var list = new List<StatusAttempt>();
        for (int i = 0; i < instances; i++)
        {
            list.Add(At(i + 1, i % days, SupportLevel.L1, dictation ? AttemptMode.Dictation : AttemptMode.Memory, pair: "p" + (i % pairs)));
        }

        return list;
    }

    private static JoinStatusInput Join(IReadOnlyList<StatusAttempt> a, bool jf9 = false, MasteryStatus current = MasteryStatus.Locked) =>
        new(current, a, true, true, jf9, true, null, NewHistory(current, a));

    [Theory]
    [InlineData(5, 3, 2, MasteryStatus.Mastered)]
    [InlineData(4, 3, 2, MasteryStatus.Familiar)]    // экземпляров 4 < 5
    [InlineData(5, 2, 2, MasteryStatus.Familiar)]    // пар 2 < 3
    [InlineData(5, 3, 1, MasteryStatus.Familiar)]    // дней 1 < 2
    public void Join_Family_Boundaries(int instances, int pairs, int days, MasteryStatus expected)
    {
        Assert.Equal(expected, Rules().EvaluateJoin(Join(Joins(instances, pairs, days))).Status);
    }

    [Theory]
    [InlineData(3, 2, 2, MasteryStatus.Mastered)]
    [InlineData(2, 2, 2, MasteryStatus.Familiar)]
    [InlineData(3, 1, 2, MasteryStatus.Familiar)]
    [InlineData(3, 2, 1, MasteryStatus.Familiar)]
    public void Join_Jf9_ReducedNumbers(int instances, int pairs, int days, MasteryStatus expected)
    {
        Assert.Equal(expected, Rules().EvaluateJoin(Join(Joins(instances, pairs, days), jf9: true)).Status);
        // для обычного семейства те же числа недостаточны
        Assert.NotEqual(MasteryStatus.Mastered, Rules().EvaluateJoin(Join(Joins(instances, pairs, days))).Status);
    }

    [Fact]
    public void Join_OnlyCorrectInstances_AndNoTraceOrDiagnostic()
    {
        var set = Joins(5, 3, 2);
        set[0] = set[0] with { Outcome = AttemptOutcome.Wrong, Stop = StopErrorKind.Other };
        Assert.NotEqual(MasteryStatus.Mastered, Rules().EvaluateJoin(Join(set)).Status);
        var traced = Joins(5, 3, 2).Select(a => a with { Mode = AttemptMode.Trace }).ToList();
        Assert.NotEqual(MasteryStatus.Mastered, Rules().EvaluateJoin(Join(traced)).Status);
    }

    [Fact]
    public void Join_Steps_LockedLearningFamiliar()
    {
        Assert.Equal(MasteryStatus.Locked, Rules().EvaluateJoin(new JoinStatusInput(MasteryStatus.Locked, [], false, false, false, true)).Status);
        Assert.Equal(MasteryStatus.Learning, Rules().EvaluateJoin(Join([])).Status);
        Assert.Equal(MasteryStatus.Familiar, Rules().EvaluateJoin(Join([At(1, 0, pair: "a-b")])).Status);
    }

    [Fact]
    public void Join_Demotion_TwoStopsInRow()
    {
        var set = Joins(5, 3, 2);
        set.Add(At(20, 4, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other, session: 8));
        set.Add(At(21, 4, outcome: AttemptOutcome.Wrong, stop: StopErrorKind.Other, session: 8));
        Assert.Equal(MasteryStatus.Familiar, Rules().EvaluateJoin(Join(set, current: MasteryStatus.Mastered)).Status);
    }

    [Fact]
    public void Numbers_ComeFromConfig_Join()
    {
        Assert.Equal(MasteryStatus.Familiar, Rules(With(StatusConfig.Keys.JoinCorrectInstances, "6")).EvaluateJoin(Join(Joins(5, 3, 2))).Status);
        Assert.Equal(MasteryStatus.Familiar, Rules(With(StatusConfig.Keys.JoinDistinctPairs, "4")).EvaluateJoin(Join(Joins(5, 3, 2))).Status);
        Assert.Equal(MasteryStatus.Familiar, Rules(With(StatusConfig.Keys.JoinDistinctDays, "3")).EvaluateJoin(Join(Joins(5, 3, 2))).Status);
        Assert.Equal(MasteryStatus.Familiar, Rules(With(StatusConfig.Keys.Jf9CorrectInstances, "4")).EvaluateJoin(Join(Joins(3, 2, 2), jf9: true)).Status);
        Assert.Equal(MasteryStatus.Familiar, Rules(With(StatusConfig.Keys.Jf9DistinctPairs, "3")).EvaluateJoin(Join(Joins(3, 2, 2), jf9: true)).Status);
    }

    // --- слово ---

    [Fact]
    public void Join_Familiar_NeedsConfiguredCorrectFromMemory()
    {
        Assert.Equal(MasteryStatus.Learning, Rules(With(StatusConfig.Keys.FamiliarCorrect, "2")).EvaluateJoin(Join([At(1, 0, pair: "a-b")])).Status);
        Assert.Equal(MasteryStatus.Familiar, Rules(With(StatusConfig.Keys.FamiliarCorrect, "2")).EvaluateJoin(Join([At(1, 0, pair: "a-b"), At(2, 0, pair: "a-c")])).Status);
    }

    private static StatusAttempt Dictation(long id, int day, int lifts = 0, bool graphemes = true, StopErrorKind stop = StopErrorKind.None, AttemptMode mode = AttemptMode.Dictation) =>
        At(id, day, mode: mode, allGraphemes: graphemes, stop: stop, extraLifts: lifts, form: null);

    private static WordStatusInput Word(IReadOnlyList<StatusAttempt> a, bool active = true, int? meaning = null, MasteryStatus current = MasteryStatus.Locked) =>
        new(current, a, active, meaning);

    [Fact]
    public void Word_Steps()
    {
        Assert.Equal(MasteryStatus.Locked, Rules().EvaluateWord(Word([], active: false)).Status);
        Assert.Equal(MasteryStatus.Learning, Rules().EvaluateWord(Word([])).Status);
        Assert.Equal(MasteryStatus.Learning, Rules().EvaluateWord(Word([Dictation(1, 0)])).Status);
        var d = Rules().EvaluateWord(Word([Dictation(1, 0), Dictation(2, 1)]));
        Assert.Equal(MasteryStatus.Mastered, d.Status);
        Assert.Equal(StatusReason.Promoted, d.Reason);
    }

    [Fact]
    public void Word_TwoDictations_NeedTwoDays()
    {
        Assert.Equal(MasteryStatus.Learning, Rules().EvaluateWord(Word([Dictation(1, 0), Dictation(2, 0)])).Status);
    }

    [Theory]
    [InlineData(1, true, StopErrorKind.None, AttemptMode.Dictation, MasteryStatus.Mastered)]   // отрывов ожидаемых + 1 — допустимо
    [InlineData(2, true, StopErrorKind.None, AttemptMode.Dictation, MasteryStatus.Learning)]   // ожидаемых + 2 — нет
    [InlineData(0, false, StopErrorKind.None, AttemptMode.Dictation, MasteryStatus.Learning)]  // не все графемы верны
    [InlineData(0, true, StopErrorKind.Other, AttemptMode.Dictation, MasteryStatus.Learning)]  // стоп-ошибка в букве
    [InlineData(0, true, StopErrorKind.Process, AttemptMode.Dictation, MasteryStatus.Learning)]
    [InlineData(0, true, StopErrorKind.None, AttemptMode.Copy, MasteryStatus.Learning)]        // не диктант
    public void Word_CorrectDictation_Definition(int lifts, bool graphemes, StopErrorKind stop, AttemptMode mode, MasteryStatus expected)
    {
        var second = Dictation(2, 1, lifts, graphemes, stop, mode);
        Assert.Equal(expected, Rules().EvaluateWord(Word([Dictation(1, 0), second])).Status);
    }

    [Theory]
    [InlineData(AttemptOutcome.Correct, MasteryStatus.Mastered)]
    [InlineData(AttemptOutcome.Slow, MasteryStatus.Mastered)]     // верно, но медленно — диктант верный (В27)
    [InlineData(AttemptOutcome.Wrong, MasteryStatus.Learning)]
    public void Word_CorrectDictation_OutcomeNotWrong(AttemptOutcome outcome, MasteryStatus expected)
    {
        var second = Dictation(2, 1) with { Outcome = outcome };
        Assert.Equal(expected, Rules().EvaluateWord(Word([Dictation(1, 0), second])).Status);
    }

    [Fact]
    public void Word_NoDemotion_MasteredStays()
    {
        var d = Rules().EvaluateWord(Word([Dictation(1, 0, graphemes: false, stop: StopErrorKind.Other), Dictation(2, 1, graphemes: false, stop: StopErrorKind.Other)], current: MasteryStatus.Mastered, active: false));
        Assert.Equal(MasteryStatus.Mastered, d.Status);
        Assert.Equal(StatusReason.Unchanged, d.Reason);
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(2, false)]
    [InlineData(8, true)]
    [InlineData(null, false)]
    public void Word_Meaning_ByMeaningBox_IndependentOfSpelling(int? box, bool expected)
    {
        var d = Rules().EvaluateWord(Word([], meaning: box));
        Assert.Equal(expected, d.MeaningMastered);
        Assert.Equal(MasteryStatus.Learning, d.Status);   // значение на статус написания не влияет
        var spelled = Rules().EvaluateWord(Word([Dictation(1, 0), Dictation(2, 1)], meaning: box));
        Assert.Equal(MasteryStatus.Mastered, spelled.Status);
        Assert.Equal(expected, spelled.MeaningMastered);
    }

    [Fact]
    public void Word_InvalidStatus_IsRejected() =>
        Assert.Throws<ArgumentException>(() => Rules().EvaluateWord(Word([], current: MasteryStatus.Stable)));

    [Fact]
    public void Numbers_ComeFromConfig_Word()
    {
        List<StatusAttempt> two = [Dictation(1, 0), Dictation(2, 1)];
        Assert.Equal(MasteryStatus.Learning, Rules(With(StatusConfig.Keys.WordCorrectDictations, "3")).EvaluateWord(Word(two)).Status);
        Assert.Equal(MasteryStatus.Learning, Rules(With(StatusConfig.Keys.WordDistinctDays, "3")).EvaluateWord(Word([Dictation(1, 0), Dictation(2, 1), Dictation(3, 1)])).Status);
        Assert.Equal(MasteryStatus.Mastered, Rules(With(StatusConfig.Keys.WordExtraLiftsAllowed, "2")).EvaluateWord(Word([Dictation(1, 0), Dictation(2, 1, lifts: 2)])).Status);
        Assert.True(Rules(With(StatusConfig.Keys.WordMeaningBox, "2")).EvaluateWord(Word([], meaning: 2)).MeaningMastered);
        Assert.False(Rules(With(StatusConfig.Keys.WordMeaningBox, "4")).EvaluateWord(Word([], meaning: 3)).MeaningMastered);
    }

    private static DateOnly Date(int day) => new DateOnly(2026, 3, 1).AddDays(day);
}
