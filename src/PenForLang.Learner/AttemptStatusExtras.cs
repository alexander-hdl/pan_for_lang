namespace PenForLang.Learner;

/// <summary>
/// Поля <see cref="StatusAttempt"/>, которых нет в <see cref="AttemptFacts"/>: режим, форма, стоп-ошибка и прочее,
/// что нужно правилам статусов. Сценарий передаёт их вместе с фактами; хранилище пишет их в ту же строку попытки.
/// </summary>
public sealed record AttemptStatusExtras
{
    /// <summary>Режим попытки.</summary>
    public required AttemptMode Mode { get; init; }

    /// <summary>Оценка формы 0–1; <c>null</c> — не оценивалась.</summary>
    public double? Form { get; init; }

    /// <summary>Стоп-ошибка.</summary>
    public StopErrorKind Stop { get; init; }

    /// <summary>Подстановка буквы другого алфавита.</summary>
    public bool CrossAlphabetSubstitution { get; init; }

    /// <summary>Попытка начинает фразу.</summary>
    public bool PhraseStart { get; init; }

    /// <summary>Пара букв соединения, если попытка по паре; иначе <c>null</c>.</summary>
    public string? Pair { get; init; }

    /// <summary>Все графемы слова верны.</summary>
    public bool AllGraphemesCorrect { get; init; }

    /// <summary>Лишние отрывы пера.</summary>
    public int ExtraLifts { get; init; }

    /// <summary>Интервал головной карточки (дни) на момент попытки; <c>null</c> — неизвестен.</summary>
    public int? HeadReviewIntervalDays { get; init; }
}
