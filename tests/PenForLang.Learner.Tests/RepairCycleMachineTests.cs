using PenForLang.Core.Config;
using static PenForLang.Learner.Tests.LeitnerTestSupport;

namespace PenForLang.Learner.Tests;

/// <summary>Цикл исправления (М §4.5; ARCHITECTURE.md §4.7). Ожидания выписаны из диаграммы §4.7 и решений оркестратора, не из кода.</summary>
public class RepairCycleMachineTests
{
    private const int MaxSlots = 6;
    private static readonly DateOnly D0 = new(2026, 3, 10);

    private static ConfigSnapshot Cfg(Action<Dictionary<string, string>>? edit = null)
    {
        var values = RealSnapshot().Values.ToDictionary(p => p.Key, p => p.Value);
        edit?.Invoke(values);
        return ConfigSnapshot.FromRawValues(values);
    }

    [Fact]
    public void RepairCycleConfig_ReadsRealSnapshot()
    {
        RepairCycleConfig c = RepairCycleConfig.FromSnapshot(RealSnapshot());
        Assert.Equal(3, c.SlowCorrectInRow);
        Assert.Equal(MaxSlots, c.MaxSlotsPerCycle);
    }

    private static readonly RepairCycleMachine Machine = RepairCycleMachine.FromSnapshot(Cfg());

    /// <summary>Ведёт автомат реальными событиями и запоминает, какие (состояние, событие, результат) наблюдались.</summary>
    private sealed class Walker(RepairCycleMachine? machine = null)
    {
        private readonly RepairCycleMachine _machine = machine ?? Machine;
        private long _id;

        public RepairState State { get; private set; } = RepairState.Initial;

        public int Session { get; private set; }

        public DateOnly Date { get; private set; } = D0;

        public HashSet<(RepairStage From, RepairEventKind Kind, RepairStage? To, RepairRefusal? Refusal)> Seen { get; } = [];

        public RepairStep Last { get; private set; } = null!;

        public void Next()
        {
            Session++;
            Date = Date.AddDays(3);
        }

        public RepairEvent Ev(RepairEventKind kind, bool correct = true) =>
            RepairEvent.IsAttempt(kind) ? new(kind, Session, Date, correct, ++_id) : new(kind, Session, Date, correct);

        public RepairStep Send(RepairEvent ev)
        {
            RepairStage from = State.Stage;
            RepairStep step = _machine.Apply(State, ev);
            Seen.Add((from, ev.Kind, step.Accepted ? step.State.Stage : null, step.Refusal));
            State = step.State;
            return Last = step;
        }

        public RepairStep Try(RepairEventKind kind, bool correct = true) => Send(Ev(kind, correct));

        public RepairStep Go(RepairEventKind kind, bool correct = true)
        {
            RepairStep step = Try(kind, correct);
            Assert.True(step.Accepted, $"{kind} refused ({step.Refusal}) in {State.Stage}");
            return step;
        }

        public void Trigger()
        {
            Next();
            Go(RepairEventKind.ProcessError);
            Next();
            Go(RepairEventKind.ProcessError);
        }

        // Из Triggered в нужное состояние рабочих этапов (в слоте, раз за сессию); слотов израсходован один.
        public void DriveTo(RepairStage stage)
        {
            if (stage == RepairStage.Triggered)
            {
                return;
            }

            Next();
            Go(RepairEventKind.RepairSlotOpened);
            if (stage == RepairStage.Awareness)
            {
                return;
            }

            Go(RepairEventKind.AwarenessCompleted);
            if (stage == RepairStage.SlowControlled)
            {
                return;
            }

            Go(RepairEventKind.SlowAttempt, false);
            for (int i = 0; i < 3; i++)
            {
                Go(RepairEventKind.SlowAttempt);
            }

            if (stage == RepairStage.Interleaved)
            {
                return;
            }

            Go(RepairEventKind.InterleavedAttempt, false);
            Go(RepairEventKind.InterleavedAttempt);
            if (stage == RepairStage.Transfer)
            {
                return;
            }

            Go(RepairEventKind.TransferPairAttempt);
            Go(RepairEventKind.TransferWordAttempt);
        }

        public RepairStep FailCheck()
        {
            DriveTo(RepairStage.SpeedCheckDue);
            Next();
            return Go(RepairEventKind.SpeedCheck, false);
        }

        public RepairStep Succeed()
        {
            DriveTo(RepairStage.SpeedCheckDue);
            Next();
            return Go(RepairEventKind.SpeedCheck);
        }

        // Три безуспешных цикла подряд; последний шаг — флаг.
        public RepairStep FlagByThreeFailures()
        {
            Trigger();
            FailCheck();
            FailCheck();
            return FailCheck();
        }

        // Расходует слоты рабочего состояния до лимита; последний слот засчитывает цикл безуспешным.
        public RepairStep ExhaustSlots()
        {
            while (State.SlotsInCycle < MaxSlots)
            {
                Next();
                Go(RepairEventKind.RepairSlotOpened);
            }

            Next();
            return Go(RepairEventKind.RepairSlotOpened);
        }

        // Отказы, не меняющие состояние: устаревшая сессия, повтор, слишком рано, неверный идентификатор попытки.
        // Ожидаемая причина берётся из таблицы: безусловный отказ состояния (NotExpectedInState) перекрывает условные.
        public void Probe()
        {
            RepairState before = State;
            RepairStage stage = State.Stage;
            int ls = State.LastSession ?? 0;
            RepairRefusal Expect(RepairEventKind kind, RepairRefusal conditional) =>
                RepairTransitionTable.Get(stage, kind) is { Refusal: { } unconditional } ? unconditional : conditional;

            foreach (RepairEventKind kind in new[]
            {
                RepairEventKind.RepairSlotOpened, RepairEventKind.AwarenessCompleted, RepairEventKind.SlowAttempt,
                RepairEventKind.InterleavedAttempt, RepairEventKind.TransferPairAttempt, RepairEventKind.TransferWordAttempt,
                RepairEventKind.SpeedCheck,
            })
            {
                Assert.Equal(Expect(kind, RepairRefusal.StaleSession), Send(new RepairEvent(kind, ls - 1, Date, true, long.MaxValue)).Refusal);
                if (RepairEvent.IsAttempt(kind))
                {
                    if (State.LastAttemptId is { } id)
                    {
                        Assert.Equal(Expect(kind, RepairRefusal.DuplicateEvent), Send(new RepairEvent(kind, ls, Date, true, id)).Refusal);
                    }

                    Assert.Equal(Expect(kind, RepairRefusal.InvalidAttemptId), Send(new RepairEvent(kind, ls, Date, true, 0)).Refusal);
                    Assert.Equal(Expect(kind, RepairRefusal.InvalidAttemptId), Send(new RepairEvent(kind, ls, Date, true, -5)).Refusal);
                }
            }

            if (State.LastSlotSession is { } slot)
            {
                Assert.Equal(Expect(RepairEventKind.RepairSlotOpened, slot < ls ? RepairRefusal.StaleSession : RepairRefusal.DuplicateEvent), Send(RepairEvent.RepairSlotOpened(slot, Date)).Refusal);
            }

            if (State.TriggeredInSession is { } trig)
            {
                RepairRefusal sameSession = trig < ls ? RepairRefusal.StaleSession
                    : State.LastSlotSession is { } lastSlot && trig <= lastSlot ? RepairRefusal.DuplicateEvent : RepairRefusal.TooEarly;
                Assert.Equal(Expect(RepairEventKind.RepairSlotOpened, sameSession), Send(RepairEvent.RepairSlotOpened(trig, Date)).Refusal);
            }

            Assert.Equal(Expect(RepairEventKind.SpeedCheck, RepairRefusal.TooEarly), Send(new RepairEvent(RepairEventKind.SpeedCheck, ls, Date.AddDays(-60), true, long.MaxValue)).Refusal);
            if (!State.ParentFlagRaised)
            {
                Assert.Equal(RepairRefusal.NotFlagged, Try(RepairEventKind.FlagCleared).Refusal);
            }

            Assert.Equal(before, State);
        }
    }

