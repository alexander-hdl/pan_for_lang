using PenForLang.Core;

namespace PenForLang.Learner;

/// <summary>
/// Попытка по элементу в том виде, в котором её видят правила статусов (одна запись <c>attempts[]</c> элемента, М §8.1).
/// Собирает вызывающий (оркестрация T1.19/KnowledgeUpdater из <c>AttemptFacts</c> и оценки формы); правила только читают.
/// </summary>
public sealed record StatusAttempt
{
    /// <summary>Порядковый номер: возрастает по времени, уникален в пределах элемента.</summary>
    public required long Id { get; init; }

    /// <summary>Локальная дата попытки.</summary>
    public required DateOnly Date { get; init; }

    /// <summary>
    /// Номер занятия (<c>session_id</c> журнала сессий): по нему считаются «подряд в одной сессии» и «спринтов подряд» (М §8.2).
    /// <see langword="null"/> — попытка вне занятия (например, бумага); в «подряд» и в счёт спринтов не идёт.
    /// Занятие через полночь даёт две даты при одном номере: для «разных дней» это два дня (решение по умолчанию).
    /// </summary>
    public long? Session { get; init; }

    /// <summary>
    /// Сколько дней прошло с предыдущего повторения головной карточки по сроку на момент этой попытки (М §8.2, «устойчива»).
    /// Вызывающий берёт его при записи попытки: <c>дата попытки − дата предыдущего повторения по сроку</c>
    /// (<c>Leitner.Apply</c> видит, что карточка была готова: <c>DueOn ≤ дата</c>).
    /// <see langword="null"/> — попытка не была повторением по сроку (неявная, внеочередная, срок не наступил).
    /// </summary>
    public int? HeadReviewIntervalDays { get; init; }

    /// <summary>Уровень опоры.</summary>
    public required SupportLevel Level { get; init; }

    /// <summary>Режим: по нему различаются память, диктант, спринт, копия и обводка.</summary>
    public required AttemptMode Mode { get; init; }

    /// <summary>Исход попытки (М §8.3).</summary>
    public required AttemptOutcome Outcome { get; init; }

    /// <summary>Оценка формы (<c>form</c>, 0–1); <see langword="null"/> — не оценивалась и порогом формы не засчитывается.</summary>
    public double? Form { get; init; }

    /// <summary>Стоп-ошибка попытки.</summary>
    public StopErrorKind Stop { get; init; }

    /// <summary>Межалфавитная подстановка (русская буква вместо латинской; М §8.2, «устойчива»).</summary>
    public bool CrossAlphabetSubstitution { get; init; }

    /// <summary>Процесс верен; <see langword="null"/> — не оценивался. <see langword="false"/> — ошибка процесса.</summary>
    public bool? ProcessOk { get; init; }

    /// <summary>Контекст буквы (для заглавной: <see cref="LetterContext.Isolated"/> — «в изоляции»).</summary>
    public LetterContext? Context { get; init; }

    /// <summary>Заглавная написана в начале фразы (М §8.2, «применение в начале фразы»).</summary>
    public bool PhraseStart { get; init; }

    /// <summary>Конкретная пара соединения («e-a»); для семейства считаются разные пары.</summary>
    public string? Pair { get; init; }

    /// <summary>Слово: все графемы верны.</summary>
    public bool AllGraphemesCorrect { get; init; }

    /// <summary>Слово: отрывов пера сверх ожидаемого числа (отрицательных нет).</summary>
    public int ExtraLifts { get; init; }

    /// <summary>Уверенность оценки; <see cref="Confidence.Low"/> статус не меняет (М §4.1, В21).</summary>
    public Confidence Confidence { get; init; } = Confidence.High;

    /// <summary>Пробная попытка (спринт-измерение): статус не меняет (М R11).</summary>
    public bool MeasurementOnly { get; init; }

    /// <summary>Процессная ошибка: явная процессная стоп-ошибка или <c>ProcessOk = false</c>.</summary>
    public bool ProcessError => Stop == StopErrorKind.Process || ProcessOk == false;
}
