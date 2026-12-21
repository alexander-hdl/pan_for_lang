using System.Collections.Immutable;
using PenForLang.Core.Config;
using static PenForLang.Learner.Tests.LeitnerTestSupport;

namespace PenForLang.Learner.Tests;

/// <summary>Цикл исправления (М §4.5; ARCHITECTURE.md §4.7). Ожидания выписаны из диаграммы §4.7, не из кода.</summary>
public class RepairCycleMachineTests
{
    private static readonly RepairCycleMachine Machine = RepairCycleMachine.FromSnapshot(RealSnapshot());
    private static readonly DateOnly D0 = new(2026, 3, 10);

    // --- помощники: ведут автомат по шагам, каждый шаг обязан быть принят ---

    private static RepairStep Do(RepairState s, RepairEvent e)
    {
        RepairStep step = Machine.Apply(s, e);
        Assert.True(step.Accepted, $"{e.Kind} in {s.Stage} refused: {step.Refusal}");
        return step;
    }

    private static RepairState Triggered(int session = 2)
    {
        RepairState s = Do(RepairState.Initial, RepairEvent.ProcessError(session - 1, D0)).State;
        return Do(s, RepairEvent.ProcessError(session, D0)).State;
    }

    private static RepairState Awareness(int session = 3) => Do(Triggered(session - 1), RepairEvent.RepairSlotOpened(session, D0)).State;

    private static RepairState Slow() => Do(Awareness(), RepairEvent.AwarenessCompleted(3, D0)).State;

    private static RepairState Interleaved()
    {
        RepairState s = Slow();
        for (int i = 0; i < 3; i++)
        {
            s = Do(s, RepairEvent.SlowAttempt(4, D0, true)).State;
        }

        return s;
    }

    private static RepairState Transfer() => Do(Interleaved(), RepairEvent.InterleavedAttempt(5, D0, true)).State;

    private static RepairState SpeedCheckDue(DateOnly? day = null)
    {
        RepairState s = Do(Transfer(), RepairEvent.TransferPairAttempt(6, day ?? D0, true)).State;
        return Do(s, RepairEvent.TransferWordAttempt(6, day ?? D0, true)).State;
    }

    private static DateOnly CheckDay => D0.AddDays(2);

    // --- сценарии §4.7, по одному на стрелку диаграммы ---

    [Fact]
    public void Scenario_Idle_to_Triggered_by_process_error_in_two_sessions()
    {
        RepairStep first = Do(RepairState.Initial, RepairEvent.ProcessError(1, D0));
        Assert.Equal(RepairStage.Idle, first.State.Stage);
        Assert.Empty(first.Actions);

        RepairStep second = Do(first.State, RepairEvent.ProcessError(2, D0));
        Assert.Equal(RepairStage.Triggered, second.State.Stage);
        Assert.Equal(2, second.State.TriggeredInSession);
        Assert.Equal([new RepairAction(RepairActionKind.ScheduleRepairSlot)], second.Actions);
    }

    [Fact]
    public void Scenario_Idle_to_Triggered_by_print_habit_flag()
    {
        RepairStep step = Do(RepairState.Initial, RepairEvent.PrintHabitFlagged(0, D0));
        Assert.Equal(RepairStage.Triggered, step.State.Stage);
        Assert.Equal(0, step.State.Cycles);
        Assert.Equal([new RepairAction(RepairActionKind.ScheduleRepairSlot)], step.Actions);
    }

    [Fact]
    public void Scenario_Triggered_to_Awareness_in_next_session()
    {
        RepairState triggered = Triggered(2);
        Assert.Equal(RepairStage.Awareness, Do(triggered, RepairEvent.RepairSlotOpened(3, D0)).State.Stage);
    }

    [Fact]
    public void Scenario_Awareness_to_SlowControlled_when_E06_done()
    {
        Assert.Equal(RepairStage.SlowControlled, Do(Awareness(), RepairEvent.AwarenessCompleted(3, D0)).State.Stage);
    }

    [Fact]
    public void Scenario_SlowControlled_to_Interleaved_after_three_correct_in_a_row()
    {
        RepairState s = Slow();
        s = Do(s, RepairEvent.SlowAttempt(4, D0, true)).State;
        s = Do(s, RepairEvent.SlowAttempt(4, D0, true)).State;
        Assert.Equal(RepairStage.SlowControlled, s.Stage);
        s = Do(s, RepairEvent.SlowAttempt(4, D0, true)).State;
        Assert.Equal(RepairStage.Interleaved, s.Stage);
    }