    // --- сценарии §4.7, по одному на стрелку диаграммы ---

    [Fact]
    public void Scenario_Idle_to_Triggered_by_process_error_in_two_sessions()
    {
        var w = new Walker();
        w.Next();
        RepairStep first = w.Go(RepairEventKind.ProcessError);
        Assert.Equal(RepairStage.Idle, first.State.Stage);
        Assert.Empty(first.Actions);

        w.Next();
        RepairStep second = w.Go(RepairEventKind.ProcessError);
        Assert.Equal(RepairStage.Triggered, second.State.Stage);
        Assert.Equal(2, second.State.TriggeredInSession);
        Assert.Equal([new RepairAction(RepairActionKind.ScheduleRepairSlot)], second.Actions);
    }

    [Fact]
    public void Scenario_Idle_to_Triggered_by_print_habit_flag()
    {
        var w = new Walker();
        w.Next();
        RepairStep step = w.Go(RepairEventKind.PrintHabitFlagged);
        Assert.Equal(RepairStage.Triggered, step.State.Stage);
        Assert.Equal(0, step.State.Cycles);
        Assert.True(step.State.PrintHabitCycleStarted);
        Assert.Equal([new RepairAction(RepairActionKind.ScheduleRepairSlot)], step.Actions);
    }

    [Fact]
    public void Scenario_Triggered_to_Awareness_in_next_session()
    {
        var w = new Walker();
        w.Trigger();
        w.DriveTo(RepairStage.Awareness);
        Assert.Equal(RepairStage.Awareness, w.State.Stage);
        Assert.Equal(1, w.State.SlotsInCycle);
    }

    [Fact]
    public void Scenario_Awareness_to_SlowControlled_when_E06_done()
    {
        var w = new Walker();
        w.Trigger();
        w.DriveTo(RepairStage.SlowControlled);
        Assert.Equal(RepairStage.SlowControlled, w.State.Stage);
    }

    [Fact]
    public void Scenario_SlowControlled_to_Interleaved_after_three_correct_in_a_row()
    {
        var w = new Walker();
        w.Trigger();
        w.DriveTo(RepairStage.SlowControlled);
        w.Go(RepairEventKind.SlowAttempt);
        w.Go(RepairEventKind.SlowAttempt);
        Assert.Equal(RepairStage.SlowControlled, w.State.Stage);
        w.Go(RepairEventKind.SlowAttempt);
        Assert.Equal(RepairStage.Interleaved, w.State.Stage);
    }

    [Fact]
    public void Slow_error_breaks_the_streak()
    {
        var w = new Walker();
        w.Trigger();
        w.DriveTo(RepairStage.SlowControlled);
        w.Go(RepairEventKind.SlowAttempt);
        w.Go(RepairEventKind.SlowAttempt);
        w.Go(RepairEventKind.SlowAttempt, false);
        Assert.Equal(0, w.State.StageStreak);
        w.Go(RepairEventKind.SlowAttempt);
        w.Go(RepairEventKind.SlowAttempt);
        Assert.Equal(RepairStage.SlowControlled, w.State.Stage);
        w.Go(RepairEventKind.SlowAttempt);
        Assert.Equal(RepairStage.Interleaved, w.State.Stage);
    }

    [Fact]
    public void Scenario_Interleaved_to_Transfer_when_letter_correct_among_others()
    {
        var w = new Walker();
        w.Trigger();
        w.DriveTo(RepairStage.Interleaved);
        w.Go(RepairEventKind.InterleavedAttempt, false);
        Assert.Equal(RepairStage.Interleaved, w.State.Stage);
        w.Go(RepairEventKind.InterleavedAttempt);
        Assert.Equal(RepairStage.Transfer, w.State.Stage);
    }

    [Fact]
    public void Scenario_Transfer_to_SpeedCheckDue_needs_both_pair_and_word_in_any_order()
    {
        var w = new Walker();
        w.Trigger();
        w.DriveTo(RepairStage.Transfer);
        w.Go(RepairEventKind.TransferWordAttempt);
        Assert.Equal(RepairStage.Transfer, w.State.Stage);
        RepairStep done = w.Go(RepairEventKind.TransferPairAttempt);
        DateOnly due = w.Date.AddDays(2);
        Assert.Equal(RepairStage.SpeedCheckDue, done.State.Stage);
        Assert.Equal(due, done.State.SpeedCheckDueOn);
        Assert.Equal([new RepairAction(RepairActionKind.ScheduleSpeedCheck, due)], done.Actions);
    }

    [Fact]
    public void Transfer_wrong_attempt_does_not_advance_and_keeps_earned_part()
    {
        var w = new Walker();
        w.Trigger();
        w.DriveTo(RepairStage.Transfer);
        w.Go(RepairEventKind.TransferPairAttempt);
        w.Go(RepairEventKind.TransferWordAttempt, false);
        Assert.Equal(RepairStage.Transfer, w.State.Stage);
        Assert.True(w.State.PairDone);
        w.Go(RepairEventKind.TransferWordAttempt);
        Assert.Equal(RepairStage.SpeedCheckDue, w.State.Stage);
    }

