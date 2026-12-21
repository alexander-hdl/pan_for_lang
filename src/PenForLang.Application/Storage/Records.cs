using PenForLang.Core;
using PenForLang.Learner;

namespace PenForLang.Application.Storage;

/// <summary>Новый ученик (§3.5, <c>profiles</c>): только обязательные колонки; остальные — по умолчанию схемы.</summary>
/// <param name="DisplayName">Имя для показа.</param>
/// <param name="AvatarKey">Ключ аватара.</param>
/// <param name="TeachStyle">Стиль обучения (<c>cursive</c> и т. п.).</param>
/// <param name="PrintStyle">Стиль печатных букв.</param>
/// <param name="PackId">Идентификатор пакета контента.</param>
public sealed record NewProfile(string DisplayName, string AvatarKey, string TeachStyle, string PrintStyle, string PackId);

/// <summary>Ученик, прочитанный из базы.</summary>
/// <param name="Id">Номер профиля.</param>
/// <param name="DisplayName">Имя для показа.</param>
/// <param name="AvatarKey">Ключ аватара.</param>
/// <param name="TeachStyle">Стиль обучения.</param>
/// <param name="PrintStyle">Стиль печатных букв.</param>
/// <param name="PackId">Пакет контента.</param>
/// <param name="CreatedAt">Время создания.</param>
public sealed record StoredProfile(long Id, string DisplayName, string AvatarKey, string TeachStyle, string PrintStyle, string PackId, DateTimeOffset CreatedAt);

/// <summary>Новое занятие (§3.5, <c>sessions</c>). Поля планировщика заполняет вызывающий.</summary>
/// <param name="Kind">Вид занятия.</param>
/// <param name="LocalDate">Локальная дата.</param>
/// <param name="PlannerVersion">Версия планировщика.</param>
/// <param name="ConfigHash">Хэш конфигурации.</param>
/// <param name="Seed">Зерно детерминированного выбора.</param>
/// <param name="PlanJson">План занятия в JSON.</param>
public sealed record NewSession(string Kind, DateOnly LocalDate, string PlannerVersion, string ConfigHash, long Seed, string PlanJson);

/// <summary>Занятие, прочитанное из базы.</summary>
/// <param name="Id">Номер занятия.</param>
/// <param name="ProfileId">Профиль.</param>
/// <param name="Kind">Вид занятия.</param>
/// <param name="LocalDate">Локальная дата.</param>
/// <param name="StartedAt">Начало.</param>
/// <param name="EndedAt">Конец; <c>null</c> — занятие не закрыто.</param>
/// <param name="EndReason">Причина окончания; <c>null</c> — не закрыто.</param>
public sealed record StoredSession(long Id, long ProfileId, string Kind, DateOnly LocalDate, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, string? EndReason);

/// <summary>Попытка к записи: факты (как их строит <c>AttemptFactsBuilder</c>) и добавки для статусов.</summary>
/// <param name="Facts">Факты попытки.</param>
/// <param name="Extras">Поля, нужные правилам статусов.</param>
public sealed record StoredAttemptRecord(AttemptFacts Facts, AttemptStatusExtras Extras);

/// <summary>Попытка, прочитанная из базы. <see cref="Id"/> присвоен базой и служит <c>StatusAttempt.Id</c>.</summary>
/// <param name="Id">Номер попытки.</param>
/// <param name="ProfileId">Профиль.</param>
/// <param name="SessionId">Занятие; <c>null</c>, если занятие удалено.</param>
/// <param name="StartedAt">Время записи.</param>
/// <param name="Record">Факты и добавки.</param>
public sealed record StoredAttempt(long Id, long ProfileId, long? SessionId, DateTimeOffset StartedAt, StoredAttemptRecord Record)
{
    /// <summary>Попытка в виде входа правил статусов.</summary>
    public StatusAttempt ToStatusAttempt() => new()
    {
        Id = Id,
        Date = Record.Facts.LocalDate,
        Session = SessionId,
        HeadReviewIntervalDays = Record.Extras.HeadReviewIntervalDays,
        Level = Record.Facts.Level,
        Mode = Record.Extras.Mode,
        Outcome = Record.Facts.Outcome,
        Form = Record.Extras.Form,
        Stop = Record.Extras.Stop,
        CrossAlphabetSubstitution = Record.Extras.CrossAlphabetSubstitution,
        ProcessOk = Record.Facts.ProcessOk,
        Context = Record.Facts.LetterContext,
        PhraseStart = Record.Extras.PhraseStart,
        Pair = Record.Extras.Pair,
        AllGraphemesCorrect = Record.Extras.AllGraphemesCorrect,
        ExtraLifts = Record.Extras.ExtraLifts,
        Confidence = Record.Facts.Confidence,
        MeasurementOnly = Record.Facts.MeasurementOnly,
    };
}

/// <summary>Состояние элемента: статус, опора и граница истории статуса (колонки <c>item_state</c> и V0002).</summary>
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