    [Fact]
    public void Slow_error_breaks_the_streak()
    {
        RepairState s = Slow();
        s = Do(s, RepairEvent.SlowAttempt(4, D0, true)).State;
        s = Do(s, RepairEvent.SlowAttempt(4, D0, true)).State;
        s = Do(s, RepairEvent.SlowAttempt(4, D0, false)).State;
        Assert.Equal(0, s.StageStreak);
        s = Do(s, RepairEvent.SlowAttempt(4, D0, true)).State;
        s = Do(s, RepairEvent.SlowAttempt(4, D0, true)).State;
        Assert.Equal(RepairStage.SlowControlled, s.Stage);
        Assert.Equal(RepairStage.Interleaved, Do(s, RepairEvent.SlowAttempt(4, D0, true)).State.Stage);
    }

    [Fact]
    public void Scenario_Interleaved_to_Transfer_when_letter_correct_among_others()
    {
        RepairState s = Do(Interleaved(), RepairEvent.InterleavedAttempt(5, D0, false)).State;
        Assert.Equal(RepairStage.Interleaved, s.Stage);
        Assert.Equal(RepairStage.Transfer, Do(s, RepairEvent.InterleavedAttempt(5, D0, true)).State.Stage);
    }

    [Fact]
    public void Scenario_Transfer_to_SpeedCheckDue_needs_both_pair_and_word_in_any_order()
    {
        RepairState s = Do(Transfer(), RepairEvent.TransferWordAttempt(6, D0, true)).State;
        Assert.Equal(RepairStage.Transfer, s.Stage);
        RepairStep done = Do(s, RepairEvent.TransferPairAttempt(6, D0, true));
        Assert.Equal(RepairStage.SpeedCheckDue, done.State.Stage);
        Assert.Equal(CheckDay, done.State.SpeedCheckDueOn);
        Assert.Equal([new RepairAction(RepairActionKind.ScheduleSpeedCheck, CheckDay)], done.Actions);
    }

    [Fact]
    public void Transfer_wrong_attempt_does_not_advance_and_keeps_earned_part()
    {
        RepairState s = Do(Transfer(), RepairEvent.TransferPairAttempt(6, D0, true)).State;
        s = Do(s, RepairEvent.TransferWordAttempt(6, D0, false)).State;
        Assert.Equal(RepairStage.Transfer, s.Stage);
        Assert.True(s.PairDone);
        Assert.Equal(RepairStage.SpeedCheckDue, Do(s, RepairEvent.TransferWordAttempt(6, D0, true)).State.Stage);
    }

    [Fact]
    public void Scenario_SpeedCheckDue_to_Idle_on_success_and_resets_cycles()
    {
        RepairState s = SpeedCheckDue() with { Cycles = 2 };
        RepairStep step = Do(s, RepairEvent.SpeedCheck(8, CheckDay, true));
        Assert.Equal(RepairState.Initial, step.State);
        Assert.Empty(step.Actions);
    }

    [Fact]
    public void Scenario_SpeedCheckDue_to_Triggered_on_failure_with_cycles_plus_one()
    {
        RepairStep step = Do(SpeedCheckDue(), RepairEvent.SpeedCheck(8, CheckDay, false));
        Assert.Equal(RepairStage.Triggered, step.State.Stage);
        Assert.Equal(1, step.State.Cycles);
        Assert.Equal(8, step.State.TriggeredInSession);
        Assert.Equal([new RepairAction(RepairActionKind.ScheduleRepairSlot)], step.Actions);
    }

    [Fact]
    public void Scenario_Triggered_to_Flagged_exactly_on_third_failed_cycle()
    {
        RepairState s = Triggered();
        for (int cycle = 1; cycle <= 3; cycle++)
        {
            s = Do(s, RepairEvent.RepairSlotOpened(10 * cycle, D0)).State;
            s = Do(s, RepairEvent.AwarenessCompleted(10 * cycle, D0)).State;
            for (int i = 0; i < 3; i++)
            {
                s = Do(s, RepairEvent.SlowAttempt(10 * cycle, D0, true)).State;
            }

            s = Do(s, RepairEvent.InterleavedAttempt(10 * cycle, D0, true)).State;
            s = Do(s, RepairEvent.TransferPairAttempt(10 * cycle, D0, true)).State;
            s = Do(s, RepairEvent.TransferWordAttempt(10 * cycle, D0, true)).State;
            RepairStep fail = Do(s, RepairEvent.SpeedCheck(10 * cycle + 1, CheckDay, false));
            s = fail.State;
            Assert.Equal(cycle, s.Cycles);
            if (cycle < 3)
            {
                Assert.Equal(RepairStage.Triggered, s.Stage);
                Assert.DoesNotContain(fail.Actions, a => a.Kind == RepairActionKind.RaiseParentFlag);
            }
            else
            {
                Assert.Equal(RepairStage.Flagged, s.Stage);
                Assert.Equal([new RepairAction(RepairActionKind.RaiseParentFlag, Cycles: 3)], fail.Actions);
            }
        }
    }