    [Fact]
    public void Scenario_SpeedCheckDue_to_Idle_on_success_and_resets_cycles()
    {
        var w = new Walker();
        w.Trigger();
        w.FailCheck();
        Assert.Equal(1, w.State.Cycles);
        RepairStep step = w.Succeed();
        Assert.Equal(RepairStage.Idle, step.State.Stage);
        Assert.Equal(0, step.State.Cycles);
        Assert.False(step.State.ParentFlagRaised);
        Assert.Empty(step.Actions);
    }

    [Fact]
    public void Scenario_SpeedCheckDue_to_Triggered_on_failure_with_cycles_plus_one()
    {
        var w = new Walker();
        w.Trigger();
        RepairStep step = w.FailCheck();
        Assert.Equal(RepairStage.Triggered, step.State.Stage);
        Assert.Equal(1, step.State.Cycles);
        Assert.Equal(w.Session, step.State.TriggeredInSession);
        Assert.Equal([new RepairAction(RepairActionKind.ScheduleRepairSlot)], step.Actions);
    }

    [Fact]
    public void Scenario_Triggered_to_Flagged_exactly_on_third_failed_cycle()
    {
        var w = new Walker();
        w.Trigger();
        for (int cycle = 1; cycle <= 3; cycle++)
        {
            RepairStep fail = w.FailCheck();
            Assert.Equal(cycle, fail.State.Cycles);
            if (cycle < 3)
            {
                Assert.Equal(RepairStage.Triggered, fail.State.Stage);
                Assert.DoesNotContain(fail.Actions, a => a.Kind == RepairActionKind.RaiseParentFlag);
            }
            else
            {
                Assert.Equal(RepairStage.Flagged, fail.State.Stage);
                Assert.True(fail.State.ParentFlagRaised);
                Assert.Equal([new RepairAction(RepairActionKind.RaiseParentFlag, Cycles: 3)], fail.Actions);
            }
        }
    }

    // --- правка 1: флаг — уведомление, работа продолжается ---

    [Fact]
    public void Flagged_letter_keeps_working_new_errors_restart_the_cycle_without_a_second_flag()
    {
        var w = new Walker();
        w.FlagByThreeFailures();
        Assert.Equal(RepairStage.Flagged, w.State.Stage);

        w.Next();
        Assert.Equal(RepairStage.Flagged, w.Go(RepairEventKind.ProcessError).State.Stage);
        w.Next();
        RepairStep restart = w.Go(RepairEventKind.ProcessError);
        Assert.Equal(RepairStage.Triggered, restart.State.Stage);
        Assert.True(restart.State.ParentFlagRaised);

        // R1 п.14: четвёртый провал при поднятом флаге — снова Flagged без второго флага, цикл заново не запускается
        RepairStep fail = w.FailCheck();
        Assert.Equal(RepairStage.Flagged, fail.State.Stage);
        Assert.Equal(4, fail.State.Cycles);
        Assert.Empty(fail.Actions);
        Assert.True(fail.State.ParentFlagRaised);
        Assert.Empty(fail.State.ProcessErrorSessions);

        // во Flagged ошибки копятся заново: одна сессия цикл не запускает, вторая — запускает
        w.Next();
        Assert.Equal(RepairStage.Flagged, w.Go(RepairEventKind.ProcessError).State.Stage);
        w.Next();
        Assert.Equal(RepairStage.Triggered, w.Go(RepairEventKind.ProcessError).State.Stage);
    }

    [Fact]
    public void ProcessError_in_a_session_not_after_the_end_of_the_previous_cycle_is_stale()
    {
        // R1 п.15: повторная доставка старой ошибки не должна запускать ложный цикл
        var w = new Walker();
        w.Trigger();
        RepairStep ok = w.Succeed();
        Assert.Equal(RepairStage.Idle, ok.State.Stage);
        int endSession = ok.State.LastSession!.Value;
        Assert.Equal(RepairRefusal.StaleSession, w.Send(RepairEvent.ProcessError(endSession, w.Date)).Refusal);
        Assert.Equal(RepairRefusal.StaleSession, w.Send(RepairEvent.ProcessError(endSession - 3, w.Date)).Refusal);
        Assert.Empty(w.State.ProcessErrorSessions);
        Assert.True(w.Send(RepairEvent.ProcessError(endSession + 1, w.Date)).Accepted);
        Assert.Equal([endSession + 1], w.State.ProcessErrorSessions);
    }

    [Fact]
    public void ProcessErrors_out_of_order_before_the_first_cycle_are_still_accepted()
    {
        var w = new Walker();
        Assert.True(w.Send(RepairEvent.ProcessError(5, D0)).Accepted);
        RepairStep second = w.Send(RepairEvent.ProcessError(3, D0));
        Assert.True(second.Accepted);
        Assert.Equal(RepairStage.Triggered, second.State.Stage);
        Assert.Equal(5, second.State.TriggeredInSession);
    }

    [Theory]
    [InlineData(RepairEventKind.SlowAttempt, RepairStage.SlowControlled)]
    [InlineData(RepairEventKind.InterleavedAttempt, RepairStage.Interleaved)]
    [InlineData(RepairEventKind.TransferPairAttempt, RepairStage.Transfer)]
    [InlineData(RepairEventKind.TransferWordAttempt, RepairStage.Transfer)]
    [InlineData(RepairEventKind.SpeedCheck, RepairStage.SpeedCheckDue)]
    public void Attempt_events_with_a_non_positive_id_are_refused_with_their_own_reason(RepairEventKind kind, RepairStage stage)
    {
        var w = new Walker();
        w.Trigger();
        w.DriveTo(stage);
        RepairState before = w.State;
        Assert.Equal(RepairRefusal.InvalidAttemptId, w.Send(new RepairEvent(kind, w.Session, w.Date, true, 0)).Refusal);
        Assert.Equal(RepairRefusal.InvalidAttemptId, w.Send(new RepairEvent(kind, w.Session, w.Date, true, -1)).Refusal);
        Assert.Equal(RepairRefusal.InvalidAttemptId, w.Send(new RepairEvent(kind, w.Session, w.Date)).Refusal);   // без идентификатора вовсе
        Assert.Equal(before, w.State);
        Assert.True(w.Send(new RepairEvent(kind, w.Session + 1, w.Date.AddDays(10), true, long.MaxValue - 1)).Accepted);
    }

    [Fact]
    public void Success_resets_cycles_but_leaves_the_parent_flag()
    {
        var w = new Walker();
        w.FlagByThreeFailures();
        w.Next();
        w.Go(RepairEventKind.ProcessError);
        w.Next();
        w.Go(RepairEventKind.ProcessError);
        RepairStep ok = w.Succeed();
        Assert.Equal(RepairStage.Flagged, ok.State.Stage);
        Assert.Equal(0, ok.State.Cycles);
        Assert.True(ok.State.ParentFlagRaised);
        Assert.Empty(ok.Actions);
    }

