using PenForLang.Application.Storage;
using PenForLang.Learner;

namespace PenForLang.Application.Knowledge;

/// <summary>Что случилось с одним фактом попытки: номер записи и состояния до и после.</summary>
/// <param name="Facts">Факт, как он пришёл.</param>
/// <param name="AttemptId">Номер попытки в журнале.</param>
/// <param name="ItemBefore">Состояние элемента до факта; <c>null</c>, если элемент новый или факт его не касается.</param>
/// <param name="ItemAfter">Состояние элемента после факта; <c>null</c>, если факт состояния не менял (пробная попытка, пассивная карточка).</param>
/// <param name="CardBefore">Карточка до факта; <c>null</c>, если её не было.</param>
/// <param name="CardAfter">Карточка после факта; <c>null</c>, если карточки нет (пробная попытка, пассивная карточка).</param>
/// <param name="Requeue">Повторить в этом занятии через указанное число заданий; <c>null</c> — не нужно.</param>
/// <param name="Support">Решение по опоре; <c>null</c>, если опору не пересчитывали (не буква или пробная попытка).</param>
public sealed record FactUpdate(
    AttemptFacts Facts,
    long AttemptId,
    ItemProgress? ItemBefore,
    ItemProgress? ItemAfter,
    CardState? CardBefore,
    CardState? CardAfter,
    RequeueWindow? Requeue,
    SupportDecision? Support)
{
    /// <summary>Статус до факта (<see cref="MasteryStatus.Locked"/>, если элемента не было).</summary>
    public MasteryStatus StatusBefore => ItemBefore?.Status ?? MasteryStatus.Locked;

    /// <summary>Статус после факта (прежний, если состояние не менялось).</summary>
    public MasteryStatus StatusAfter => ItemAfter?.Status ?? StatusBefore;

    /// <summary>Статус изменился.</summary>
    public bool StatusChanged => StatusAfter != StatusBefore;

    /// <summary>Коробка карточки до факта; <c>null</c>, если карточки не было.</summary>
    public int? BoxBefore => CardBefore?.Box;

    /// <summary>Коробка карточки после факта; <c>null</c>, если карточки нет.</summary>
    public int? BoxAfter => CardAfter?.Box;
}

/// <summary>Итог <see cref="KnowledgeUpdater.ApplyFacts"/>: изменения по каждому факту, по порядку фактов.</summary>
/// <param name="Facts">Изменения по фактам.</param>
/// <param name="StepsDownThisSession">Сколько ступеней опоры снято за занятие с учётом этого вызова.</param>
public sealed record KnowledgeUpdate(IReadOnlyList<FactUpdate> Facts, int StepsDownThisSession);
