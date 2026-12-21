using System.Collections.Immutable;

namespace PenForLang.Learner;

/// <summary>
/// Строка таблицы переходов для пары «состояние × событие».
/// Либо событие принимается (тогда <see cref="Targets"/> — возможные состояния после него, включая прежнее),
/// либо безусловно отклоняется с причиной <see cref="Refusal"/>.
/// </summary>
/// <param name="Targets">Возможные состояния после принятого события; пусто у безусловного отказа.</param>
/// <param name="Refusal">Причина безусловного отказа; <see langword="null"/>, если событие принимается.</param>
/// <param name="ConditionalRefusals">Отказы, зависящие от данных события или состояния (слишком рано, повтор, устаревшая сессия).</param>
public sealed record RepairRule(ImmutableArray<RepairStage> Targets, RepairRefusal? Refusal, ImmutableArray<RepairRefusal> ConditionalRefusals)
{
    /// <summary>Событие всегда отклоняется.</summary>
    public bool IsRefusal => Refusal is not null;
}

/// <summary>
/// Явная таблица переходов цикла исправления (ARCHITECTURE.md §4.7). Определена для каждой пары
/// «состояние × событие»: <see cref="Get"/> не бросает исключений, полноту и достижимость проверяют тесты.
/// </summary>
public static class RepairTransitionTable
{
    private static readonly ImmutableDictionary<(RepairStage, RepairEventKind), RepairRule> Rules = Build();

    /// <summary>Правило для пары.</summary>
    public static RepairRule Get(RepairStage stage, RepairEventKind kind) => Rules[(stage, kind)];

    private static ImmutableDictionary<(RepairStage, RepairEventKind), RepairRule> Build()
    {
        var map = new Dictionary<(RepairStage, RepairEventKind), RepairRule>();
        foreach (RepairStage stage in Enum.GetValues<RepairStage>())
        {
            foreach (RepairEventKind kind in Enum.GetValues<RepairEventKind>())
            {
                map[(stage, kind)] = Refuse(RepairRefusal.NotExpectedInState);
            }
        }

        void Accept(RepairStage stage, RepairEventKind kind, RepairStage[] targets, params RepairRefusal[] conditional) =>
            map[(stage, kind)] = new RepairRule([.. targets], null, [.. conditional]);

        RepairStage[] working =
        [
            RepairStage.Awareness, RepairStage.SlowControlled, RepairStage.Interleaved, RepairStage.Transfer,
        ];
        RepairStage[] inCycle = [RepairStage.Triggered, .. working, RepairStage.SpeedCheckDue];

        // Без цикла (Idle и Flagged): копим сессии с ошибкой процесса, запускаем цикл (§4.7: Idle → Triggered).
        foreach (RepairStage stage in new[] { RepairStage.Idle, RepairStage.Flagged })
        {
            Accept(stage, RepairEventKind.ProcessError, [stage, RepairStage.Triggered], RepairRefusal.DuplicateEvent);
            Accept(stage, RepairEventKind.PrintHabitFlagged, [RepairStage.Triggered], RepairRefusal.PrintHabitAlreadyUsed);
        }

        // Цикл уже идёт: повторный запуск не нужен.
        foreach (RepairStage stage in inCycle)
        {
            map[(stage, RepairEventKind.ProcessError)] = Refuse(RepairRefusal.AlreadyInCycle);
            map[(stage, RepairEventKind.PrintHabitFlagged)] = Refuse(RepairRefusal.AlreadyInCycle);
        }

        // ProcessCorrect ничего не меняет нигде.
        foreach (RepairStage stage in Enum.GetValues<RepairStage>())
        {
            Accept(stage, RepairEventKind.ProcessCorrect, [stage]);
        }

        // Слот: Triggered → Awareness; в рабочих состояниях — остаёмся или цикл засчитан безуспешным (лимит слотов).
        Accept(
            RepairStage.Triggered,
            RepairEventKind.RepairSlotOpened,
            [RepairStage.Awareness],
            RepairRefusal.TooEarly,
            RepairRefusal.DuplicateEvent,
            RepairRefusal.StaleSession);
        foreach (RepairStage stage in working)
        {
            Accept(
                stage,
                RepairEventKind.RepairSlotOpened,
                [stage, RepairStage.Triggered, RepairStage.Flagged],
                RepairRefusal.DuplicateEvent,
                RepairRefusal.StaleSession);
        }

        Accept(RepairStage.Awareness, RepairEventKind.AwarenessCompleted, [RepairStage.SlowControlled], RepairRefusal.StaleSession);
        Accept(RepairStage.SlowControlled, RepairEventKind.SlowAttempt, [RepairStage.SlowControlled, RepairStage.Interleaved], RepairRefusal.InvalidAttemptId, RepairRefusal.DuplicateEvent, RepairRefusal.StaleSession);
        Accept(RepairStage.Interleaved, RepairEventKind.InterleavedAttempt, [RepairStage.Interleaved, RepairStage.Transfer], RepairRefusal.InvalidAttemptId, RepairRefusal.DuplicateEvent, RepairRefusal.StaleSession);
        foreach (RepairEventKind kind in new[] { RepairEventKind.TransferPairAttempt, RepairEventKind.TransferWordAttempt })
        {
            Accept(RepairStage.Transfer, kind, [RepairStage.Transfer, RepairStage.SpeedCheckDue], RepairRefusal.InvalidAttemptId, RepairRefusal.DuplicateEvent, RepairRefusal.StaleSession);
        }

        Accept(
            RepairStage.SpeedCheckDue,
            RepairEventKind.SpeedCheck,
            [RepairStage.Idle, RepairStage.Triggered, RepairStage.Flagged],
            RepairRefusal.TooEarly,
            RepairRefusal.InvalidAttemptId,
            RepairRefusal.DuplicateEvent,
            RepairRefusal.StaleSession);

        // Снятие флага: из Flagged — в Idle; в цикле — состояние то же, признак снят; в Idle снимать нечего.
        Accept(RepairStage.Flagged, RepairEventKind.FlagCleared, [RepairStage.Idle]);
        foreach (RepairStage stage in inCycle)
        {
            Accept(stage, RepairEventKind.FlagCleared, [stage], RepairRefusal.NotFlagged);
        }

        map[(RepairStage.Idle, RepairEventKind.FlagCleared)] = Refuse(RepairRefusal.NotFlagged);
        return map.ToImmutableDictionary();
    }

    private static RepairRule Refuse(RepairRefusal reason) => new([], reason, []);
}
