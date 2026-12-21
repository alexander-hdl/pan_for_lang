using PenForLang.Core;
using PenForLang.Core.Config;
using static PenForLang.Learner.Tests.LeitnerTestSupport;

namespace PenForLang.Learner.Tests;

/// <summary>Переходы модифицированного Leitner (М §8.3). Ожидаемые числа выписаны из таблицы методики, не из кода.</summary>
public class LeitnerTests
{
    private static readonly Leitner Engine = Create();

    // Успех: коробка → (новая коробка, дней до показа). Коробка 1 — «следующая сессия» (= завтра), 6 — «30 дней и более» и потолок.
    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(1, 2, 2)]
    [InlineData(2, 3, 4)]
    [InlineData(3, 4, 8)]
    [InlineData(4, 5, 16)]
    [InlineData(5, 6, 30)]
    [InlineData(6, 6, 30)]
    public void Correct_Regular_MovesUpOneBox_AndSchedulesByInterval(int box, int expectedBox, int expectedDays)
    {
        var t = Engine.Apply(Card(box), Facts());
        Assert.Equal(expectedBox, t.State.Box);
        Assert.Equal(Today.AddDays(expectedDays), t.State.DueOn);
        Assert.Equal(expectedBox > box ? Today : null, t.State.LastAdvancedOn);   // на потолке коробка не выросла — продвижения нет
        Assert.Equal(AttemptOutcome.Correct, t.State.LastOutcome);
    }

    // Карточка значения слова: коробки 7 (60 дней) и 8 (120 дней), потолок 8.
    [Theory]
    [InlineData(5, 6, 30)]
    [InlineData(6, 7, 60)]
    [InlineData(7, 8, 120)]
    [InlineData(8, 8, 120)]
    public void Correct_Meaning_ReachesBoxes7And8(int box, int expectedBox, int expectedDays)
    {
        var t = Engine.Apply(Card(box, CardKind.RecallMeaningWord), Facts(kind: CardKind.RecallMeaningWord));
        Assert.Equal(expectedBox, t.State.Box);
        Assert.Equal(Today.AddDays(expectedDays), t.State.DueOn);
    }

    [Theory]
    [InlineData(CardKind.WriteSoundCursive)]
    [InlineData(CardKind.WriteCapital)]
    [InlineData(CardKind.WriteJoin)]
    [InlineData(CardKind.WriteSoundDigraph)]
    [InlineData(CardKind.WriteWord)]
    public void Correct_OtherHeadCards_NeverLeaveBox6(CardKind kind)
    {
        var t = Engine.Apply(Card(6, kind), Facts(kind: kind));
        Assert.Equal(6, t.State.Box);
    }

    // Ошибка: коробка → коробка возврата. 0–3 → 1, 4–6 → 2 (М §8.3); у значения «из коробок 4–8» → 2 (М §14.4).
    [Theory]
    [InlineData(0, 0)]   // ошибка коробку не повышает
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(3, 1)]
    [InlineData(4, 2)]
    [InlineData(5, 2)]
    [InlineData(6, 2)]
    public void Wrong_Regular_ReturnsByLapseRule(int box, int expectedBox)
    {
        var t = Engine.Apply(Card(box), Facts(AttemptOutcome.Wrong));
        Assert.Equal(expectedBox, t.State.Box);
        Assert.Equal(AttemptOutcome.Wrong, t.State.LastOutcome);
        Assert.Null(t.State.LastAdvancedOn);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 1)]
    [InlineData(4, 2)]
    [InlineData(6, 2)]
    [InlineData(7, 2)]
    [InlineData(8, 2)]
    public void Wrong_Meaning_ReturnsByMeaningLapseRule(int box, int expectedBox)
    {
        var t = Engine.Apply(Card(box, CardKind.RecallMeaningWord), Facts(AttemptOutcome.Wrong, kind: CardKind.RecallMeaningWord));
        Assert.Equal(expectedBox, t.State.Box);
    }

    [Fact]
    public void Wrong_SchedulesFromReturnBox_AndCountsLapse_AndRequeuesInSession()
    {
        var toBox1 = Engine.Apply(Card(3), Facts(AttemptOutcome.Wrong));
        Assert.Equal(Today.AddDays(1), toBox1.State.DueOn);
        Assert.Equal(1, toBox1.State.Lapses);
        Assert.Equal(new RequeueWindow(2, 4), toBox1.Requeue);

        var toBox2 = Engine.Apply(Card(5), Facts(AttemptOutcome.Wrong));
        Assert.Equal(Today.AddDays(2), toBox2.State.DueOn);
    }

    [Fact]
    public void Wrong_FromBox0_IsNotCountedAsLapse()
    {
        var t = Engine.Apply(Card(0), Facts(AttemptOutcome.Wrong));
        Assert.Equal(0, t.State.Lapses);
        Assert.Equal(0, t.State.Box);
        Assert.Equal(Today, t.State.DueOn);
        Assert.Equal(new RequeueWindow(2, 4), t.Requeue);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(6)]
    public void Slow_KeepsBox(int box)
    {
        var t = Engine.Apply(Card(box), Facts(AttemptOutcome.Slow));
        Assert.Equal(box, t.State.Box);
        Assert.Equal(CardDecision.Keep, t.Verdict.Decision);
        Assert.Null(t.State.LastAdvancedOn);
    }

    [Fact]
    public void Slow_ReschedulesDueCard_IncludingDueExactlyToday()
    {
        Assert.Equal(Today.AddDays(4), Engine.Apply(Card(3, due: Today.AddDays(-1)), Facts(AttemptOutcome.Slow)).State.DueOn);
        Assert.Equal(Today.AddDays(4), Engine.Apply(Card(3, due: Today), Facts(AttemptOutcome.Slow)).State.DueOn);
    }

    [Fact]
    public void Box0_StaysInSession_AndIsRequeued()
    {
        var t = Engine.Apply(Card(0), Facts(AttemptOutcome.Slow));
        Assert.Equal(Today, t.State.DueOn);
        Assert.Equal(new RequeueWindow(2, 4), t.Requeue);
        Assert.True(Engine.Config.Box0AlsoAtSessionEnd);
    }

    [Fact]
    public void Correct_DoesNotRequeue_ButWrongAndNewCardDo()
    {
        Assert.Null(Engine.Apply(Card(2), Facts()).Requeue);
        Assert.NotNull(Engine.Apply(Card(2), Facts(AttemptOutcome.Wrong)).Requeue);
        Assert.Equal(new RequeueWindow(2, 4), Engine.Apply(Card(0), Facts()).Requeue);   // новая карточка: окно по коробке до перехода
    }

    // Ловушки: интервалы × 0,5 до первого достижения коробки 4.
    [Theory]
    [InlineData(1, 2, 1, true)]   // 2 дня → 1
    [InlineData(2, 3, 2, true)]   // 4 дня → 2
    [InlineData(3, 4, 8, false)]  // коробка 4 достигнута: множитель выключается, интервал полный
    public void Trap_HalvesIntervals_UntilBox4(int box, int expectedBox, int expectedDays, bool stillBoosted)
    {
        var t = Engine.Apply(Card(box, trap: true), Facts());
        Assert.Equal(expectedBox, t.State.Box);
        Assert.Equal(Today.AddDays(expectedDays), t.State.DueOn);
        Assert.Equal(stillBoosted, t.State.TrapBoostActive);
    }

    [Fact]
    public void Trap_DoesNotHalveIntervals_ForOrdinaryCard()
    {
        Assert.Equal(Today.AddDays(2), Engine.Apply(Card(1), Facts()).State.DueOn);
    }

    [Fact]
    public void Trap_StaysOff_AfterBox4_EvenIfCardFallsBack()
    {
        var reached = Engine.Apply(Card(3, trap: true), Facts()).State;
        Assert.False(reached.TrapBoostActive);
        var fell = Engine.Apply(reached with { DueOn = Today }, Facts(AttemptOutcome.Wrong)).State;
        Assert.Equal(2, fell.Box);
        var again = Engine.Apply(fell with { DueOn = Today, LastAdvancedOn = null }, Facts()).State;
        Assert.False(again.TrapBoostActive);
        Assert.Equal(Today.AddDays(4), again.DueOn);   // полный интервал коробки 3
    }

    [Fact]
    public void NoOpAttempts_ReturnSameState()
    {
        CardState card = Card(3);
        Assert.Same(card, Engine.Apply(card, Facts(AttemptOutcome.Wrong, measurementOnly: true)).State);
        Assert.Same(card, Engine.Apply(card, Facts(AttemptOutcome.Wrong, confidence: Confidence.Low)).State);
        Assert.Null(Engine.Apply(card, Facts(measurementOnly: true)).Requeue);
    }

    [Fact]
    public void SoftProcessError_WithCorrectOutcome_BlocksAdvance_ButDoesNotResetBox()
    {
        var t = Engine.Apply(Card(5), Facts(processOk: false));
        Assert.Equal(5, t.State.Box);
        Assert.Equal(DecisionReason.ProcessSoft, t.Verdict.Reason);
    }

    [Fact]
    public void ExecutionFailure_Demotes_EvenWhenProcessIsFlagged_InSoftMode()
    {
        var t = Engine.Apply(Card(5), Facts(AttemptOutcome.Wrong, AxisOutcome.NotCredited, AxisOutcome.Failed, processOk: false));
        Assert.Equal(2, t.State.Box);
    }

    [Fact]
    public void Apply_RejectsForeignOrPassiveCard()
    {
        Assert.Throws<ArgumentException>(() => Engine.Apply(Card(1), Facts(kind: CardKind.WriteWord)));
        Assert.Throws<ArgumentException>(() => Engine.Apply(Card(1, CardKind.ReadWord), Facts(kind: CardKind.ReadWord)));
        Assert.Throws<ArgumentException>(() => Engine.Apply(Card(7), Facts()));
        Assert.Throws<ArgumentException>(() => CardState.New(Item, CardKind.WritePhrase, Today));
        Assert.Equal(0, CardState.New(Item, CardKind.WriteWord, Today).Box);
    }

    // --- числа берутся из конфигурации, а не из кода ---

    [Fact]
    public void Intervals_ComeFromConfiguration()
    {
        var changed = Create(With("learner.leitner.intervalsDays.3", "5"));
        var t = changed.Apply(Card(2), Facts());
        Assert.Equal(Today.AddDays(5), t.State.DueOn);
        Assert.Equal(Today.AddDays(4), Engine.Apply(Card(2), Facts()).State.DueOn);
    }

    [Fact]
    public void ExtraMeaningIntervals_ComeFromConfiguration()
    {
        var changed = Create(With("learner.leitner.meaningExtraIntervalsDays.7", "70"));
        var t = changed.Apply(Card(6, CardKind.RecallMeaningWord), Facts(kind: CardKind.RecallMeaningWord));
        Assert.Equal(Today.AddDays(70), t.State.DueOn);
    }

    [Fact]
    public void LapseRule_ComesFromConfiguration()
    {
        var changed = Create(With("learner.leitner.lapseBox.toBox", "3"));
        Assert.Equal(3, changed.Apply(Card(5), Facts(AttemptOutcome.Wrong)).State.Box);
        Assert.Equal(2, changed.Apply(Card(5, CardKind.RecallMeaningWord), Facts(AttemptOutcome.Wrong, kind: CardKind.RecallMeaningWord)).State.Box);
    }

    [Fact]
    public void RequeueWindow_AndTrapFactor_ComeFromConfiguration()
    {
        var changed = Create(With("learner.leitner.box0.requeueAfterTasks", "[3,5]")
            .Overlay(new Dictionary<string, string> { ["thresholds.trapIntervalMultiplier.factor"] = "0.25" }));
        Assert.Equal(new RequeueWindow(3, 5), changed.Apply(Card(2), Facts(AttemptOutcome.Wrong)).Requeue);
        Assert.Equal(Today.AddDays(1), changed.Apply(Card(2, trap: true), Facts()).State.DueOn);   // ceil(4 × 0,25) = 1
    }

    [Fact]
    public void RealConfig_MatchesMethodologyTable()
    {
        LeitnerConfig c = Engine.Config;
        Assert.Equal([2, 4, 8, 16, 30, 60, 120], c.IntervalDays.Skip(2));
        Assert.Equal(new LapseRule(1, 4, 2), c.Lapse);
        Assert.Equal(new LapseRule(1, 4, 2), c.MeaningLapse);
    }

    [Fact]
    public void MissingKey_IsReportedWithItsName()
    {
        var partial = ConfigSnapshot.FromRawValues(new Dictionary<string, string> { ["learner.leitner.box1"] = "\"nextSession\"" });
        var ex = Assert.Throws<ConfigException>(() => LeitnerConfig.FromSnapshot(partial));
        Assert.Contains("learner.leitner.intervalsDays.2", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("learner.leitner.intervalsDays.4", "3")]                  // короче предыдущего
    [InlineData("learner.leitner.box1", "\"daily\"")]
    [InlineData("learner.leitner.box0.requeueAfterTasks", "[4,2]")]
    [InlineData("learner.leitner.lapseBox.toBox", "9")]
    [InlineData("learner.leitner.lapseBox.toBox", "0")]                   // toBox < default: ошибка поднимала бы коробку иначе
    [InlineData("learner.leitner.meaningLapseBox.default", "5")]          // default больше порога fromBoxAtLeast
    [InlineData("learner.leitner.lapseBox.default", "-1")]
    [InlineData("thresholds.trapIntervalMultiplier.untilBox", "0")]
    [InlineData("thresholds.trapIntervalMultiplier.untilBox", "9")]
    [InlineData("thresholds.trapIntervalMultiplier.factor", "1.5")]
    public void BrokenConfig_IsRejected_AsConfigException(string key, string value)
    {
        Assert.Throws<ConfigException>(() => LeitnerConfig.FromSnapshot(With(key, value)));
    }

    [Fact]
    public void AllProblems_AreCollectedInOneException()
    {
        ConfigSnapshot bad = With("learner.leitner.box1", "\"daily\"").Overlay(new Dictionary<string, string> { ["thresholds.trapIntervalMultiplier.untilBox"] = "0" });
        var ex = Assert.Throws<ConfigException>(() => LeitnerConfig.FromSnapshot(bad));
        Assert.Equal(2, ex.Issues.Length);
    }

    [Fact]
    public void DueFor_RejectsBoxOutOfRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Engine.DueFor(9, Today, false));
        Assert.Throws<ArgumentOutOfRangeException>(() => Engine.DueFor(-1, Today, false));
        Assert.Equal(Today.AddDays(120), Engine.DueFor(8, Today, false));
    }

    // --- готовность, «раз в день», время назад (М §8.1) ---

    [Fact]
    public void NewCard_CorrectTwiceInSession_AdvancesOnce()
    {
        var first = Engine.Apply(Card(0), Facts());
        Assert.Equal(1, first.State.Box);
        var second = Engine.Apply(first.State, Facts());
        Assert.Equal(1, second.State.Box);
        Assert.Equal(Today.AddDays(1), second.State.DueOn);
        Assert.Equal(DecisionReason.NotDue, second.Verdict.Reason);
    }

    [Fact]
    public void NotDueCard_IsNotChanged_ByCorrectOrWrong()
    {
        CardState card = Card(2, due: Today.AddDays(5));
        var up = Engine.Apply(card, Facts(isImplicit: true));
        var down = Engine.Apply(card with { Box = 3 }, Facts(AttemptOutcome.Wrong, isImplicit: true));
        Assert.Same(card, up.State);
        Assert.Equal(DecisionReason.NotDue, up.Verdict.Reason);
        Assert.Equal(3, down.State.Box);
        Assert.Equal(Today.AddDays(5), down.State.DueOn);
        Assert.Null(down.Requeue);
    }

    [Fact]
    public void DueExactlyToday_IsReady_AndTomorrowIsNot()
    {
        Assert.Equal(3, Engine.Apply(Card(2, due: Today), Facts()).State.Box);
        Assert.Equal(2, Engine.Apply(Card(2, due: Today.AddDays(1)), Facts()).State.Box);
    }

    [Fact]
    public void AlreadyAdvancedToday_BlocksSecondAdvance_ButNotDemotion()
    {
        CardState card = Card(3) with { LastAdvancedOn = Today };
        var up = Engine.Apply(card, Facts());
        Assert.Same(card, up.State);
        Assert.Equal(DecisionReason.AlreadyAdvancedToday, up.Verdict.Reason);
        Assert.Equal(1, Engine.Apply(card, Facts(AttemptOutcome.Wrong)).State.Box);
    }

    [Fact]
    public void ClockWentBack_LeavesCardUnchanged_WithoutException()
    {
        CardState card = Card(3, due: Today.AddDays(-9)) with { LastAdvancedOn = Today.AddDays(2) };
        var t = Engine.Apply(card, Facts(AttemptOutcome.Wrong));
        Assert.Same(card, t.State);
        Assert.Equal(DecisionReason.ClockWentBack, t.Verdict.Reason);
    }

    [Fact]
    public void MonthAndYearBoundaries_AreCalendarArithmetic()
    {
        var endOfYear = new DateOnly(2026, 12, 20);
        var facts = Facts() with { LocalDate = endOfYear };
        Assert.Equal(new DateOnly(2027, 1, 19), Engine.Apply(Card(5, due: endOfYear), facts).State.DueOn);   // +30
        var leap = Facts() with { LocalDate = new DateOnly(2028, 2, 20) };
        Assert.Equal(new DateOnly(2028, 3, 7), Engine.Apply(Card(4, due: new DateOnly(2028, 2, 20)), leap).State.DueOn);   // +16, в феврале 29 дней
    }

    // --- записываемый исход: итог решения, а не сырой исход ---

    [Fact]
    public void LastOutcome_FollowsDecision_NotRawOutcome()
    {
        var gaveUp = Engine.Apply(Card(3, CardKind.RecallMeaningWord), Facts(kind: CardKind.RecallMeaningWord, gaveUp: true));
        Assert.Equal(AttemptOutcome.Wrong, gaveUp.State.LastOutcome);
        var selection = Engine.Apply(Card(3), Facts(selection: AxisOutcome.Failed));
        Assert.Equal(AttemptOutcome.Wrong, selection.State.LastOutcome);
        var softened = Engine.Apply(Card(3), Facts(processOk: false));   // сырое «верно», решение «оставить»
        Assert.Equal(AttemptOutcome.Slow, softened.State.LastOutcome);
    }

    // --- Lapse и MeaningLapse различимы ---

    [Fact]
    public void MeaningLapse_AndLapse_AreDistinguished()
    {
        ConfigSnapshot s = With("learner.leitner.meaningLapseBox.toBox", "3")
            .Overlay(new Dictionary<string, string> { ["learner.leitner.meaningLapseBox.fromBoxAtLeast"] = "5" });
        var engine = Create(s);
        Assert.Equal(3, engine.Apply(Card(6, CardKind.RecallMeaningWord), Facts(AttemptOutcome.Wrong, kind: CardKind.RecallMeaningWord)).State.Box);
        Assert.Equal(2, engine.Apply(Card(6), Facts(AttemptOutcome.Wrong)).State.Box);
        Assert.Equal(1, engine.Apply(Card(4, CardKind.RecallMeaningWord), Facts(AttemptOutcome.Wrong, kind: CardKind.RecallMeaningWord)).State.Box);   // ниже порога 5
    }
}