    [Fact]
    public void Flag_is_not_raised_again_while_flagged()
    {
        RepairState flagged = RepairState.Initial with { Stage = RepairStage.Flagged, Cycles = 3 };
        foreach (RepairEventKind kind in Enum.GetValues<RepairEventKind>().Where(k => k != RepairEventKind.FlagCleared))
        {
            RepairStep step = Machine.Apply(flagged, AnyEvent(kind));
            Assert.False(step.Accepted);
            Assert.Equal(flagged, step.State);
            Assert.Empty(step.Actions);
        }
    }

    [Fact]
    public void FlagCleared_returns_to_Idle_with_zero_cycles_and_clears_the_flag()
    {
        RepairState flagged = RepairState.Initial with { Stage = RepairStage.Flagged, Cycles = 3 };
        RepairStep step = Do(flagged, RepairEvent.FlagCleared(20, D0));
        Assert.Equal(RepairState.Initial, step.State);
        Assert.Equal([new RepairAction(RepairActionKind.ClearParentFlag)], step.Actions);
    }

    [Fact]
    public void After_flag_cleared_the_next_failure_does_not_flag_immediately()
    {
        RepairState s = Do(RepairState.Initial with { Stage = RepairStage.Flagged, Cycles = 3 }, RepairEvent.FlagCleared(20, D0)).State;
        s = Do(s, RepairEvent.PrintHabitFlagged(21, D0)).State;
        Assert.Equal(RepairStage.Triggered, s.Stage);
        Assert.Equal(0, s.Cycles);
    }

    // --- Idle: подсчёт сессий ---

    [Fact]
    public void Two_errors_in_the_same_session_count_once()
    {
        RepairState s = Do(RepairState.Initial, RepairEvent.ProcessError(1, D0)).State;
        RepairStep dup = Machine.Apply(s, RepairEvent.ProcessError(1, D0));
        Assert.Equal(RepairRefusal.DuplicateEvent, dup.Refusal);
        Assert.Equal(s, dup.State);
    }

    [Fact]
    public void Correct_process_session_resets_pending_errors()
    {
        RepairState s = Do(RepairState.Initial, RepairEvent.ProcessError(1, D0)).State;
        s = Do(s, RepairEvent.ProcessCorrect(2, D0)).State;
        s = Do(s, RepairEvent.ProcessError(3, D0)).State;
        Assert.Equal(RepairStage.Idle, s.Stage);
    }

    [Fact]
    public void Slot_in_the_same_session_as_trigger_is_too_early()
    {
        RepairState t = Triggered(2);
        RepairStep step = Machine.Apply(t, RepairEvent.RepairSlotOpened(2, D0));
        Assert.Equal(RepairRefusal.TooEarly, step.Refusal);
        Assert.Equal(t, step.State);
    }

    [Fact]
    public void Speed_check_before_due_date_is_too_early()
    {
        RepairState s = SpeedCheckDue();
        RepairStep step = Machine.Apply(s, RepairEvent.SpeedCheck(7, CheckDay.AddDays(-1), true));
        Assert.Equal(RepairRefusal.TooEarly, step.Refusal);
        Assert.Equal(s, step.State);
        Assert.True(Machine.Apply(s, RepairEvent.SpeedCheck(8, CheckDay, true)).Accepted);
    }

    [Fact]
    public void Repeated_event_is_refused_without_changing_state()
    {
        RepairState s = Slow();
        RepairStep again = Machine.Apply(s, RepairEvent.AwarenessCompleted(3, D0));
        Assert.Equal(RepairRefusal.NotExpectedInState, again.Refusal);
        Assert.Equal(s, again.State);
        RepairStep slot = Machine.Apply(s, RepairEvent.RepairSlotOpened(4, D0));
        Assert.Equal(RepairRefusal.NotExpectedInState, slot.Refusal);
    }

    [Fact]
    public void Out_of_order_event_is_refused()
    {
        RepairStep step = Machine.Apply(Triggered(), RepairEvent.SpeedCheck(5, CheckDay, true));
        Assert.Equal(RepairRefusal.NotExpectedInState, step.Refusal);
        Assert.Equal(RepairRefusal.NotFlagged, Machine.Apply(Slow(), RepairEvent.FlagCleared(5, D0)).Refusal);
        Assert.Equal(RepairRefusal.AlreadyInCycle, Machine.Apply(Slow(), RepairEvent.ProcessError(5, D0)).Refusal);
    }