    [Fact]
    public void FlagCleared_in_Flagged_returns_to_Idle_with_zero_cycles()
    {
        var w = new Walker();
        w.FlagByThreeFailures();
        w.Next();
        RepairStep step = w.Go(RepairEventKind.FlagCleared);
        Assert.Equal(RepairStage.Idle, step.State.Stage);
        Assert.Equal(0, step.State.Cycles);
        Assert.False(step.State.ParentFlagRaised);
        Assert.Equal([new RepairAction(RepairActionKind.ClearParentFlag)], step.Actions);
    }

    [Fact]
    public void FlagCleared_in_a_running_cycle_clears_the_flag_and_cycles_but_not_the_stage()
    {
        var w = new Walker();
        w.FlagByThreeFailures();
        w.Next();
        w.Go(RepairEventKind.ProcessError);
        w.Next();
        w.Go(RepairEventKind.ProcessError);
        w.DriveTo(RepairStage.Interleaved);
        RepairStep step = w.Go(RepairEventKind.FlagCleared);
        Assert.Equal(RepairStage.Interleaved, step.State.Stage);
        Assert.False(step.State.ParentFlagRaised);
        Assert.Equal(0, step.State.Cycles);
        Assert.Equal(RepairRefusal.NotFlagged, w.Try(RepairEventKind.FlagCleared).Refusal);
    }

    [Fact]
    public void FlagCleared_without_a_flag_is_refused()
    {
        var w = new Walker();
        Assert.Equal(RepairRefusal.NotFlagged, w.Try(RepairEventKind.FlagCleared).Refusal);
        w.Trigger();
        Assert.Equal(RepairRefusal.NotFlagged, w.Try(RepairEventKind.FlagCleared).Refusal);
    }

    // --- правка 2: лимит слотов ---

    [Theory]
    [InlineData(RepairStage.Awareness)]
    [InlineData(RepairStage.SlowControlled)]
    [InlineData(RepairStage.Interleaved)]
    [InlineData(RepairStage.Transfer)]
    public void Slot_limit_makes_a_stuck_cycle_unsuccessful(RepairStage stuckAt)
    {
        var w = new Walker();
        w.Trigger();
        w.DriveTo(stuckAt);
        while (w.State.SlotsInCycle < MaxSlots)
        {
            w.Next();
            RepairStep inside = w.Go(RepairEventKind.RepairSlotOpened);
            Assert.Equal(stuckAt, inside.State.Stage);
        }

        w.Next();
        RepairStep over = w.Go(RepairEventKind.RepairSlotOpened);
        Assert.Equal(RepairStage.Triggered, over.State.Stage);
        Assert.Equal(1, over.State.Cycles);
        Assert.Equal(0, over.State.SlotsInCycle);
        Assert.Equal([new RepairAction(RepairActionKind.ScheduleRepairSlot)], over.Actions);
    }

    [Fact]
    public void Three_cycles_lost_by_slot_limit_raise_the_flag()
    {
        var w = new Walker();
        w.Trigger();
        for (int cycle = 1; cycle <= 3; cycle++)
        {
            w.DriveTo(RepairStage.SlowControlled); // ребёнок не набирает серию
            RepairStep over = w.ExhaustSlots();
            Assert.Equal(cycle, over.State.Cycles);
            Assert.Equal(cycle < 3 ? RepairStage.Triggered : RepairStage.Flagged, over.State.Stage);
            Assert.Equal(cycle == 3, over.Actions.Any(a => a.Kind == RepairActionKind.RaiseParentFlag));
        }
    }

    [Fact]
    public void Slot_at_most_once_per_session_and_not_in_trigger_session()
    {
        var w = new Walker();
        w.Trigger();
        Assert.Equal(RepairRefusal.TooEarly, w.Try(RepairEventKind.RepairSlotOpened).Refusal);
        w.Next();
        w.Go(RepairEventKind.RepairSlotOpened);
        Assert.Equal(RepairRefusal.DuplicateEvent, w.Try(RepairEventKind.RepairSlotOpened).Refusal);
    }

    // --- правка 3: ProcessCorrect ничего не меняет ---

    [Fact]
    public void ProcessCorrect_does_not_erase_errors_in_any_order_within_a_session()
    {
        var w = new Walker();
        w.Next();
        RepairEvent err1 = w.Ev(RepairEventKind.ProcessError);
        RepairEvent ok1 = w.Ev(RepairEventKind.ProcessCorrect);
        w.Send(err1);
        w.Send(ok1);
        w.Next();
        Assert.Equal(RepairStage.Triggered, w.Go(RepairEventKind.ProcessError).State.Stage);

        var reversed = new Walker();
        reversed.Next();
        reversed.Send(ok1);
        reversed.Send(err1);
        reversed.Next();
        Assert.Equal(RepairStage.Triggered, reversed.Go(RepairEventKind.ProcessError).State.Stage);
    }

    [Fact]
    public void ProcessCorrect_is_accepted_and_changes_nothing_in_every_stage()
    {
        foreach (RepairStage stage in Enum.GetValues<RepairStage>())
        {
            Walker w = At(stage);
            RepairState before = w.State;
            w.Next();
            RepairStep step = w.Go(RepairEventKind.ProcessCorrect);
            Assert.Equal(before, step.State);
            Assert.Empty(step.Actions);
        }
    }

    // --- правка 4: печатная привычка запускает цикл один раз ---

    [Fact]
    public void Print_habit_flag_starts_a_cycle_only_once()
    {
        var w = new Walker();
        w.Next();
        w.Go(RepairEventKind.PrintHabitFlagged);
        w.Succeed();
        Assert.Equal(RepairStage.Idle, w.State.Stage);
        Assert.True(w.State.PrintHabitCycleStarted);

        w.Next();
        RepairStep again = w.Try(RepairEventKind.PrintHabitFlagged);
        Assert.Equal(RepairRefusal.PrintHabitAlreadyUsed, again.Refusal);
        Assert.Equal(RepairStage.Idle, w.State.Stage);
    }

    [Fact]
    public void Print_habit_flag_during_a_cycle_is_already_in_cycle()
    {
        var w = new Walker();
        w.Trigger();
        Assert.Equal(RepairRefusal.AlreadyInCycle, w.Try(RepairEventKind.PrintHabitFlagged).Refusal);
    }

    // --- правка 5: идемпотентность попыток ---

    [Fact]
    public void Same_correct_attempt_delivered_three_times_counts_once()
    {
        var w = new Walker();
        w.Trigger();
        w.DriveTo(RepairStage.SlowControlled);
        RepairEvent attempt = w.Ev(RepairEventKind.SlowAttempt);
        Assert.True(w.Send(attempt).Accepted);
        Assert.Equal(RepairRefusal.DuplicateEvent, w.Send(attempt).Refusal);
        Assert.Equal(RepairRefusal.DuplicateEvent, w.Send(attempt).Refusal);
        Assert.Equal(1, w.State.StageStreak);
    }

