using System.Collections.Immutable;
using PenForLang.Core;

namespace PenForLang.Learner;

/// <summary>Состояние опоры элемента (<c>item_state.support_level</c> и <c>memory_delay_step</c>, ARCHITECTURE.md §3.5).</summary>
/// <param name="Level">Уровень опоры.</param>
/// <param name="MemoryDelayStep">Шаг задержки «по памяти» на L1 (индекс в <c>memoryDelaysMs</c>); на других уровнях 0.</param>
public readonly record struct SupportState(SupportLevel Level, int MemoryDelayStep = 0);

/// <summary>
/// Попытка по элементу для правил опоры. В истории передаются попытки <b>с последнего изменения опоры</b> (уровня или шага задержки),
/// по порядку, последняя — в конце: серии «подряд» считаются с конца.
/// </summary>
/// <param name="ProcessOk">Процесс письма верен (P1–P6, М §7.3); <c>null</c> — не оценивался, серию прерывает.</param>
/// <param name="Form">Форма 0..1; <c>null</c> — не оценивалась, серию «верно» прерывает.</param>
/// <param name="Substitution">Подстановка буквы (L1–L2, М §7.3): возвращает ступень сразу.</param>
/// <param name="MeasurementOnly">Пробная попытка: опору не меняет (М R11), не учитывается.</param>
/// <param name="Implicit">Неявное зачисление из слова: попытки по самой карточке на этом уровне нет, не учитывается.</param>
public sealed record SupportAttempt(bool? ProcessOk, double? Form, bool Substitution = false, bool MeasurementOnly = false, bool Implicit = false);

/// <summary>Причина решения по опоре.</summary>
public enum SupportReason
{
    /// <summary>Сценарий первого знакомства: правила переходов не действуют (М §4.1, режим 1).</summary>
    NotAdaptive,

    /// <summary>Условий перехода нет.</summary>
    NoChange,

    /// <summary>Ступень снята: серия верных попыток.</summary>
    StepDown,

    /// <summary>На L1 вырос шаг задержки «по памяти».</summary>
    MemoryDelayRaised,

    /// <summary>Ступень возвращена: серия процессных ошибок.</summary>
    StepUpProcessErrors,

    /// <summary>Ступень возвращена: подстановка буквы.</summary>
    StepUpSubstitution,

    /// <summary>Нужно вниз, но за сессию уже снято допустимое число ступеней.</summary>
    SessionDownLimit,

    /// <summary>Нужно вниз, но это L0 с последним шагом задержки (опоры меньше нет).</summary>
    AtBottom,

    /// <summary>Нужно вверх, но это L4 (опоры больше нет).</summary>
    AtTop,
}

/// <summary>Решение по опоре.</summary>
/// <param name="State">Новое состояние (равно прежнему, если не менялось).</param>
/// <param name="Reason">Причина.</param>
public readonly record struct SupportDecision(SupportState State, SupportReason Reason);

/// <summary>
/// Правила опоры (М §4.1, адаптивный режим) и задержки «по памяти» — чистые функции без часов и хранения. Числа — из <see cref="SupportConfig"/>.
/// </summary>
public sealed class SupportRules
{
    private readonly SupportConfig _config;

    /// <summary>Создаёт правила с числами из конфигурации.</summary>
    public SupportRules(SupportConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        _config = config;
    }

