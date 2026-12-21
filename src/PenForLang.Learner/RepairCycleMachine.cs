using System.Collections.Immutable;
using PenForLang.Core.Config;

namespace PenForLang.Learner;

/// <summary>
/// Автомат цикла исправления закреплённой ошибки процесса (М §4.5; ARCHITECTURE.md §4.7, A23): чистая функция
/// «состояние + событие → новое состояние + действия». Ни часов, ни хранения, ни UI: даты, номера занятий и
/// идентификаторы попыток приходят в событиях. Допустимость пары «состояние × событие» задаёт <see cref="RepairTransitionTable"/>.
/// </summary>
/// <remarks>
/// Решения оркестратора, вопрос методисту открыт: флаг родителю не останавливает работу (<see cref="RepairStage.Flagged"/>);
/// лимит слотов на цикл (<see cref="RepairCycleConfig.MaxSlotsPerCycle"/>) засчитывает цикл безуспешным;
/// цикл по флагу «печатная привычка» запускается один раз; неверная попытка в переносе не отнимает засчитанное.
/// </remarks>
public sealed class RepairCycleMachine
{
    private static readonly ImmutableArray<RepairAction> NoActions = [];
    private readonly RepairCycleConfig _config;

    /// <summary>Создаёт автомат с заданными числами.</summary>
    public RepairCycleMachine(RepairCycleConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        _config = config;
    }

    /// <summary>Автомат с числами из снимка.</summary>
    /// <exception cref="ConfigException">Нет ключа или неверное значение.</exception>
    public static RepairCycleMachine FromSnapshot(ConfigSnapshot snapshot) => new(RepairCycleConfig.FromSnapshot(snapshot));

    /// <summary>Применяет событие. Отклонённое событие возвращает прежнее состояние и причину отказа.</summary>
    public RepairStep Apply(RepairState state, RepairEvent ev)
    {
        ArgumentNullException.ThrowIfNull(state);
        RepairRule rule = RepairTransitionTable.Get(state.Stage, ev.Kind);
        if (rule.Refusal is { } reason)
        {
            return Refuse(state, reason);
        }

        if (RepairEvent.IsAttempt(ev.Kind) && ev.AttemptId <= 0)
        {
            return Refuse(state, RepairRefusal.InvalidAttemptId);
        }

        // Повторная доставка попытки: идентификатор не больше последнего обработанного.
        if (RepairEvent.IsAttempt(ev.Kind) && state.LastAttemptId is { } last && ev.AttemptId <= last)
        {
            return Refuse(state, RepairRefusal.DuplicateEvent);
        }

        // Этапы цикла не принимают события из более ранней сессии, чем уже обработанная.
        bool stageEvent = ev.Kind is RepairEventKind.AwarenessCompleted || RepairEvent.IsAttempt(ev.Kind);
        if (stageEvent && state.LastSession is { } lastSession && ev.SessionNumber < lastSession)
        {
            return Refuse(state, RepairRefusal.StaleSession);
        }

        return ev.Kind switch
        {
            RepairEventKind.ProcessError => OnProcessError(state, ev),
            RepairEventKind.ProcessCorrect => Accept(state),
            RepairEventKind.PrintHabitFlagged => state.PrintHabitCycleStarted
                ? Refuse(state, RepairRefusal.PrintHabitAlreadyUsed)
                : Trigger(state with { PrintHabitCycleStarted = true }, ev.SessionNumber),
            RepairEventKind.RepairSlotOpened => OnSlotOpened(state, ev),
            RepairEventKind.AwarenessCompleted => Accept(Seen(state, ev.SessionNumber) with { Stage = RepairStage.SlowControlled, StageStreak = 0 }),
            RepairEventKind.SlowAttempt => OnSlow(state, ev),
            RepairEventKind.InterleavedAttempt => OnInterleaved(state, ev),
            RepairEventKind.TransferPairAttempt => OnTransfer(state, ev, pair: true),
            RepairEventKind.TransferWordAttempt => OnTransfer(state, ev, pair: false),
            RepairEventKind.SpeedCheck => OnSpeedCheck(state, ev),
            RepairEventKind.FlagCleared => OnFlagCleared(state),
            _ => throw new ArgumentOutOfRangeException(nameof(ev), ev.Kind, "Unknown repair event kind."),
        };
    }

