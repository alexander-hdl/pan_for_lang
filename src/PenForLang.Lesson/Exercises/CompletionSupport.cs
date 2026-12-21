using PenForLang.Core;
using PenForLang.Ink;

namespace PenForLang.Lesson.Exercises;

/// <summary>Решение политики завершения (ARCHITECTURE.md §5.3, §7.6).</summary>
public enum CompletionDecision
{
    /// <summary>Попытка продолжается.</summary>
    Continue,

    /// <summary>Попытка завершена автоматически.</summary>
    Complete,

    /// <summary>Мягкий вопрос «Дописал?» с кнопками «Готово» и «Пишу дальше»; попытка не обрывается.</summary>
    Ask,
}

/// <summary>Живой прогресс письма по эталону (ARCHITECTURE.md §6.5): доля и «правее конца».</summary>
/// <param name="Fraction">Прогресс open-end-выравнивания, максимум по цели и гипотезам другой длины (0–1).</param>
/// <param name="RightOfEnd">Последнее касание правее предполагаемого конца слова.</param>
public readonly record struct LiveProgress(double Fraction, bool RightOfEnd);

/// <summary>
/// Числа завершения одного вида (<c>thresholds.json → completion.word|letter</c>, ARCHITECTURE.md §3.6).
/// Адаптер конфигурации (T1.18) подставляет значения; здесь литералов нет.
/// </summary>
/// <param name="TEndMin">Нижняя граница <c>T_end</c>.</param>
/// <param name="TEndMedianFactor">Множитель медианы пауз.</param>
/// <param name="TEndMax">Верхняя граница <c>T_end</c>.</param>
/// <param name="MinProgress">Минимальный прогресс для автозавершения.</param>
/// <param name="RequireRightOfEnd">Требовать «правее конца».</param>
/// <param name="AskAfter">Пауза, после которой спрашиваем «Дописал?».</param>
public sealed record KindCompletionConfig(
    TimeSpan TEndMin,
    double TEndMedianFactor,
    TimeSpan TEndMax,
    double MinProgress,
    bool RequireRightOfEnd,
    TimeSpan AskAfter)
{
    /// <summary>Согласованность чисел проверяется при создании записи, а не посреди упражнения.</summary>
    private bool Consistent { get; } = Ensure(TEndMin, TEndMedianFactor, TEndMax, MinProgress, AskAfter);

    /// <summary>Повторная проверка для копий через <c>with</c> (конструктор у них не вызывается).</summary>
    /// <exception cref="ArgumentException">Числа несогласованы.</exception>
    public KindCompletionConfig Validate()
    {
        _ = Ensure(TEndMin, TEndMedianFactor, TEndMax, MinProgress, AskAfter);
        return this;
    }

    private static bool Ensure(TimeSpan tEndMin, double factor, TimeSpan tEndMax, double minProgress, TimeSpan askAfter)
    {
        if (tEndMin <= TimeSpan.Zero)
        {
            throw new ArgumentException($"TEndMin ({tEndMin}) must be positive.", nameof(tEndMin));
        }

        if (tEndMin > tEndMax)
        {
            throw new ArgumentException($"TEndMin ({tEndMin}) must not exceed TEndMax ({tEndMax}).", nameof(tEndMax));
        }

        if (askAfter < tEndMax)
        {
            throw new ArgumentException($"AskAfter ({askAfter}) must not be less than TEndMax ({tEndMax}): the question would precede auto-completion.", nameof(askAfter));
        }

        if (!(minProgress > 0 && minProgress <= 1))
        {
            throw new ArgumentException($"MinProgress ({minProgress}) must be in (0, 1].", nameof(minProgress));
        }

        if (!(factor > 0))
        {
            throw new ArgumentException($"TEndMedianFactor ({factor}) must be positive.", nameof(factor));
        }

        return true;
    }
}

