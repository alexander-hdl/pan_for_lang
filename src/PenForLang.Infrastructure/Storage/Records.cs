using PenForLang.Core;
using PenForLang.Learner;

namespace PenForLang.Infrastructure.Storage;

/// <summary>Новый ученик (§3.5, <c>profiles</c>): только обязательные колонки; остальные — по умолчанию схемы.</summary>
internal sealed record NewProfile(string DisplayName, string AvatarKey, string TeachStyle, string PrintStyle, string PackId);

internal sealed record StoredProfile(long Id, string DisplayName, string AvatarKey, string TeachStyle, string PrintStyle, string PackId, DateTimeOffset CreatedAt);

/// <summary>Новое занятие (§3.5, <c>sessions</c>). Поля планировщика заполняет вызывающий: планировщика в 0.0.1 нет (плейсхолдеры).</summary>
internal sealed record NewSession(string Kind, DateOnly LocalDate, string PlannerVersion, string ConfigHash, long Seed, string PlanJson);

internal sealed record StoredSession(long Id, long ProfileId, string Kind, DateOnly LocalDate, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, string? EndReason);

/// <summary>Поля <see cref="StatusAttempt"/>, которых нет в <see cref="AttemptFacts"/>.</summary>
internal sealed record AttemptStatusExtras
{
    public required AttemptMode Mode { get; init; }

    public double? Form { get; init; }

    public StopErrorKind Stop { get; init; }

    public bool CrossAlphabetSubstitution { get; init; }

    public bool PhraseStart { get; init; }

    public string? Pair { get; init; }

    public bool AllGraphemesCorrect { get; init; }

    public int ExtraLifts { get; init; }

    public int? HeadReviewIntervalDays { get; init; }
}

/// <summary>Попытка к записи: факты (как их строит <c>AttemptFactsBuilder</c>) и добавки для статусов.</summary>
internal sealed record AttemptRecord(AttemptFacts Facts, AttemptStatusExtras Extras);

/// <summary>Попытка, прочитанная из базы. <see cref="Id"/> присвоен базой и служит <c>StatusAttempt.Id</c>.</summary>
internal sealed record StoredAttempt(long Id, long ProfileId, long? SessionId, DateTimeOffset StartedAt, AttemptRecord Record)
{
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
internal sealed record ItemProgress
{
    public required ItemId Item { get; init; }

    public required MasteryStatus Status { get; init; }

    public required SupportState Support { get; init; }

    public DateOnly? FirstEncounterOn { get; init; }

    public DateOnly? LastSeen { get; init; }

    public DateTimeOffset? StatusChangedAt { get; init; }

    public bool DemoShown { get; init; }

    public bool CopyDone { get; init; }

    public long? HistoryCutoffId { get; init; }

    public long? LastProcessedAttemptId { get; init; }

    public long? StableSinceAttemptId { get; init; }

    public static ItemProgress New(ItemId item, SupportLevel level) =>
        new() { Item = item, Status = MasteryStatus.Locked, Support = new SupportState(level) };
}
