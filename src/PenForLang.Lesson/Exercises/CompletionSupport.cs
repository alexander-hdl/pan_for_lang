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
/// Загрузчик конфигурации (T1.17) подставляет значения; здесь литералов нет.
/// </summary>
/// <param name="TEndMin">Нижняя граница <c>T_end</c>.</param>
/// <param name="TEndMedianFactor">Множитель медианы пауз.</param>
/// <param name="TEndMax">Верхняя граница <c>T_end</c>.</param>
/// <param name="MinProgress">Минимальный прогресс для автозавершения.</param>
/// <param name="RequireRightOfEnd">Требовать «правее конца».</param>
/// <param name="AskAfter">Пауза, после которой спрашиваем «Дописал?».</param>
/// <param name="AskIfProgressBelow">Спрашивать при прогрессе ниже этого значения.</param>
public sealed record KindCompletionConfig(
    TimeSpan TEndMin,
    double TEndMedianFactor,
    TimeSpan TEndMax,
    double MinProgress,
    bool RequireRightOfEnd,
    TimeSpan AskAfter,
    double AskIfProgressBelow);

/// <summary>
/// Числа завершения попытки (FR-4).
/// TODO(T1.17): когда появится <c>ConfigSnapshot</c> в <c>Core</c>, тип заменяется его срезом <c>thresholds.json → completion</c>.
/// </summary>
/// <param name="Word">Слово и фраза.</param>
/// <param name="Letter">Изолированная буква.</param>
/// <param name="PauseStatsMinSamples">Минимум наблюдений пауз, чтобы доверять медиане.</param>
public sealed record CompletionConfig(KindCompletionConfig Word, KindCompletionConfig Letter, int PauseStatsMinSamples);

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
/// Автомат завершения одной попытки письма по событиям пера и времени (FR-4): время — только через <see cref="IClock"/>,
/// решение — чистая функция <see cref="CompletionPolicy.Decide"/>. Хост вызывает <see cref="PenDown"/>/<see cref="PenUp"/> по событиям пера
/// и <see cref="Poll"/> по тику (~50 мс); живой прогресс даёт монитор оценщика.
/// </summary>
public sealed class CompletionTracker
{
    private readonly CompletionPolicy _policy;
    private readonly IClock _clock;
    private DateTimeOffset _start;
    private DateTimeOffset? _lastPenUp;
    private bool _penDown;
    private bool _started;

    /// <summary>Создаёт автомат.</summary>
    public CompletionTracker(CompletionPolicy policy, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(clock);
        _policy = policy;
        _clock = clock;
    }

    /// <summary>Попытка завершена; <c>null</c> — идёт.</summary>
    public InkCompletion? Reason { get; private set; }

    /// <summary>Сейчас показан вопрос «Дописал?».</summary>
    public bool AskVisible { get; private set; }

    /// <summary>Число нажатий «Заново».</summary>
    public int Restarts { get; private set; }

    /// <summary>«Заново» доступна: кнопка есть, перо поднято, попытка не завершена.</summary>
    public bool CanRestart => _policy.RestartButton && !_penDown && Reason is null;

    /// <summary>Начало попытки (для таймера).</summary>
    public void Start()
    {
        _start = _clock.UtcNow;
        _started = true;
    }

    /// <summary>Перо опущено: вопрос «Дописал?» исчезает.</summary>
    public void PenDown()
    {
        EnsureStarted();
        _penDown = true;
        AskVisible = false;
    }

    /// <summary>Перо поднято: отсчёт паузы начинается заново.</summary>
    public void PenUp()
    {
        EnsureStarted();
        _penDown = false;
        _lastPenUp = _clock.UtcNow;
    }

    /// <summary>«Пишу дальше» на вопросе: вопрос скрыт, пауза отсчитывается от этого момента.</summary>
    public void KeepWriting()
    {
        AskVisible = false;
        _lastPenUp = _penDown ? null : _clock.UtcNow;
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
        _lastPenUp = null;
        AskVisible = false;
        return true;
    }

    /// <summary>«Готово» — доступна всегда, пока попытка идёт (кнопка выключается только политикой).</summary>
    public void Done() => Finish(InkCompletion.DoneButton);

    /// <summary>«Готово» в ответ на вопрос «Дописал?».</summary>
    public void ConfirmAsk() => Finish(InkCompletion.AskedConfirmed);

    /// <summary>«Не помню» (E39).</summary>
    /// <exception cref="InvalidOperationException">Политика не разрешает «Не помню».</exception>
    public void GiveUp()
    {
        if (!_policy.AllowGiveUp)
        {
            throw new InvalidOperationException("The completion policy does not allow giving up.");
        }

        Finish(InkCompletion.GiveUp);
    }

    /// <summary>Опрос по тику. После завершения возвращает <see cref="CompletionDecision.Complete"/> и не меняется.</summary>
    public CompletionDecision Poll(LiveProgress progress)
    {
        EnsureStarted();
        if (Reason is not null)
        {
            return CompletionDecision.Complete;
        }

        DateTimeOffset now = _clock.UtcNow;
        if (_policy.IsTimerExpired(now - _start))
        {
            return Finish(InkCompletion.Timer);
        }

        if (_penDown || _lastPenUp is not { } up)
        {
            return CompletionDecision.Continue; // перо опущено или ещё ничего не написано: пауза до первого штриха — не завершение
        }

        CompletionDecision decision = _policy.Decide(now - up, progress);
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

    private CompletionDecision Finish(InkCompletion reason)
    {
        Reason ??= reason;
        AskVisible = false;
        return CompletionDecision.Complete;
    }

    private void EnsureStarted()
    {
        if (!_started)
        {
            Start();
        }
    }
}