/// <summary>
/// Числа завершения попытки (FR-4).
/// TODO(T1.18): адаптер «<c>ConfigSnapshot</c> → <see cref="CompletionConfig"/>» (срез <c>thresholds.json → completion</c>) — отдельной задачей после слияния.
/// </summary>
/// <param name="Word">Слово и фраза.</param>
/// <param name="Letter">Изолированная буква.</param>
/// <param name="PauseStatsMinSamples">Минимум наблюдений пауз, чтобы доверять медиане.</param>
public sealed record CompletionConfig(KindCompletionConfig Word, KindCompletionConfig Letter, int PauseStatsMinSamples)
{
    private bool Consistent { get; } = Ensure(Word, Letter, PauseStatsMinSamples);

    /// <summary>Повторная проверка для копий через <c>with</c>.</summary>
    /// <exception cref="ArgumentException">Числа несогласованы.</exception>
    public CompletionConfig Validate()
    {
        _ = Ensure(Word, Letter, PauseStatsMinSamples);
        Word.Validate();
        Letter.Validate();
        return this;
    }

    private static bool Ensure(KindCompletionConfig word, KindCompletionConfig letter, int minSamples)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(letter);
        if (minSamples < 1)
        {
            throw new ArgumentException($"PauseStatsMinSamples ({minSamples}) must be at least 1.", nameof(minSamples));
        }

        return true;
    }
}

/// <summary>
/// Статистика пауз ребёнка в этом виде упражнения (<c>pause_stats</c>, FR-4).
/// TODO(T1.25 → Learner): в контексте одна запись; если нужна раздельная по видам упражнений, <c>ExerciseContext.Pauses</c> станет поиском по коду.
/// </summary>
/// <param name="Samples">Число наблюдений.</param>
/// <param name="Median">Медиана пауз внутри слова; <c>null</c> — наблюдений нет.</param>
public sealed record PauseStats(int Samples, TimeSpan? Median)
{
    /// <summary>Наблюдений нет.</summary>
    public static PauseStats Empty { get; } = new(0, null);
}

/// <summary>
/// Автомат завершения одной попытки письма по событиям пера и времени (FR-4): решение — чистая функция <see cref="CompletionPolicy.Decide"/>.
/// Хост вызывает <see cref="PenDown"/>/<see cref="PenUp"/>/<see cref="PenCancel"/> по событиям пера и <see cref="Poll"/> по тику (~50 мс);
/// живой прогресс даёт монитор оценщика.
/// </summary>
/// <remarks>
/// Не потокобезопасен: все вызовы — из одного потока хоста. Время — монотонные часы <see cref="IMonotonicClock"/> (не <c>IClock</c>:
/// перевод системных часов не должен ни завершать попытку, ни растягивать паузу). События после завершения игнорируются.
/// </remarks>
public sealed class CompletionTracker
{
    private readonly CompletionPolicy _policy;
    private readonly IMonotonicClock _clock;
    private long _startTicks;
    private long? _lastPenUpTicks;
    private bool _penDown;
    private bool _started;

