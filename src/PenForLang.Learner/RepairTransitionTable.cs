using System.Collections.Immutable;

namespace PenForLang.Learner;

/// <summary>
/// Строка таблицы переходов для пары «состояние × событие».
/// Либо событие принимается (тогда <see cref="Targets"/> — возможные состояния после него, включая прежнее),
/// либо безусловно отклоняется с причиной <see cref="Refusal"/>.
/// </summary>
/// <param name="Targets">Возможные состояния после принятого события; пусто у безусловного отказа.</param>
/// <param name="Refusal">Причина безусловного отказа; <see langword="null"/>, если событие принимается.</param>
/// <param name="ConditionalRefusals">Отказы, зависящие от данных события (слишком рано, повтор сессии).</param>
public sealed record RepairRule(ImmutableArray<RepairStage> Targets, RepairRefusal? Refusal, ImmutableArray<RepairRefusal> ConditionalRefusals)
{
    /// <summary>Событие всегда отклоняется.</summary>
    public bool IsRefusal => Refusal is not null;
}

/// <summary>
/// Явная таблица переходов цикла исправления (ARCHITECTURE.md §4.7). Определена для каждой пары
/// «состояние × событие»: <see cref="Get"/> не бросает исключений, полноту проверяет тест.
/// </summary>
public static class RepairTransitionTable
{
    private static readonly ImmutableDictionary<(RepairStage, RepairEventKind), RepairRule> Rules = Build();

    /// <summary>Правило для пары.</summary>
    public static RepairRule Get(RepairStage stage, RepairEventKind kind) => Rules[(stage, kind)];

    private static ImmutableDictionary<(RepairStage, RepairEventKind), RepairRule> Build()
    {
        var map = new Dictionary<(RepairStage, RepairEventKind), RepairRule>();

        // По умолчанию — отказ «не ждали»; ниже перечислены принимаемые пары и особые отказы.
        foreach (RepairStage stage in Enum.GetValues<RepairStage>())
        {
            foreach (RepairEventKind kind in Enum.GetValues<RepairEventKind>())
            {
                map[(stage, kind)] = Refuse(RepairRefusal.NotExpectedInState);
            }
        }

        void Accept(RepairStage stage, RepairEventKind kind, RepairStage[] targets, params RepairRefusal[] conditional) =>
            map[(stage, kind)] = new RepairRule([.. targets], null, [.. conditional]);

        // Idle: запуск цикла (§4.7: Idle → Triggered).
        Accept(RepairStage.Idle, RepairEventKind.ProcessError, [RepairStage.Idle, RepairStage.Triggered], RepairRefusal.DuplicateEvent);
        Accept(RepairStage.Idle, RepairEventKind.ProcessCorrect, [RepairStage.Idle]);
        Accept(RepairStage.Idle, RepairEventKind.PrintHabitFlagged, [RepairStage.Triggered]);

        // Цикл уже идёт: повторный запуск не нужен.
        foreach (RepairStage stage in new[]
        {
            RepairStage.Triggered, RepairStage.Awareness, RepairStage.SlowControlled,
            RepairStage.Interleaved, RepairStage.Transfer, RepairStage.SpeedCheckDue,
        })
        {
            map[(stage, RepairEventKind.ProcessError)] = Refuse(RepairRefusal.AlreadyInCycle);
            map[(stage, RepairEventKind.PrintHabitFlagged)] = Refuse(RepairRefusal.AlreadyInCycle);
        }

        // Флаг поставлен: ждём родителя.
        foreach (RepairEventKind kind in new[] { RepairEventKind.ProcessError, RepairEventKind.PrintHabitFlagged })
        {
            map[(RepairStage.Flagged, kind)] = Refuse(RepairRefusal.AwaitingParent);
        }

        Accept(RepairStage.Triggered, RepairEventKind.RepairSlotOpened, [RepairStage.Awareness], RepairRefusal.TooEarly);
        Accept(RepairStage.Awareness, RepairEventKind.AwarenessCompleted, [RepairStage.SlowControlled]);
        Accept(RepairStage.SlowControlled, RepairEventKind.SlowAttempt, [RepairStage.SlowControlled, RepairStage.Interleaved]);
        Accept(RepairStage.Interleaved, RepairEventKind.InterleavedAttempt, [RepairStage.Interleaved, RepairStage.Transfer]);
        Accept(RepairStage.Transfer, RepairEventKind.TransferPairAttempt, [RepairStage.Transfer, RepairStage.SpeedCheckDue]);
        Accept(RepairStage.Transfer, RepairEventKind.TransferWordAttempt, [RepairStage.Transfer, RepairStage.SpeedCheckDue]);
        Accept(
            RepairStage.SpeedCheckDue,
            RepairEventKind.SpeedCheck,
            [RepairStage.Idle, RepairStage.Triggered, RepairStage.Flagged],
            RepairRefusal.TooEarly);
        Accept(RepairStage.Flagged, RepairEventKind.FlagCleared, [RepairStage.Idle]);

        // Снимать флаг, которого нет, нельзя.
        foreach (RepairStage stage in Enum.GetValues<RepairStage>())
        {
            if (stage != RepairStage.Flagged)
            {
                map[(stage, RepairEventKind.FlagCleared)] = Refuse(RepairRefusal.NotFlagged);
            }
        }

        return map.ToImmutableDictionary();
    }

    private static RepairRule Refuse(RepairRefusal reason) => new([], reason, []);
}