    [Fact]
    public void Attempt_with_an_older_id_is_a_duplicate_and_speed_check_too()
    {
        var w = new Walker();
        w.Trigger();
        w.DriveTo(RepairStage.SpeedCheckDue);
        w.Next();
        RepairEvent check = w.Ev(RepairEventKind.SpeedCheck, false);
        Assert.True(w.Send(check).Accepted);
        Assert.Equal(1, w.State.Cycles);
        w.DriveTo(RepairStage.SpeedCheckDue);
        w.Next();
        RepairStep replay = w.Send(check);
        Assert.Equal(RepairRefusal.DuplicateEvent, replay.Refusal);
        Assert.Equal(1, w.State.Cycles);
    }

    // --- правка 7: сессии и даты не по порядку ---

    [Fact]
    public void TriggeredInSession_is_the_greatest_session_not_the_last_arrived()
    {
        var w = new Walker();
        w.Send(RepairEvent.ProcessError(5, D0));
        RepairStep step = w.Send(RepairEvent.ProcessError(3, D0));
        Assert.Equal(RepairStage.Triggered, step.State.Stage);
        Assert.Equal(5, step.State.TriggeredInSession);
        Assert.Equal(RepairRefusal.TooEarly, w.Send(RepairEvent.RepairSlotOpened(5, D0)).Refusal);
        Assert.True(w.Send(RepairEvent.RepairSlotOpened(6, D0)).Accepted);
    }

    [Fact]
    public void Speed_check_due_date_counts_from_the_greatest_transfer_date()
    {
        var w = new Walker();
        w.Trigger();
        w.DriveTo(RepairStage.Transfer);
        DateOnly late = w.Date.AddDays(5);
        w.Send(new RepairEvent(RepairEventKind.TransferPairAttempt, w.Session, late, true, 1000));
        RepairStep done = w.Send(new RepairEvent(RepairEventKind.TransferWordAttempt, w.Session, w.Date, true, 1001));
        Assert.Equal(RepairStage.SpeedCheckDue, done.State.Stage);
        Assert.Equal(late.AddDays(2), done.State.SpeedCheckDueOn);
    }

    [Fact]
    public void Cycle_events_from_an_earlier_session_are_stale()
    {
        var w = new Walker();
        w.Trigger();
        w.DriveTo(RepairStage.SlowControlled);
        int session = w.Session;
        RepairStep stale = w.Send(new RepairEvent(RepairEventKind.SlowAttempt, session - 1, w.Date, true, 9999));
        Assert.Equal(RepairRefusal.StaleSession, stale.Refusal);
        Assert.Equal(RepairRefusal.StaleSession, w.Send(new RepairEvent(RepairEventKind.RepairSlotOpened, session - 1, w.Date)).Refusal);
        Assert.Equal(0, w.State.StageStreak);

        Walker aware = At(RepairStage.Awareness);
        Assert.Equal(RepairRefusal.StaleSession, aware.Send(new RepairEvent(RepairEventKind.AwarenessCompleted, aware.Session - 1, aware.Date)).Refusal);
    }

    [Fact]
    public void Out_of_order_and_repeated_events_are_refused_without_changing_state()
    {
        var w = new Walker();
        w.Trigger();
        w.DriveTo(RepairStage.SlowControlled);
        RepairState before = w.State;
        Assert.Equal(RepairRefusal.NotExpectedInState, w.Try(RepairEventKind.AwarenessCompleted).Refusal);
        Assert.Equal(RepairRefusal.NotExpectedInState, w.Try(RepairEventKind.SpeedCheck).Refusal);
        Assert.Equal(RepairRefusal.AlreadyInCycle, w.Try(RepairEventKind.ProcessError).Refusal);
        Assert.Equal(before, w.State);
    }

    [Fact]
    public void Speed_check_before_due_date_is_too_early()
    {
        var w = new Walker();
        w.Trigger();
        w.DriveTo(RepairStage.SpeedCheckDue);
        RepairState before = w.State;
        RepairStep early = w.Send(new RepairEvent(RepairEventKind.SpeedCheck, w.Session, w.Date.AddDays(1), true, 5000));
        Assert.Equal(RepairRefusal.TooEarly, early.Refusal);
        Assert.Equal(before, w.State);
        Assert.True(w.Send(new RepairEvent(RepairEventKind.SpeedCheck, w.Session, w.Date.AddDays(2), true, 5001)).Accepted);
    }

    [Fact]
    public void Two_errors_in_the_same_session_count_once()
    {
        var w = new Walker();
        w.Next();
        RepairEvent err = w.Ev(RepairEventKind.ProcessError);
        Assert.True(w.Send(err).Accepted);
        Assert.Equal(RepairRefusal.DuplicateEvent, w.Send(err).Refusal);
        Assert.Equal(RepairStage.Idle, w.State.Stage);
    }

    // --- состояния, собранные реальными событиями ---

    private static Walker At(RepairStage stage)
    {
        var w = new Walker();
        switch (stage)
        {
            case RepairStage.Idle:
                break;
            case RepairStage.Flagged:
                w.FlagByThreeFailures();
                break;
            default:
                w.Trigger();
                w.DriveTo(stage);
                break;
        }

        Assert.Equal(stage, w.State.Stage);
        return w;
    }

    // --- таблица переходов ---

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