    // Запоминает сессию и идентификатор попытки.
    private static RepairState Seen(RepairState state, int session, long? attemptId = null) =>
        state with
        {
            LastSession = Max(state.LastSession, session),
            LastAttemptId = attemptId ?? state.LastAttemptId,
        };

    private static int Max(int? current, int value) => current is { } c && c > value ? c : value;

    private RepairStep OnProcessError(RepairState state, RepairEvent ev)
    {
        // После конца цикла ошибки из этой же или более ранней сессии — повторная доставка старого. До первого цикла (LastSession == null)
        // ошибки могут прийти не по порядку и принимаются.
        if (state.LastSession is { } lastSession && ev.SessionNumber <= lastSession)
        {
            return Refuse(state, RepairRefusal.StaleSession);
        }

        if (state.ProcessErrorSessions.Contains(ev.SessionNumber))
        {
            return Refuse(state, RepairRefusal.DuplicateEvent);
        }

        ImmutableArray<int> sessions = state.ProcessErrorSessions.Add(ev.SessionNumber);
        return sessions.Length >= _config.TriggerSessions
            ? Trigger(state, sessions.Max()) // наибольшая из пришедших, не последняя
            : Accept(state with { ProcessErrorSessions = sessions });
    }

    // Запуск цикла из Idle/Flagged; флаг родителя, если он поднят, остаётся.
    private static RepairStep Trigger(RepairState state, int session) =>
        Accept(
            ClearCycleFields(state) with
            {
                Stage = RepairStage.Triggered,
                TriggeredInSession = Max(state.TriggeredInSession, session),
                LastSession = Max(state.LastSession, session),
            },
            new RepairAction(RepairActionKind.ScheduleRepairSlot));

    private static RepairState ClearCycleFields(RepairState state) =>
        state with
        {
            ProcessErrorSessions = [],
            SlotsInCycle = 0,
            StageStreak = 0,
            PairDone = false,
            WordDone = false,
            TransferLastDate = null,
            SpeedCheckDueOn = null,
        };

    private RepairStep OnSlotOpened(RepairState state, RepairEvent ev)
    {
        if (state.LastSession is { } seen && ev.SessionNumber < seen)
        {
            return Refuse(state, RepairRefusal.StaleSession);
        }

        if (state.LastSlotSession is { } slot && ev.SessionNumber <= slot)
        {
            return Refuse(state, RepairRefusal.DuplicateEvent);
        }

        if (state.TriggeredInSession is { } triggered && ev.SessionNumber <= triggered)
        {
            return Refuse(state, RepairRefusal.TooEarly); // слот — «следующая сессия», не та же
        }

        int slots = state.SlotsInCycle + 1;
        RepairState next = Seen(state, ev.SessionNumber) with { LastSlotSession = ev.SessionNumber };
        if (slots > _config.MaxSlotsPerCycle)
        {
            return FailCycle(next, ev.SessionNumber);
        }

        return Accept(next with
        {
            SlotsInCycle = slots,
            Stage = state.Stage == RepairStage.Triggered ? RepairStage.Awareness : state.Stage,
        });
    }

    private RepairStep OnSlow(RepairState state, RepairEvent ev)
    {
        int streak = ev.Correct ? state.StageStreak + 1 : 0;
        RepairState seen = Seen(state, ev.SessionNumber, ev.AttemptId);
        return streak >= _config.SlowCorrectInRow
            ? Accept(seen with { Stage = RepairStage.Interleaved, StageStreak = 0 })
            : Accept(seen with { StageStreak = streak });
    }

