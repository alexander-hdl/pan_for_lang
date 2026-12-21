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
/// <c>ForWord</c>, <c>ForLetter</c>, <c>ForSequence</c> и <c>Decide</c> — чистые функции (T1.25); решение по событиям пера и времени
/// принимает <see cref="CompletionTracker"/> (время через <c>IClock</c>).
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
    bool AllowGiveUp = false)
{
    /// <summary>
    /// Политика слова: <c>T_end = min(max(tEndMin, k · медиана), tEndMax)</c>; при малом числе наблюдений (<c>PauseStatsMinSamples</c>)
    /// или без медианы — нижняя граница (METHODOLOGY.md FR-4). Все числа приходят из <paramref name="cfg"/>.
    /// </summary>
    public static CompletionPolicy ForWord(PauseStats stats, CompletionConfig cfg)
    {
        ArgumentNullException.ThrowIfNull(stats);
        ArgumentNullException.ThrowIfNull(cfg);
        return Build(CompletionKind.Word, stats, cfg.Word, cfg.PauseStatsMinSamples);
    }

    /// <summary>Политика изолированной буквы (<c>T_end</c> по тем же правилам, числа — <c>cfg.Letter</c>).</summary>
    public static CompletionPolicy ForLetter(PauseStats stats, CompletionConfig cfg)
    {
        ArgumentNullException.ThrowIfNull(stats);
        ArgumentNullException.ThrowIfNull(cfg);
        return Build(CompletionKind.Letter, stats, cfg.Letter, cfg.PauseStatsMinSamples);
    }

    /// <summary>Политика спринта (E24, E25): завершает только таймер, пауза и вопрос «Дописал?» не действуют; «Заново» нет.</summary>
    public static CompletionPolicy ForSequence(TimeSpan timer)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timer, TimeSpan.Zero);
        return new CompletionPolicy(
            CompletionKind.Sequence, TimeSpan.MaxValue, 0, false, TimeSpan.MaxValue, 0, DoneButton: true, RestartButton: false, timer);
    }

    /// <summary>
    /// Решение по паузе после поднятия пера и живому прогрессу (чистая функция): <see cref="CompletionDecision.Complete"/>, только если
    /// одновременно пауза дольше <c>T_end</c>, прогресс ≥ <c>MinProgress</c> и (если требуется) перо правее конца; иначе
    /// <see cref="CompletionDecision.Ask"/> при паузе дольше <c>AskAfter</c>, когда автозавершение невозможно; иначе <see cref="CompletionDecision.Continue"/>.
    /// Попытка не обрывается насильно: Ask — мягкий вопрос с кнопками.
    /// </summary>
    /// <remarks>
    /// Расширение к FR-4: вопрос задаётся и тогда, когда прогресс достаточен, а перо не правее конца (в тексте FR-4 — только при прогрессе
    /// ниже порога): иначе попытка «висела» бы вечно, пока ребёнок не нажмёт «Готово».
    /// </remarks>
    /// <param name="sincePenUp">Время с момента поднятия пера; для опущенного пера вызывать не нужно (или передать ноль).</param>
    /// <param name="progress">Живой прогресс по эталону.</param>
    public CompletionDecision Decide(TimeSpan sincePenUp, LiveProgress progress)
    {
        if (Kind == CompletionKind.Sequence)
        {
            return CompletionDecision.Continue;
        }

        bool progressOk = progress.Fraction >= MinProgress && (!RequireRightOfEnd || progress.RightOfEnd);
        if (sincePenUp > TEnd && progressOk)
        {
            return CompletionDecision.Complete;
        }

        if (sincePenUp > AskAfter && (progress.Fraction < AskIfProgressBelow || !progressOk))
        {
            return CompletionDecision.Ask;
        }

        return CompletionDecision.Continue;
    }

    /// <summary>Истёк ли таймер попытки (<see cref="Timer"/> задан и прошёл).</summary>
    public bool IsTimerExpired(TimeSpan sinceStart) => Timer is { } timer && sinceStart >= timer;

    private static CompletionPolicy Build(CompletionKind kind, PauseStats stats, KindCompletionConfig cfg, int minSamples)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        TimeSpan tEnd = cfg.TEndMin;
        if (stats.Median is { } median && stats.Samples >= minSamples)
        {
            TimeSpan scaled = median * cfg.TEndMedianFactor;
            tEnd = scaled > cfg.TEndMin ? scaled : cfg.TEndMin;
        }

        if (tEnd > cfg.TEndMax)
        {
            tEnd = cfg.TEndMax;
        }

        return new CompletionPolicy(
            kind, tEnd, cfg.MinProgress, cfg.RequireRightOfEnd, cfg.AskAfter, cfg.AskIfProgressBelow,
            DoneButton: true, RestartButton: true, Timer: null);
    }
}