    [Theory]
    [MemberData(nameof(AllPairs))]
    public void Every_state_event_pair_is_a_transition_or_an_explicit_refusal(RepairStage stage, RepairEventKind kind)
    {
        RepairRule rule = RepairTransitionTable.Get(stage, kind); // не бросает: пара определена
        Assert.True(rule.IsRefusal ? rule.Targets.IsEmpty : !rule.Targets.IsEmpty, "a rule is either a refusal or has targets");

        Walker w = At(stage);
        RepairState state = w.State;
        RepairStep step = Machine.Apply(state, new RepairEvent(kind, 1000, D0.AddDays(1000), true, 1_000_000));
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

    private static void Edges(HashSet<(RepairStage, RepairEventKind, RepairStage)> set, RepairStage stage, RepairEventKind kind, params RepairStage[] targets)
    {
        foreach (RepairStage t in targets)
        {
            set.Add((stage, kind, t));
        }
    }

    [Fact]
    public void Table_has_exactly_the_transitions_of_the_diagram_including_loops()
    {
        const RepairStage I = RepairStage.Idle;
        const RepairStage T = RepairStage.Triggered;
        const RepairStage A = RepairStage.Awareness;
        const RepairStage S = RepairStage.SlowControlled;
        const RepairStage N = RepairStage.Interleaved;
        const RepairStage R = RepairStage.Transfer;
        const RepairStage C = RepairStage.SpeedCheckDue;
        const RepairStage F = RepairStage.Flagged;
        var expected = new HashSet<(RepairStage, RepairEventKind, RepairStage)>();
        foreach (RepairStage st in Enum.GetValues<RepairStage>())
        {
            Edges(expected, st, RepairEventKind.ProcessCorrect, st);
        }

        Edges(expected, I, RepairEventKind.ProcessError, I, T);
        Edges(expected, F, RepairEventKind.ProcessError, F, T);
        Edges(expected, I, RepairEventKind.PrintHabitFlagged, T);
        Edges(expected, F, RepairEventKind.PrintHabitFlagged, T);
        Edges(expected, T, RepairEventKind.RepairSlotOpened, A);
        foreach (RepairStage st in new[] { A, S, N, R })
        {
            Edges(expected, st, RepairEventKind.RepairSlotOpened, st, T, F);
        }

        Edges(expected, A, RepairEventKind.AwarenessCompleted, S);
        Edges(expected, S, RepairEventKind.SlowAttempt, S, N);
        Edges(expected, N, RepairEventKind.InterleavedAttempt, N, R);
        Edges(expected, R, RepairEventKind.TransferPairAttempt, R, C);
        Edges(expected, R, RepairEventKind.TransferWordAttempt, R, C);
        Edges(expected, C, RepairEventKind.SpeedCheck, I, T, F);
        Edges(expected, F, RepairEventKind.FlagCleared, I);
        foreach (RepairStage st in new[] { T, A, S, N, R, C })
        {
            Edges(expected, st, RepairEventKind.FlagCleared, st);
        }

        var actual = new HashSet<(RepairStage, RepairEventKind, RepairStage)>();
        foreach (RepairStage stage in Enum.GetValues<RepairStage>())
        {
            foreach (RepairEventKind kind in Enum.GetValues<RepairEventKind>())
            {
                Edges(actual, stage, kind, [.. RepairTransitionTable.Get(stage, kind).Targets]);
            }
        }

        Assert.Equal(expected.OrderBy(x => x.ToString()), actual.OrderBy(x => x.ToString()));
    }

    // Реальные последовательности событий, проходящие все ветки.
    private static HashSet<(RepairStage From, RepairEventKind Kind, RepairStage? To, RepairRefusal? Refusal)> RunScripts()
    {
        var seen = new HashSet<(RepairStage, RepairEventKind, RepairStage?, RepairRefusal?)>();
        RepairStage[] working = [RepairStage.Awareness, RepairStage.SlowControlled, RepairStage.Interleaved, RepairStage.Transfer];

        // 1. Пробы отказов на каждом этапе, повторные слоты, полный успех, печатная привычка.
        var w = new Walker();
        w.Next();
        RepairEvent first = w.Ev(RepairEventKind.ProcessError);
        w.Send(first);
        w.Send(first); // повтор сессии
        w.Go(RepairEventKind.ProcessCorrect);
        Merge(seen, w);
        foreach (RepairStage stage in new[] { RepairStage.Triggered, RepairStage.Awareness, RepairStage.SlowControlled, RepairStage.Interleaved, RepairStage.Transfer, RepairStage.SpeedCheckDue })
        {
            w = new Walker();
            w.Trigger();
            w.DriveTo(stage);
            if (stage == RepairStage.SlowControlled)
            {
                w.Go(RepairEventKind.SlowAttempt, false);
            }

            w.Go(RepairEventKind.ProcessCorrect);
            w.Try(RepairEventKind.ProcessError);
            w.Try(RepairEventKind.PrintHabitFlagged);
            w.Probe();
            if (stage is not (RepairStage.Triggered or RepairStage.SpeedCheckDue))
            {
                w.Next();
                w.Go(RepairEventKind.RepairSlotOpened); // слот в том же этапе
                w.Probe();
            }

            if (stage == RepairStage.SpeedCheckDue)
            {
                w.Next();
                w.Go(RepairEventKind.SpeedCheck);
                Assert.Equal(RepairStage.Idle, w.State.Stage);
            }

            Merge(seen, w);
        }

        w = new Walker();
        w.Trigger();
        w.DriveTo(RepairStage.Transfer);
        w.Go(RepairEventKind.TransferWordAttempt); // слово раньше пары
        w.Go(RepairEventKind.TransferPairAttempt);
        Merge(seen, w);

        w = new Walker();
        w.Next();
        w.Go(RepairEventKind.PrintHabitFlagged);
        w.Succeed();
        w.Next();
        w.Try(RepairEventKind.PrintHabitFlagged); // PrintHabitAlreadyUsed в Idle
        w.Try(RepairEventKind.FlagCleared);
        Merge(seen, w);

        // 2. Три провала → Flagged, работа продолжается, снятие флага.
        w = new Walker();
        w.FlagByThreeFailures();
        w.Try(RepairEventKind.AwarenessCompleted);
        w.Go(RepairEventKind.ProcessCorrect);
        w.Next();
        RepairEvent err = w.Ev(RepairEventKind.ProcessError);
        w.Send(err);
        w.Send(err);
        w.Try(RepairEventKind.PrintHabitFlagged); // из Flagged → Triggered
        Merge(seen, w);
        w = new Walker();
        w.FlagByThreeFailures();
        w.Next();
        w.Go(RepairEventKind.PrintHabitFlagged);
        Merge(seen, w);
        w = new Walker();
        w.Next();
        w.Go(RepairEventKind.PrintHabitFlagged);
        w.Succeed();
        w.Trigger();
        w.FailCheck();
        w.FailCheck();
        w.FailCheck();
        w.Try(RepairEventKind.PrintHabitFlagged); // Flagged, привычка уже использована
        w.Go(RepairEventKind.FlagCleared);
        Merge(seen, w);

        // 3. Флаг поднят, цикл идёт в каждом состоянии: FlagCleared, успех → Flagged.
        foreach (RepairStage stage in new[] { RepairStage.Triggered, RepairStage.Awareness, RepairStage.SlowControlled, RepairStage.Interleaved, RepairStage.Transfer, RepairStage.SpeedCheckDue })
        {
            w = new Walker();
            w.FlagByThreeFailures();
            w.Next();
            w.Go(RepairEventKind.ProcessError);
            w.Next();
            w.Go(RepairEventKind.ProcessError);
            w.DriveTo(stage);
            w.Go(RepairEventKind.ProcessCorrect);
            w.Go(RepairEventKind.FlagCleared);
            Merge(seen, w);
        }

        w = new Walker();
        w.FlagByThreeFailures();
        w.Next();
        w.Go(RepairEventKind.ProcessError);
        w.Next();
        w.Go(RepairEventKind.ProcessError);
        w.Succeed(); // успех при поднятом флаге → Flagged
        Merge(seen, w);

        // 4. Лимит слотов в каждом рабочем состоянии: → Triggered и → Flagged.
        foreach (RepairStage stage in working)
        {
            w = new Walker();
            w.Trigger();
            w.DriveTo(stage);
            w.ExhaustSlots();
            Merge(seen, w);

            w = new Walker();
            w.Trigger();
            w.FailCheck();
            w.FailCheck();
            w.DriveTo(stage);
            w.ExhaustSlots();
            Assert.Equal(RepairStage.Flagged, w.State.Stage);
            Merge(seen, w);
        }

        // 5. Повтор слота и проба в Triggered после лимита (DuplicateEvent, StaleSession, TooEarly).
        w = new Walker();
        w.Trigger();
        w.Probe();
        w.DriveTo(RepairStage.SlowControlled);
        w.ExhaustSlots();
        w.Probe();
        Merge(seen, w);
        return seen;
    }

    private static void Merge(HashSet<(RepairStage, RepairEventKind, RepairStage?, RepairRefusal?)> seen, Walker w) => seen.UnionWith(w.Seen);

    [Fact]
    public void Every_declared_target_is_reachable_by_a_real_event_sequence()
    {
        var seen = RunScripts();
        var missing = new List<string>();
        foreach (RepairStage stage in Enum.GetValues<RepairStage>())
        {
            foreach (RepairEventKind kind in Enum.GetValues<RepairEventKind>())
            {
                foreach (RepairStage target in RepairTransitionTable.Get(stage, kind).Targets)
                {
                    if (!seen.Contains((stage, kind, target, null)))
                    {
                        missing.Add($"{stage} --{kind}--> {target}");
                    }
                }
            }
        }

        Assert.True(missing.Count == 0, "unreachable declared transitions: " + string.Join("; ", missing));
    }

    [Fact]
    public void Every_conditional_refusal_is_reproduced_by_a_real_event_sequence()
    {
        var seen = RunScripts();
        var missing = new List<string>();
        foreach (RepairStage stage in Enum.GetValues<RepairStage>())
        {
            foreach (RepairEventKind kind in Enum.GetValues<RepairEventKind>())
            {
                foreach (RepairRefusal refusal in RepairTransitionTable.Get(stage, kind).ConditionalRefusals)
                {
                    if (!seen.Contains((stage, kind, null, refusal)))
                    {
                        missing.Add($"{stage} --{kind}--> refused {refusal}");
                    }
                }
            }
        }

        Assert.True(missing.Count == 0, "unreproduced conditional refusals: " + string.Join("; ", missing));
    }

    [Fact]
    public void Everything_observed_in_scripts_is_declared_in_the_table()
    {
        foreach ((RepairStage from, RepairEventKind kind, RepairStage? to, RepairRefusal? refusal) in RunScripts())
        {
            RepairRule rule = RepairTransitionTable.Get(from, kind);
            if (to is { } target)
            {
                Assert.Contains(target, rule.Targets);
            }
            else
            {
                Assert.True(rule.Refusal == refusal || rule.ConditionalRefusals.Contains(refusal!.Value), $"{from} {kind} refused {refusal} but table does not say so");
            }
        }
    }

    // --- конфигурация ---

    private static readonly string[] AllKeys =
    [
        RepairCycleConfig.TriggerSessionsKey, RepairCycleConfig.SpeedCheckDaysKey, RepairCycleConfig.FlagAfterCyclesKey,
        RepairCycleConfig.SlowCorrectInRowKey, RepairCycleConfig.MaxSlotsPerCycleKey,
    ];

    public static TheoryData<string> Keys()
    {
        var data = new TheoryData<string>();
        foreach (string key in AllKeys)
        {
            data.Add(key);
        }

        return data;
    }

    [Fact]
    public void Config_reads_all_five_numbers()
    {
        RepairCycleConfig c = RepairCycleConfig.FromSnapshot(Cfg());
        Assert.Equal((2, 2, 3, 3, MaxSlots), (c.TriggerSessions, c.SpeedCheckAfterDays, c.FlagAfterCycles, c.SlowCorrectInRow, c.MaxSlotsPerCycle));
    }

    [Fact]
    public void Changed_flagAfterCycles_moves_the_flag()
    {
        var machine = RepairCycleMachine.FromSnapshot(Cfg(v => v[RepairCycleConfig.FlagAfterCyclesKey] = "1"));
        var w = new Walker(machine);
        w.Trigger();
        RepairStep fail = w.FailCheck();
        Assert.Equal(RepairStage.Flagged, fail.State.Stage);
    }

    [Fact]
    public void Changed_trigger_sessions_speed_check_days_slow_streak_and_slot_limit_take_effect()
    {
        var machine = RepairCycleMachine.FromSnapshot(Cfg(v =>
        {
            v[RepairCycleConfig.TriggerSessionsKey] = "3";
            v[RepairCycleConfig.SpeedCheckDaysKey] = "5";
            v[RepairCycleConfig.SlowCorrectInRowKey] = "1";
            v[RepairCycleConfig.MaxSlotsPerCycleKey] = "1";
        }));
        var w = new Walker(machine);
        w.Next();
        w.Go(RepairEventKind.ProcessError);
        w.Next();
        w.Go(RepairEventKind.ProcessError);
        Assert.Equal(RepairStage.Idle, w.State.Stage);
        w.Next();
        Assert.Equal(RepairStage.Triggered, w.Go(RepairEventKind.ProcessError).State.Stage);

        w.Next();
        w.Go(RepairEventKind.RepairSlotOpened);
        w.Go(RepairEventKind.AwarenessCompleted);
        Assert.Equal(RepairStage.Interleaved, w.Go(RepairEventKind.SlowAttempt).State.Stage); // серия из одной
        w.Go(RepairEventKind.InterleavedAttempt);
        w.Go(RepairEventKind.TransferPairAttempt);
        Assert.Equal(w.Date.AddDays(5), w.Go(RepairEventKind.TransferWordAttempt).State.SpeedCheckDueOn);

        var limited = new Walker(machine);
        for (int i = 0; i < 3; i++)
        {
            limited.Next();
            limited.Go(RepairEventKind.ProcessError);
        }

        limited.Next();
        limited.Go(RepairEventKind.RepairSlotOpened);
        limited.Next();
        RepairStep over = limited.Go(RepairEventKind.RepairSlotOpened);
        Assert.Equal(RepairStage.Triggered, over.State.Stage);
        Assert.Equal(1, over.State.Cycles);
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void Missing_key_is_a_ConfigException_naming_the_key(string key)
    {
        ConfigSnapshot snapshot = Cfg(v => v.Remove(key));
        var ex = Assert.Throws<ConfigException>(() => RepairCycleMachine.FromSnapshot(snapshot));
        Assert.Contains(ex.Issues, i => i.StartsWith(key, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void Wrong_type_is_a_ConfigException(string key)
    {
        foreach (string raw in new[] { "\"two\"", "true", "2.5", "[1]" })
        {
            ConfigSnapshot snapshot = Cfg(v => v[key] = raw);
            var ex = Assert.Throws<ConfigException>(() => RepairCycleMachine.FromSnapshot(snapshot));
            Assert.Contains(ex.Issues, i => i.StartsWith(key, StringComparison.Ordinal));
        }
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void Zero_and_negative_values_are_a_ConfigException_for_every_key(string key)
    {
        foreach (string raw in new[] { "0", "-1", "-100" })
        {
            ConfigSnapshot snapshot = Cfg(v => v[key] = raw);
            var ex = Assert.Throws<ConfigException>(() => RepairCycleMachine.FromSnapshot(snapshot));
            Assert.Contains(ex.Issues, i => i.StartsWith(key, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void All_problems_are_reported_together()
    {
        ConfigSnapshot snapshot = Cfg(v =>
        {
            v.Remove(RepairCycleConfig.TriggerSessionsKey);
            v[RepairCycleConfig.FlagAfterCyclesKey] = "\"x\"";
            v[RepairCycleConfig.MaxSlotsPerCycleKey] = "0";
        });
        var ex = Assert.Throws<ConfigException>(() => RepairCycleConfig.FromSnapshot(snapshot));
        Assert.Equal(3, ex.Issues.Length);
    }

    // --- сохранение состояния (правка 8) ---

    [Theory]
    [InlineData(RepairStage.Idle)]
    [InlineData(RepairStage.Triggered)]
    [InlineData(RepairStage.Awareness)]
    [InlineData(RepairStage.SlowControlled)]
    [InlineData(RepairStage.Interleaved)]
    [InlineData(RepairStage.Transfer)]
    [InlineData(RepairStage.SpeedCheckDue)]
    [InlineData(RepairStage.Flagged)]
    public void State_round_trips_through_repair_json(RepairStage stage)
    {
        RepairState state = At(stage).State;
        string json = RepairStateCodec.Serialize(state);
        Assert.Equal(state, RepairStateCodec.Deserialize(json));
        Assert.Equal(json, RepairStateCodec.Serialize(RepairStateCodec.Deserialize(json)));
    }

    [Fact]
    public void State_with_every_field_set_round_trips()
    {
        var state = new RepairState(
            RepairStage.Transfer, 2, [4, 9], 7, 8, 6, 3, 2, true, true, new DateOnly(2026, 5, 6), new DateOnly(2026, 5, 8), true, true, 123456789012L);
        Assert.Equal(state, RepairStateCodec.Deserialize(RepairStateCodec.Serialize(state)));
    }

    // Коды выписаны вручную: порядок и значения перечисления на них не влияют.
    [Theory]
    [InlineData(RepairStage.Idle, "idle")]
    [InlineData(RepairStage.Triggered, "triggered")]
    [InlineData(RepairStage.Awareness, "awareness")]
    [InlineData(RepairStage.SlowControlled, "slowControlled")]
    [InlineData(RepairStage.Interleaved, "interleaved")]
    [InlineData(RepairStage.Transfer, "transfer")]
    [InlineData(RepairStage.SpeedCheckDue, "speedCheckDue")]
    [InlineData(RepairStage.Flagged, "flagged")]
    public void Stage_is_stored_as_a_fixed_string_code_not_an_enum_number(RepairStage stage, string code)
    {
        string json = RepairStateCodec.Serialize(RepairState.Initial with { Stage = stage });
        Assert.Contains($"\"stage\":\"{code}\"", json, StringComparison.Ordinal);
        string handwritten = $$"""{"v":1,"stage":"{{code}}","cycles":0,"processErrorSessions":[],"triggeredInSession":null,"lastSession":null,"lastSlotSession":null,"slotsInCycle":0,"stageStreak":0,"pairDone":false,"wordDone":false,"transferLastDate":null,"speedCheckDueOn":null,"parentFlagRaised":false,"printHabitCycleStarted":false,"lastAttemptId":null}""";
        Assert.Equal(handwritten, json);
        Assert.Equal(stage, RepairStateCodec.Deserialize(handwritten).Stage);
    }

    [Fact]
    public void Unknown_version_or_code_or_broken_record_is_a_clear_error()
    {
        string good = RepairStateCodec.Serialize(RepairState.Initial);
        var v = Assert.Throws<RepairStateFormatException>(() => RepairStateCodec.Deserialize(good.Replace("\"v\":1", "\"v\":2", StringComparison.Ordinal)));
        Assert.Contains("version 2", v.Message, StringComparison.Ordinal);
        var c = Assert.Throws<RepairStateFormatException>(() => RepairStateCodec.Deserialize(good.Replace("idle", "paused", StringComparison.Ordinal)));
        Assert.Contains("paused", c.Message, StringComparison.Ordinal);
        Assert.Throws<RepairStateFormatException>(() => RepairStateCodec.Deserialize("{"));
        Assert.Throws<RepairStateFormatException>(() => RepairStateCodec.Deserialize("[]"));
        Assert.Throws<RepairStateFormatException>(() => RepairStateCodec.Deserialize(good.Replace("\"cycles\":0,", string.Empty, StringComparison.Ordinal)));
        Assert.Throws<RepairStateFormatException>(() => RepairStateCodec.Deserialize(good.Replace("\"cycles\":0", "\"cycles\":\"x\"", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("\"cycles\":0", "\"cycles\":-1")]
    [InlineData("\"slotsInCycle\":0", "\"slotsInCycle\":-2")]
    [InlineData("\"stageStreak\":0", "\"stageStreak\":-3")]
    public void Negative_counters_are_a_format_error(string from, string to)
    {
        string good = RepairStateCodec.Serialize(RepairState.Initial);
        var ex = Assert.Throws<RepairStateFormatException>(() => RepairStateCodec.Deserialize(good.Replace(from, to, StringComparison.Ordinal)));
        Assert.Contains("negative", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Serialize_with_an_uninitialised_session_list_writes_an_empty_list()
    {
        RepairState state = RepairState.Initial with { ProcessErrorSessions = default };
        string json = RepairStateCodec.Serialize(state);
        Assert.Contains("\"processErrorSessions\":[]", json, StringComparison.Ordinal);
        Assert.Equal(RepairState.Initial, RepairStateCodec.Deserialize(json));
    }
}