    /// <summary>Решение по опоре элемента после очередной попытки.</summary>
    /// <param name="state">Текущее состояние опоры.</param>
    /// <param name="history">Попытки с последнего изменения опоры, последняя — в конце.</param>
    /// <param name="statusKey">Ключ статуса элемента для порога формы (<c>learning</c>, <c>mastered</c> …, <c>thresholds.formForCorrect</c>).</param>
    /// <param name="adaptive"><c>false</c> — сценарий первого знакомства: опора не меняется.</param>
    /// <param name="stepsDownThisSession">Сколько ступеней вниз уже снято у элемента в этой сессии.</param>
    /// <exception cref="ArgumentException">Неизвестный ключ статуса или шаг задержки вне диапазона.</exception>
    public SupportDecision Decide(SupportState state, ImmutableArray<SupportAttempt> history, string statusKey, bool adaptive, int stepsDownThisSession)
    {
        ArgumentNullException.ThrowIfNull(statusKey);
        if (!_config.FormForCorrect.TryGetValue(statusKey, out double threshold))
        {
            throw new ArgumentException($"Unknown status key '{statusKey}' for the form threshold.", nameof(statusKey));
        }

        if (state.MemoryDelayStep < 0 || state.MemoryDelayStep >= _config.MemoryDelaysMs.Length)
        {
            throw new ArgumentException("Memory delay step is out of range.", nameof(state));
        }

        if (!adaptive)
        {
            return new SupportDecision(state, SupportReason.NotAdaptive);
        }

        // Пробные и неявные попытки опору не двигают и серий не прерывают.
        List<SupportAttempt> counted = history.IsDefault
            ? []
            : history.Where(a => !a.MeasurementOnly && !a.Implicit).ToList();
        if (counted.Count == 0)
        {
            return new SupportDecision(state, SupportReason.NoChange);
        }

        // Вверх важнее вниз: подстановка или серия процессных ошибок.
        if (counted[^1].Substitution)
        {
            return Up(state, SupportReason.StepUpSubstitution);
        }

        if (TrailingCount(counted, a => a.ProcessOk == false) >= _config.UpAfterProcessErrorsInRow)
        {
            return Up(state, SupportReason.StepUpProcessErrors);
        }

        if (TrailingCount(counted, a => !a.Substitution && a.ProcessOk == true && a.Form >= threshold) >= _config.DownAfterCorrectInRow)
        {
            return Down(state, stepsDownThisSession);
        }

        return new SupportDecision(state, SupportReason.NoChange);
    }

    /// <summary>
    /// Задержка «по памяти» перед письмом, мс: на L1 — по шагу из <c>memoryDelaysMs</c>, на L2 («старт», М §4.1: 0–1 с) — первая задержка;
    /// на остальных уровнях эталон не скрывают после показа — <c>null</c>.
    /// </summary>
    /// <param name="level">Уровень опоры.</param>
    /// <param name="step">Шаг задержки; за пределами списка берётся последняя.</param>
    public int? MemoryDelayMs(SupportLevel level, int step = 0) => level switch
    {
        SupportLevel.L1 => _config.MemoryDelaysMs[Math.Clamp(step, 0, _config.MemoryDelaysMs.Length - 1)],
        SupportLevel.L2 => _config.MemoryDelaysMs[0],
        _ => null,
    };

    private SupportDecision Down(SupportState state, int stepsDownThisSession)
    {
        // Рост задержки на L1 — не смена уровня, лимит «ступеней вниз за сессию» его не считает.
        if (state.Level == SupportLevel.L1 && state.MemoryDelayStep < _config.MemoryDelaysMs.Length - 1)
        {
            return new SupportDecision(state with { MemoryDelayStep = state.MemoryDelayStep + 1 }, SupportReason.MemoryDelayRaised);
        }

        if (state.Level == SupportLevel.L0)
        {
            return new SupportDecision(state, SupportReason.AtBottom);
        }

        if (stepsDownThisSession >= _config.MaxDownStepsPerSession)
        {
            return new SupportDecision(state, SupportReason.SessionDownLimit);
        }

        return new SupportDecision(new SupportState(state.Level + 1), SupportReason.StepDown);
    }

    private static SupportDecision Up(SupportState state, SupportReason reason) =>
        state.Level == SupportLevel.L4
            ? new SupportDecision(state, SupportReason.AtTop)
            : new SupportDecision(new SupportState(state.Level - 1), reason);

    private static int TrailingCount(List<SupportAttempt> attempts, Func<SupportAttempt, bool> predicate)
    {
        int n = 0;
        for (int i = attempts.Count - 1; i >= 0 && predicate(attempts[i]); i--)
        {
            n++;
        }

        return n;
    }
}