    // --- таблица переходов ---

    private static RepairEvent AnyEvent(RepairEventKind kind) => new(kind, 100, D0.AddDays(30), true);

    public static TheoryData<RepairStage, RepairEventKind> AllPairs()
    {
        var data = new TheoryData<RepairStage, RepairEventKind>();
        foreach (RepairStage stage in Enum.GetValues<RepairStage>())
        {
            foreach (RepairEventKind kind in Enum.GetValues<RepairEventKind>())
            {
                data.Add(stage, kind);
            }
        }

        return data;
    }

    private static RepairState StateAt(RepairStage stage) => stage switch
    {
        RepairStage.Idle => RepairState.Initial,
        RepairStage.Triggered => Triggered(),
        RepairStage.Awareness => Awareness(),
        RepairStage.SlowControlled => Slow(),
        RepairStage.Interleaved => Interleaved(),
        RepairStage.Transfer => Transfer(),
        RepairStage.SpeedCheckDue => SpeedCheckDue(),
        RepairStage.Flagged => RepairState.Initial with { Stage = RepairStage.Flagged, Cycles = 3 },
        _ => throw new ArgumentOutOfRangeException(nameof(stage)),
    };

    [Theory]
    [MemberData(nameof(AllPairs))]
    public void Every_state_event_pair_is_a_transition_or_an_explicit_refusal(RepairStage stage, RepairEventKind kind)
    {
        RepairRule rule = RepairTransitionTable.Get(stage, kind); // не бросает: пара определена
        Assert.True(rule.IsRefusal ? rule.Targets.IsEmpty : !rule.Targets.IsEmpty, "a rule is either a refusal or has targets");

        RepairState state = StateAt(stage);
        RepairStep step = Machine.Apply(state, AnyEvent(kind));
        if (rule.IsRefusal)
        {
            Assert.Equal(rule.Refusal, step.Refusal);
            Assert.Equal(state, step.State);
            Assert.Empty(step.Actions);
        }
        else if (step.Accepted)
        {
            Assert.Contains(step.State.Stage, rule.Targets);
        }
        else
        {
            Assert.Contains(step.Refusal!.Value, rule.ConditionalRefusals);
            Assert.Equal(state, step.State);
        }
    }

    [Fact]
    public void Table_has_exactly_the_transitions_of_the_diagram()
    {
        var accepted = new HashSet<(RepairStage, RepairEventKind, RepairStage)>();
        foreach (RepairStage stage in Enum.GetValues<RepairStage>())
        {
            foreach (RepairEventKind kind in Enum.GetValues<RepairEventKind>())
            {
                foreach (RepairStage target in RepairTransitionTable.Get(stage, kind).Targets.Where(t => t != stage))
                {
                    accepted.Add((stage, kind, target));
                }
            }
        }

        var expected = new HashSet<(RepairStage, RepairEventKind, RepairStage)>
        {
            (RepairStage.Idle, RepairEventKind.ProcessError, RepairStage.Triggered),
            (RepairStage.Idle, RepairEventKind.PrintHabitFlagged, RepairStage.Triggered),
            (RepairStage.Triggered, RepairEventKind.RepairSlotOpened, RepairStage.Awareness),
            (RepairStage.Awareness, RepairEventKind.AwarenessCompleted, RepairStage.SlowControlled),
            (RepairStage.SlowControlled, RepairEventKind.SlowAttempt, RepairStage.Interleaved),
            (RepairStage.Interleaved, RepairEventKind.InterleavedAttempt, RepairStage.Transfer),
            (RepairStage.Transfer, RepairEventKind.TransferPairAttempt, RepairStage.SpeedCheckDue),
            (RepairStage.Transfer, RepairEventKind.TransferWordAttempt, RepairStage.SpeedCheckDue),
            (RepairStage.SpeedCheckDue, RepairEventKind.SpeedCheck, RepairStage.Idle),
            (RepairStage.SpeedCheckDue, RepairEventKind.SpeedCheck, RepairStage.Triggered),
            (RepairStage.SpeedCheckDue, RepairEventKind.SpeedCheck, RepairStage.Flagged),
            (RepairStage.Flagged, RepairEventKind.FlagCleared, RepairStage.Idle),
        };
        Assert.Equal(expected.OrderBy(x => x.ToString()), accepted.OrderBy(x => x.ToString()));
    }

    // --- конфигурация ---

