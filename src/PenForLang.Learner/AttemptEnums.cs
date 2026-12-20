namespace PenForLang.Learner;

/// <summary>Исход попытки по карточке (<c>attempts.outcome</c>, ARCHITECTURE.md §3.5).</summary>
public enum AttemptOutcome
{
    /// <summary>Верно.</summary>
    Correct,

    /// <summary>Верно, но медленно.</summary>
    Slow,

    /// <summary>Неверно.</summary>
    Wrong,

    /// <summary>Не применимо (не оценивалось).</summary>
    NotApplicable,
}

/// <summary>Исход попытки по одной из двух осей: выбор и исполнение (METHODOLOGY.md §8.1).</summary>
public enum AxisOutcome
{
    /// <summary>Ось не зачисляется (например, ось выбора при копировании).</summary>
    NotCredited,

    /// <summary>Ось пройдена.</summary>
    Ok,

    /// <summary>Ось не пройдена.</summary>
    Failed,
}

/// <summary>
/// Контекст буквы в попытке (ARCHITECTURE.md §6.2, <c>attempts.letter_context</c>).
/// TODO(T0.9a): дублирует <c>Evaluation.LetterContext</c> V0, потому что <c>Learner</c> не ссылается на оценщик; в T0.9b свести к одному типу.
/// </summary>
public enum LetterContext
{
    /// <summary>Изолированная буква.</summary>
    Isolated,

    /// <summary>Первая буква слова.</summary>
    WordFirst,

    /// <summary>Буква внутри слова.</summary>
    WordInner,
}

/// <summary>
/// Режим попытки (ARCHITECTURE.md §6.2).
/// TODO(T0.9a): дублирует <c>EvaluationMode</c> оценщика (см. <see cref="LetterContext"/>); в T0.9b свести к одному типу.
/// </summary>
public enum AttemptMode
{
    /// <summary>Обводка.</summary>
    Trace,

    /// <summary>Копия.</summary>
    Copy,

    /// <summary>По памяти.</summary>
    Memory,

    /// <summary>Диктант.</summary>
    Dictation,

    /// <summary>Спринт.</summary>
    Sprint,

    /// <summary>Диагностика.</summary>
    Diagnostic,
}
