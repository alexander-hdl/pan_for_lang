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
        Assert.Equal(Today, t.State.LastAdvancedOn);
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
    [InlineData(0, 1)]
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
        Assert.Equal(0, Engine.Apply(Card(0), Facts(AttemptOutcome.Wrong)).State.Lapses);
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
    public void Slow_ReschedulesDueCard_ButNotACardThatIsNotYetDue()
    {
        var due = Engine.Apply(Card(3, due: Today.AddDays(-1)), Facts(AttemptOutcome.Slow));
        Assert.Equal(Today.AddDays(4), due.State.DueOn);

        DateOnly later = Today.AddDays(3);
        var notDue = Engine.Apply(Card(3, due: later), Facts(AttemptOutcome.Slow, isImplicit: true));
        Assert.Equal(later, notDue.State.DueOn);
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
    public void Correct_DoesNotRequeue_ButWrongAndBox0Do()
    {
        Assert.Null(Engine.Apply(Card(2), Facts()).Requeue);
        Assert.NotNull(Engine.Apply(Card(2), Facts(AttemptOutcome.Wrong)).Requeue);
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
        var fell = Engine.Apply(reached, Facts(AttemptOutcome.Wrong)).State;
        var again = Engine.Apply(fell with { Box = 3 }, Facts()).State;
        Assert.False(again.TrapBoostActive);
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
    public void SoftProcessError_DoesNotResetBox()
    {
        var t = Engine.Apply(Card(5), Facts(AttemptOutcome.Wrong, execution: AxisOutcome.Failed, processOk: false));
        Assert.Equal(5, t.State.Box);
        Assert.Equal(0, t.State.Lapses);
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
        var ex = Assert.Throws<KeyNotFoundException>(() => LeitnerConfig.FromSnapshot(partial));
        Assert.Contains("learner.leitner.intervalsDays.2", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BrokenConfig_IsRejected()
    {
        Assert.Throws<InvalidOperationException>(() => LeitnerConfig.FromSnapshot(With("learner.leitner.intervalsDays.4", "3")));   // короче предыдущего
        Assert.Throws<InvalidOperationException>(() => LeitnerConfig.FromSnapshot(With("learner.leitner.box1", "\"daily\"")));
        Assert.Throws<InvalidOperationException>(() => LeitnerConfig.FromSnapshot(With("learner.leitner.box0.requeueAfterTasks", "[4,2]")));
        Assert.Throws<InvalidOperationException>(() => LeitnerConfig.FromSnapshot(With("learner.leitner.lapseBox.toBox", "9")));
    }
}
