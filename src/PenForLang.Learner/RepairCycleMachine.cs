using System.Collections.Immutable;
using PenForLang.Core.Config;

namespace PenForLang.Learner;

/// <summary>
/// Автомат цикла исправления закреплённой ошибки процесса (М §4.5; ARCHITECTURE.md §4.7, A23): чистая функция
/// «состояние + событие → новое состояние + действия». Ни часов, ни хранения, ни UI: даты и номера занятий приходят в событиях.
/// Допустимость пары «состояние × событие» задаёт <see cref="RepairTransitionTable"/>.
/// </summary>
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

        return ev.Kind switch
        {
            RepairEventKind.ProcessError => OnProcessError(state, ev),
            RepairEventKind.ProcessCorrect => Accept(state with { ProcessErrorSessions = [] }),
            RepairEventKind.PrintHabitFlagged => Trigger(state, ev.SessionNumber),
            RepairEventKind.RepairSlotOpened => OnSlotOpened(state, ev),
            RepairEventKind.AwarenessCompleted => Accept(state with { Stage = RepairStage.SlowControlled, StageStreak = 0 }),
            RepairEventKind.SlowAttempt => OnSlow(state, ev),
            RepairEventKind.InterleavedAttempt => OnInterleaved(state, ev),
            RepairEventKind.TransferPairAttempt => OnTransfer(state, ev, pair: true),
            RepairEventKind.TransferWordAttempt => OnTransfer(state, ev, pair: false),
            RepairEventKind.SpeedCheck => OnSpeedCheck(state, ev),
            RepairEventKind.FlagCleared => Accept(RepairState.Initial, new RepairAction(RepairActionKind.ClearParentFlag)),
            _ => throw new ArgumentOutOfRangeException(nameof(ev), ev.Kind, "Unknown repair event kind."),
        };
    }

    private RepairStep OnProcessError(RepairState state, RepairEvent ev)
    {
        if (state.ProcessErrorSessions.Contains(ev.SessionNumber))
        {
            return Refuse(state, RepairRefusal.DuplicateEvent);
        }

        ImmutableArray<int> sessions = state.ProcessErrorSessions.Add(ev.SessionNumber);
        return sessions.Length >= _config.TriggerSessions
            ? Trigger(state, ev.SessionNumber)
            : Accept(state with { ProcessErrorSessions = sessions });
    }

    private static RepairStep Trigger(RepairState state, int session) =>
        Accept(
            state with { Stage = RepairStage.Triggered, ProcessErrorSessions = [], TriggeredInSession = session },
            new RepairAction(RepairActionKind.ScheduleRepairSlot));

    private static RepairStep OnSlotOpened(RepairState state, RepairEvent ev) =>
        state.TriggeredInSession is { } triggered && ev.SessionNumber <= triggered
            ? Refuse(state, RepairRefusal.TooEarly) // слот — «следующая сессия», не та же
            : Accept(state with { Stage = RepairStage.Awareness });

    private RepairStep OnSlow(RepairState state, RepairEvent ev)
    {
        int streak = ev.Correct ? state.StageStreak + 1 : 0;
        return streak >= _config.SlowCorrectInRow
            ? Accept(state with { Stage = RepairStage.Interleaved, StageStreak = 0 })
            : Accept(state with { StageStreak = streak });
    }

    private static RepairStep OnInterleaved(RepairState state, RepairEvent ev) =>
        ev.Correct
            ? Accept(state with { Stage = RepairStage.Transfer, PairDone = false, WordDone = false })
            : Accept(state);

    private RepairStep OnTransfer(RepairState state, RepairEvent ev, bool pair)
    {
        // Неверная попытка уже набранное не отнимает (выбор T1.22, см. отчёт).
        bool pairDone = state.PairDone || (pair && ev.Correct);
        bool wordDone = state.WordDone || (!pair && ev.Correct);
        if (!(pairDone && wordDone))
        {
            return Accept(state with { PairDone = pairDone, WordDone = wordDone });
        }

        DateOnly due = ev.Date.AddDays(_config.SpeedCheckAfterDays);
        return Accept(
            state with { Stage = RepairStage.SpeedCheckDue, PairDone = false, WordDone = false, SpeedCheckDueOn = due },
            new RepairAction(RepairActionKind.ScheduleSpeedCheck, due));
    }

    private RepairStep OnSpeedCheck(RepairState state, RepairEvent ev)
    {
        if (state.SpeedCheckDueOn is { } due && ev.Date < due)
        {
            return Refuse(state, RepairRefusal.TooEarly);
        }

        if (ev.Correct)
        {
            // Успех закрывает цикл и обнуляет счётчик безуспешных циклов.
            return Accept(RepairState.Initial);
        }

        int cycles = state.Cycles + 1;
        if (cycles >= _config.FlagAfterCycles)
        {
            return Accept(
                RepairState.Initial with { Stage = RepairStage.Flagged, Cycles = cycles },
                new RepairAction(RepairActionKind.RaiseParentFlag, Cycles: cycles));
        }

        // Цикл повторяется: Triggered, слот — в сессии позже текущей.
        return Accept(
            RepairState.Initial with { Stage = RepairStage.Triggered, Cycles = cycles, TriggeredInSession = ev.SessionNumber },
            new RepairAction(RepairActionKind.ScheduleRepairSlot));
    }

    private static RepairStep Accept(RepairState state, params RepairAction[] actions) =>
        new(state, actions.Length == 0 ? NoActions : [.. actions], null);

    private static RepairStep Refuse(RepairState state, RepairRefusal reason) => new(state, NoActions, reason);
}
