using PenForLang.Core;

namespace PenForLang.Learner;

/// <summary>Состояние элемента: статус, опора и граница истории статуса (колонки <c>item_state</c> и V0002); перенесено из <c>Application.Storage</c>, чтобы чистые правила <see cref="KnowledgeRules"/> не зависели от портов.</summary>
public sealed record ItemProgress
{
    /// <summary>Элемент.</summary>
    public required ItemId Item { get; init; }

    /// <summary>Статус мастерства.</summary>
    public required MasteryStatus Status { get; init; }

    /// <summary>Состояние опоры.</summary>
    public required SupportState Support { get; init; }

    /// <summary>Дата первой встречи.</summary>
    public DateOnly? FirstEncounterOn { get; init; }

    /// <summary>Дата последнего показа.</summary>
    public DateOnly? LastSeen { get; init; }

    /// <summary>Когда статус менялся последний раз.</summary>
    public DateTimeOffset? StatusChangedAt { get; init; }

    /// <summary>Демонстрация показана.</summary>
    public bool DemoShown { get; init; }

    /// <summary>Копия выполнена.</summary>
    public bool CopyDone { get; init; }

    /// <summary>Граница истории статуса (номер попытки).</summary>
    public long? HistoryCutoffId { get; init; }

    /// <summary>Номер последней обработанной правилами попытки.</summary>
    public long? LastProcessedAttemptId { get; init; }

    /// <summary>Номер попытки, с которой статус «устойчива» держится.</summary>
    public long? StableSinceAttemptId { get; init; }

    /// <summary>Новое состояние: статус «закрыта», заданный уровень опоры.</summary>
    public static ItemProgress New(ItemId item, SupportLevel level) =>
        new() { Item = item, Status = MasteryStatus.Locked, Support = new SupportState(level) };
}