    /// <summary>Создаёт автомат.</summary>
    public CompletionTracker(CompletionPolicy policy, IMonotonicClock clock)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(clock);
        _policy = policy.Validate();
        _clock = clock;
    }

    /// <summary>Попытка завершена; <c>null</c> — идёт.</summary>
    public InkCompletion? Reason { get; private set; }

    /// <summary>Сейчас показан вопрос «Дописал?».</summary>
    public bool AskVisible { get; private set; }

    /// <summary>Число нажатий «Заново» (та же попытка, слот не расходуется).</summary>
    public int Restarts { get; private set; }

    /// <summary>«Заново» доступна: кнопка есть, перо поднято, попытка не завершена.</summary>
    public bool CanRestart => _policy.RestartButton && !_penDown && Reason is null;

    /// <summary>Начало попытки (для таймера); повторный вызов не сдвигает начало.</summary>
    public void Start()
    {
        if (_started)
        {
            return;
        }

        _startTicks = _clock.Ticks;
        _started = true;
    }

    /// <summary>Перо опущено: вопрос «Дописал?» исчезает.</summary>
    public void PenDown()
    {
        if (Reason is not null)
        {
            return;
        }

        Start();
        _penDown = true;
        AskVisible = false;
    }

    /// <summary>Перо поднято: отсчёт паузы начинается заново. Без предшествующего <see cref="PenDown"/> игнорируется.</summary>
    public void PenUp()
    {
        if (Reason is not null || !_penDown)
        {
            return;
        }

        _penDown = false;
        _lastPenUpTicks = _clock.Ticks;
    }

    /// <summary>Перо потеряно (потеря захвата указателя, уход с холста): для автомата то же, что <see cref="PenUp"/>.</summary>
    public void PenCancel() => PenUp();

    /// <summary>«Пишу дальше» на вопросе: вопрос скрыт, пауза отсчитывается от этого момента. Без вопроса на экране игнорируется.</summary>
    public void KeepWriting()
    {
        if (Reason is not null || !AskVisible)
        {
            return;
        }

        AskVisible = false;
        _lastPenUpTicks = _clock.Ticks;
    }

    /// <summary>«Заново»: холст очищен, пауза и вопрос сброшены, <see cref="Restarts"/> растёт; таймер попытки не перезапускается.</summary>
    /// <returns><c>false</c>, если нажатие недопустимо (<see cref="CanRestart"/>).</returns>
    public bool Restart()
    {
        if (!CanRestart)
        {
            return false;
        }

        Restarts++;
        _lastPenUpTicks = null;
        AskVisible = false;
        return true;
    }

    /// <summary>«Готово».</summary>
    /// <exception cref="InvalidOperationException">Политика не показывает «Готово» (спринт: только таймер).</exception>
    public void Done()
    {
        if (Reason is not null)
        {
            return;
        }

        if (!_policy.DoneButton)
        {
            throw new InvalidOperationException("The completion policy has no Done button.");
        }

        Finish(InkCompletion.DoneButton);
    }

    /// <summary>«Готово» в ответ на вопрос «Дописал?»; без вопроса на экране игнорируется.</summary>
    public void ConfirmAsk()
    {
        if (Reason is not null || !AskVisible)
        {
            return;
        }

        Finish(InkCompletion.AskedConfirmed);
    }

    /// <summary>«Не помню» (E39).</summary>
    /// <exception cref="InvalidOperationException">Политика не разрешает «Не помню».</exception>
    public void GiveUp()
    {
        if (Reason is not null)
        {
            return;
        }

        if (!_policy.AllowGiveUp)
        {
            throw new InvalidOperationException("The completion policy does not allow giving up.");
        }

        Finish(InkCompletion.GiveUp);
    }

    /// <summary>Опрос по тику. После завершения возвращает <see cref="CompletionDecision.Complete"/> и не меняется.</summary>
    public CompletionDecision Poll(LiveProgress progress)
    {
        Start();
        if (Reason is not null)
        {
            return CompletionDecision.Complete;
        }

        long now = _clock.Ticks;
        if (_policy.IsTimerExpired(Elapsed(_startTicks, now)))
        {
            return Finish(InkCompletion.Timer);
        }

        if (_penDown || _lastPenUpTicks is not { } up)
        {
            return CompletionDecision.Continue; // перо опущено или ещё ничего не написано: пауза до первого штриха — не завершение
        }

        CompletionDecision decision = _policy.Decide(Elapsed(up, now), progress);
        switch (decision)
        {
            case CompletionDecision.Complete:
                return Finish(InkCompletion.Pause);
            case CompletionDecision.Ask:
                AskVisible = true;
                return decision;
            default:
                AskVisible = false;
                return decision;
        }
    }

    private TimeSpan Elapsed(long fromTicks, long toTicks) =>
        TimeSpan.FromTicks(MonotonicTime.ElapsedMicroseconds(toTicks, fromTicks, _clock.Frequency) * TimeSpan.TicksPerMicrosecond);

    private CompletionDecision Finish(InkCompletion reason)
    {
        Reason ??= reason;
        AskVisible = false;
        return CompletionDecision.Complete;
    }
}