    private static ConfigSnapshot Raw(Func<Dictionary<string, string>, Dictionary<string, string>> edit)
    {
        var values = RealSnapshot().Values.ToDictionary(p => p.Key, p => p.Value);
        return ConfigSnapshot.FromRawValues(edit(values));
    }

    [Fact]
    public void Real_config_has_the_documented_numbers()
    {
        RepairCycleConfig c = RepairCycleConfig.FromSnapshot(RealSnapshot());
        Assert.Equal((2, 2, 3, 3), (c.TriggerSessions, c.SpeedCheckAfterDays, c.FlagAfterCycles, c.SlowCorrectInRow));
    }

    [Fact]
    public void Changed_flagAfterCycles_moves_the_flag()
    {
        var machine = RepairCycleMachine.FromSnapshot(With(RepairCycleConfig.FlagAfterCyclesKey, "1"));
        RepairState due = SpeedCheckDue();
        RepairStep step = machine.Apply(due, RepairEvent.SpeedCheck(8, CheckDay, false));
        Assert.Equal(RepairStage.Flagged, step.State.Stage);
    }

    [Fact]
    public void Changed_trigger_sessions_and_speed_check_days_take_effect()
    {
        var machine = RepairCycleMachine.FromSnapshot(
            With(RepairCycleConfig.TriggerSessionsKey, "3").Overlay(new Dictionary<string, string> { [RepairCycleConfig.SpeedCheckDaysKey] = "5" }));
        RepairState s = machine.Apply(RepairState.Initial, RepairEvent.ProcessError(1, D0)).State;
        s = machine.Apply(s, RepairEvent.ProcessError(2, D0)).State;
        Assert.Equal(RepairStage.Idle, s.Stage);
        Assert.Equal(RepairStage.Triggered, machine.Apply(s, RepairEvent.ProcessError(3, D0)).State.Stage);

        var transfer = RepairState.Initial with { Stage = RepairStage.Transfer, PairDone = true };
        Assert.Equal(D0.AddDays(5), machine.Apply(transfer, RepairEvent.TransferWordAttempt(6, D0, true)).State.SpeedCheckDueOn);
    }

    [Fact]
    public void Optional_slowCorrectInRow_key_overrides_the_default()
    {
        ConfigSnapshot snapshot = Raw(v => { v[RepairCycleConfig.SlowCorrectInRowKey] = "1"; return v; });
        var machine = RepairCycleMachine.FromSnapshot(snapshot);
        var slow = RepairState.Initial with { Stage = RepairStage.SlowControlled };
        Assert.Equal(RepairStage.Interleaved, machine.Apply(slow, RepairEvent.SlowAttempt(4, D0, true)).State.Stage);
    }

    [Theory]
    [InlineData(RepairCycleConfig.TriggerSessionsKey)]
    [InlineData(RepairCycleConfig.SpeedCheckDaysKey)]
    [InlineData(RepairCycleConfig.FlagAfterCyclesKey)]
    public void Missing_key_is_a_ConfigException_naming_the_key(string key)
    {
        ConfigSnapshot snapshot = Raw(v => { v.Remove(key); return v; });
        var ex = Assert.Throws<ConfigException>(() => RepairCycleMachine.FromSnapshot(snapshot));
        Assert.Contains(ex.Issues, i => i.StartsWith(key, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(RepairCycleConfig.TriggerSessionsKey, "\"two\"")]
    [InlineData(RepairCycleConfig.SpeedCheckDaysKey, "true")]
    [InlineData(RepairCycleConfig.FlagAfterCyclesKey, "2.5")]
    [InlineData(RepairCycleConfig.FlagAfterCyclesKey, "0")]
    [InlineData(RepairCycleConfig.SlowCorrectInRowKey, "\"x\"")]
    public void Wrong_type_or_value_is_a_ConfigException(string key, string raw)
    {
        ConfigSnapshot snapshot = Raw(v => { v[key] = raw; return v; });
        var ex = Assert.Throws<ConfigException>(() => RepairCycleMachine.FromSnapshot(snapshot));
        Assert.Contains(ex.Issues, i => i.StartsWith(key, StringComparison.Ordinal));
    }

    [Fact]
    public void All_problems_are_reported_together()
    {
        ConfigSnapshot snapshot = Raw(v =>
        {
            v.Remove(RepairCycleConfig.TriggerSessionsKey);
            v[RepairCycleConfig.FlagAfterCyclesKey] = "\"x\"";
            return v;
        });
        var ex = Assert.Throws<ConfigException>(() => RepairCycleConfig.FromSnapshot(snapshot));
        Assert.Equal(2, ex.Issues.Length);
    }
}
