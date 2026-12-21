namespace PenForLang.Lesson.Exercises;

/// <summary>
/// Вид политики завершения попытки (METHODOLOGY.md FR-4).
/// TODO(T0.9a): архитектура называет только <c>CompletionKind.Letter</c> (§5.4) и функции <c>ForWord</c>/<c>ForLetter</c>;
/// набор видов — по решению оркестратора (ревью PR №13). «Не помню» — значение <c>InkCompletion.GiveUp</c> (<c>give-up</c>).
/// </summary>
public enum CompletionKind
{
    /// <summary>Буква.</summary>
    Letter,

    /// <summary>Слово.</summary>
    Word,

    /// <summary>Фраза.</summary>
    Phrase,

    /// <summary>Последовательность (спринт).</summary>
    Sequence,
}

/// <summary>
/// Политика завершения попытки (METHODOLOGY.md FR-4; ARCHITECTURE.md §5.3): «Готово», таймер или пауза T_end + прогресс + правее конца.
/// Здесь только данные; <c>ForWord</c>, <c>ForLetter</c> и <c>Decide</c> — чистые функции задачи T1.25 (тесты на логах с длинными паузами).
/// </summary>
/// <param name="Kind">Вид.</param>
/// <param name="TEnd">Пауза после поднятия пера, после которой попытка завершается.</param>
/// <param name="MinProgress">Минимальный прогресс по эталону для завершения.</param>
/// <param name="RequireRightOfEnd">Требовать, чтобы перо было правее конца эталона.</param>
/// <param name="AskAfter">Пауза, после которой спрашиваем «Готово?».</param>
/// <param name="AskIfProgressBelow">Спрашивать, если прогресс ниже этого значения.</param>
/// <param name="DoneButton">Показывать кнопку «Готово».</param>
/// <param name="RestartButton">Показывать кнопку «Заново».</param>
/// <param name="Timer">Таймер попытки; <c>null</c> — без таймера (E38 и E39: латентность пишется молча, METHODOLOGY.md D51).</param>
/// <param name="AllowGiveUp">«Не помню» (E39, v1.3).</param>
public sealed record CompletionPolicy(
    CompletionKind Kind,
    TimeSpan TEnd,
    double MinProgress,
    bool RequireRightOfEnd,
    TimeSpan AskAfter,
    double AskIfProgressBelow,
    bool DoneButton,
    bool RestartButton,
    TimeSpan? Timer,
    bool AllowGiveUp = false);