    private static RepairStep OnInterleaved(RepairState state, RepairEvent ev)
    {
        RepairState seen = Seen(state, ev.SessionNumber, ev.AttemptId);
        return ev.Correct
            ? Accept(seen with { Stage = RepairStage.Transfer, PairDone = false, WordDone = false, TransferLastDate = null })
            : Accept(seen);
    }

    private RepairStep OnTransfer(RepairState state, RepairEvent ev, bool pair)
    {
        // Неверная попытка уже засчитанное не отнимает (решение оркестратора, вопрос методисту открыт).
        bool pairDone = state.PairDone || (pair && ev.Correct);
        bool wordDone = state.WordDone || (!pair && ev.Correct);
        DateOnly lastDate = state.TransferLastDate is { } d && d > ev.Date ? d : ev.Date;
        RepairState seen = Seen(state, ev.SessionNumber, ev.AttemptId) with { PairDone = pairDone, WordDone = wordDone, TransferLastDate = lastDate };
        if (!(pairDone && wordDone))
        {
            return Accept(seen);
        }

        // Срок проверки — от наибольшей из дат попыток переноса, даже если события пришли не по порядку.
        DateOnly due = lastDate.AddDays(_config.SpeedCheckAfterDays);
        return Accept(
            seen with { Stage = RepairStage.SpeedCheckDue, PairDone = false, WordDone = false, SpeedCheckDueOn = due },
            new RepairAction(RepairActionKind.ScheduleSpeedCheck, due));
    }

    private RepairStep OnSpeedCheck(RepairState state, RepairEvent ev)
    {
        if (state.SpeedCheckDueOn is { } due && ev.Date < due)
        {
            return Refuse(state, RepairRefusal.TooEarly);
        }

        RepairState seen = Seen(state, ev.SessionNumber, ev.AttemptId);
        if (!ev.Correct)
        {
            return FailCycle(seen, ev.SessionNumber);
        }

        // Успех обнуляет счётчик циклов, но флаг родителя не снимает.
        return Accept(ClearCycleFields(seen) with
        {
            Cycles = 0,
            Stage = seen.ParentFlagRaised ? RepairStage.Flagged : RepairStage.Idle,
        });
    }

    // Безуспешный цикл (провал проверки или лимит слотов): cycles + 1; на cycles ≥ порога — Flagged, флаг ровно один раз.
    private RepairStep FailCycle(RepairState state, int session)
    {
        int cycles = state.Cycles + 1;
        RepairState cleared = ClearCycleFields(state) with { Cycles = cycles };
        if (cycles >= _config.FlagAfterCycles)
        {
            // Флаг ровно один раз; при уже поднятом — Flagged без нового флага: ошибки копятся заново, цикл запустит только новый порог сессий.
            return state.ParentFlagRaised
                ? Accept(cleared with { Stage = RepairStage.Flagged })
                : Accept(
                    cleared with { Stage = RepairStage.Flagged, ParentFlagRaised = true },
                    new RepairAction(RepairActionKind.RaiseParentFlag, Cycles: cycles));
        }

        return Accept(
            cleared with { Stage = RepairStage.Triggered, TriggeredInSession = Max(state.TriggeredInSession, session) },
            new RepairAction(RepairActionKind.ScheduleRepairSlot));
    }

    private static RepairStep OnFlagCleared(RepairState state)
    {
        if (!state.ParentFlagRaised)
        {
            return Refuse(state, RepairRefusal.NotFlagged);
        }

        return Accept(
            state with { ParentFlagRaised = false, Cycles = 0, Stage = state.Stage == RepairStage.Flagged ? RepairStage.Idle : state.Stage },
            new RepairAction(RepairActionKind.ClearParentFlag));
    }

    private static RepairStep Accept(RepairState state, params RepairAction[] actions) =>
        new(state, actions.Length == 0 ? NoActions : [.. actions], null);

    private static RepairStep Refuse(RepairState state, RepairRefusal reason) => new(state, NoActions, reason);
}
