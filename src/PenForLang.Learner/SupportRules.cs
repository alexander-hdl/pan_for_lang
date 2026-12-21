using PenForLang.Core;

namespace PenForLang.Learner;

/// <summary>
/// Состояние опоры элемента: <c>item_state.support_level</c>, <c>memory_delay_step</c> и счётчики серий (колонки для них добавляются в схему базы отдельно).
/// При любом изменении уровня или шага задержки счётчики обнуляются.
/// </summary>
/// <param name="Level">Уровень опоры.</param>
/// <param name="MemoryDelayStep">Шаг задержки «по памяти» на L1 (индекс в <c>memoryDelaysMs</c>); на других уровнях 0.</param>
/// <param name="GoodInRow">Верных попыток подряд на текущем уровне (для движения вниз).</param>
/// <param name="ProcessErrorsInRow">Процессных ошибок подряд на текущем уровне (для движения вверх).</param>
public readonly record struct SupportState(SupportLevel Level, int MemoryDelayStep = 0, int GoodInRow = 0, int ProcessErrorsInRow = 0);

/// <summary>
/// Одна попытка для правил опоры (М §4.1). Соответствие полям <c>AttemptFacts</c> (T0.9a/T1.19):
/// <list type="table">
/// <item><term><c>Level</c></term><description>← <c>AttemptFacts.Level</c>.</description></item>
/// <item><term><c>ProcessOk</c></term><description>← <c>AttemptFacts.ProcessOk</c>. Какие коды процесса (P1–P6, М §7.3) он покрывает, решает сборщик фактов (вопрос В22); правила опоры этого не уточняют.</description></item>
/// <item><term><c>Form</c></term><description>в фактах пока нет (появится вместе с <c>EvaluationSummary</c>, T0.9b); сейчас — форма попытки 0..1 от вызывающего.</description></item>
/// <item><term><c>Substitution</c></term><description>в фактах пока нет: подстановка буквы L1–L2 (М §7.3) из оценки; сейчас — от вызывающего.</description></item>
/// <item><term><c>MeasurementOnly</c></term><description>← <c>AttemptFacts.MeasurementOnly</c>.</description></item>
/// <item><term><c>Implicit</c></term><description>← <c>AttemptFacts.Implicit</c>.</description></item>
/// <item><term><c>LowConfidence</c></term><description>← <c>AttemptFacts.Confidence == Confidence.Low</c> (в том числе исход «U0»).</description></item>
/// <item><term><c>HintUsed</c></term><description>← <c>AttemptFacts.HintUsed</c>.</description></item>
/// <item><term><c>GaveUp</c></term><description>← <c>AttemptFacts.GaveUp</c> («Не помню»).</description></item>
/// </list>
/// Пробные, неявные, с низкой уверенностью и «Не помню» не идут в серии и не прерывают их.
/// С подсказкой — прерывает серию «верно» и не процессная ошибка для опоры: даже при <c>ProcessOk == false</c> серию ошибок она не растит и не обнуляет.
/// Попытка с <c>ProcessOk == null</c> (процесс не оценён) прерывает серию «верно», но серию ошибок не обнуляет.
/// Попытки на уровне, отличном от текущего, в серии не идут и их не прерывают; подстановка поднимает опору независимо от уровня попытки.
/// </summary>
/// <param name="Level">Уровень опоры, на котором писали.</param>
/// <param name="ProcessOk">Процесс письма верен; <c>null</c> — не оценивался (серию «верно» прерывает, серию ошибок не трогает).</param>
/// <param name="Form">Форма 0..1; <c>null</c> — не оценивалась (серию «верно» прерывает).</param>
/// <param name="Substitution">Подстановка буквы (L1–L2): возвращает ступень сразу.</param>
/// <param name="MeasurementOnly">Пробная попытка (М R11).</param>
/// <param name="Implicit">Неявное зачисление из слова.</param>
/// <param name="LowConfidence">Низкая уверенность оценки.</param>
/// <param name="HintUsed">Использована подсказка.</param>
/// <param name="GaveUp">Ребёнок нажал «Не помню».</param>
public sealed record SupportAttempt(
    SupportLevel Level,
    bool? ProcessOk,
    double? Form,
    bool Substitution = false,
    bool MeasurementOnly = false,
    bool Implicit = false,
    bool LowConfidence = false,
    bool HintUsed = false,
    bool GaveUp = false);

/// <summary>Причина решения по опоре.</summary>
public enum SupportReason
{
    /// <summary>Сценарий первого знакомства: правила переходов не действуют (М §4.1, режим 1).</summary>
    NotAdaptive,

    /// <summary>Попытка не учитывается (пробная, неявная, низкая уверенность, «Не помню» или другой уровень опоры): состояние прежнее.</summary>
    Ignored,

    /// <summary>Попытка учтена в сериях, перехода нет.</summary>
    NoChange,

    /// <summary>Ступень снята: серия верных попыток.</summary>
    StepDown,

    /// <summary>На L1 вырос шаг задержки «по памяти».</summary>
    MemoryDelayRaised,

    /// <summary>Ступень возвращена: серия процессных ошибок.</summary>
    StepUpProcessErrors,

    /// <summary>Ступень возвращена: подстановка буквы.</summary>
    StepUpSubstitution,

    /// <summary>
    /// Нужно вниз, но за сессию уже снято допустимое число ступеней. Серия верных обнуляется: в следующей сессии нужна полная новая серия,
    /// а не первая же верная попытка (решение оркестратора, вопрос методисту открыт).
    /// </summary>
    SessionDownLimit,

    /// <summary>Нужно вниз, но это L0 (опоры меньше нет). Серия верных обнуляется.</summary>
    AtBottom,

    /// <summary>Нужно вверх, но это L4 (опоры больше нет). Серия процессных ошибок обнуляется.</summary>
    AtTop,
}

/// <summary>Решение по опоре.</summary>
/// <param name="State">Новое состояние (уровень, шаг, счётчики серий).</param>
/// <param name="Reason">Причина.</param>
public readonly record struct SupportDecision(SupportState State, SupportReason Reason)
{
    /// <summary>
    /// Решение — шаг вниз для лимита «не больше двух ступеней за сессию» (<c>maxDownStepsPerSession</c>): смена уровня вниз или рост задержки на L1
    /// (решение по умолчанию: опору убирают медленнее). Вызывающий увеличивает на 1 свой счётчик за сессию.
    /// </summary>
    public bool CountsAsStepDown => Reason is SupportReason.StepDown or SupportReason.MemoryDelayRaised;
}

/// <summary>
/// Правила опоры (М §4.1, адаптивный режим) и задержки «по памяти» — чистые функции без часов и хранения. Числа — из <see cref="SupportConfig"/>.
/// Контракт пошаговый: <see cref="Decide"/> получает одну попытку и состояние (с серийными счётчиками), возвращает новое состояние.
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

    /// <summary>Решение по опоре элемента после одной попытки.</summary>
    /// <param name="state">Текущее состояние. Шаг задержки за пределами списка прижимается к последнему; на уровне, отличном от L1, шаг считается 0.</param>
    /// <param name="attempt">Попытка.</param>
    /// <param name="statusKey">
    /// Ключ статуса элемента для порога формы (ключи <c>thresholds.formForCorrect</c>). Статус <c>automated</c> использует порог <c>stable</c>
    /// (отдельного порога для него в конфигурации нет). Попытка судится по статусу на момент вызова.
    /// </param>
    /// <param name="adaptive"><c>false</c> — сценарий первого знакомства: опора не меняется.</param>
    /// <param name="stepsDownThisSession">Сколько шагов вниз (<see cref="SupportDecision.CountsAsStepDown"/>) у элемента уже было в этой сессии.</param>
    /// <exception cref="ArgumentException">
    /// Неизвестный ключ статуса; отрицательный шаг задержки или счётчик серии; отрицательный <paramref name="stepsDownThisSession"/>;
    /// уровень опоры (состояния или попытки) вне перечисления.
    /// </exception>
    public SupportDecision Decide(SupportState state, SupportAttempt attempt, string statusKey, bool adaptive, int stepsDownThisSession)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        ArgumentNullException.ThrowIfNull(statusKey);
        string formKey = statusKey == "automated" ? "stable" : statusKey;
        if (!_config.FormForCorrect.TryGetValue(formKey, out double threshold))
        {
            throw new ArgumentException($"Unknown status key '{statusKey}' for the form threshold.", nameof(statusKey));
        }

        if (state.MemoryDelayStep < 0 || state.GoodInRow < 0 || state.ProcessErrorsInRow < 0)
        {
            throw new ArgumentException("Memory delay step and series counters must not be negative.", nameof(state));
        }

        if (stepsDownThisSession < 0)
        {
            throw new ArgumentException("Steps down this session must not be negative.", nameof(stepsDownThisSession));
        }

        if (!Enum.IsDefined(state.Level) || !Enum.IsDefined(attempt.Level))
        {
            throw new ArgumentException("Support level is not a defined value.", Enum.IsDefined(state.Level) ? nameof(attempt) : nameof(state));
        }

        state = Normalize(state);
        if (!adaptive)
        {
            return new SupportDecision(state, SupportReason.NotAdaptive);
        }

        if (attempt.MeasurementOnly || attempt.Implicit || attempt.LowConfidence || attempt.GaveUp)
        {
            return new SupportDecision(state, SupportReason.Ignored);
        }

        // Подстановка поднимает опору независимо от уровня попытки.
        if (attempt.Substitution)
        {
            return Up(state, SupportReason.StepUpSubstitution);
        }

        if (attempt.Level != state.Level)
        {
            return new SupportDecision(state, SupportReason.Ignored);
        }

        // Серия ошибок: растёт от процессной ошибки без подсказки, обнуляется верным процессом; подсказка с ошибкой и «процесс не оценён» её не трогают.
        bool good = attempt.ProcessOk == true && !attempt.HintUsed && attempt.Form >= threshold;
        int errors = attempt.ProcessOk switch
        {
            false when !attempt.HintUsed => state.ProcessErrorsInRow + 1,
            true => 0,
            _ => state.ProcessErrorsInRow,
        };
        state = state with { GoodInRow = good ? state.GoodInRow + 1 : 0, ProcessErrorsInRow = errors };

        if (state.ProcessErrorsInRow >= _config.UpAfterProcessErrorsInRow)
        {
            return state.Level == SupportLevel.L4
                ? new SupportDecision(state with { ProcessErrorsInRow = 0 }, SupportReason.AtTop)
                : Up(state, SupportReason.StepUpProcessErrors);
        }

        return state.GoodInRow >= _config.DownAfterCorrectInRow
            ? Down(state, stepsDownThisSession)
            : new SupportDecision(state, SupportReason.NoChange);
    }

    /// <summary>
    /// Задержка «по памяти» перед письмом, мс: на L1 — по шагу из <c>memoryDelaysMs</c>; на L2 («старт», М §4.1: «задержка 0–1 с») — первый шаг списка:
    /// отдельного числа для L2 в конфигурации нет, а первый шаг (1 с) — верхняя граница этого диапазона; на остальных уровнях эталон не скрывают после показа — <c>null</c>.
    /// </summary>
    /// <param name="level">Уровень опоры.</param>
    /// <param name="step">Шаг задержки; за пределами списка берётся последняя.</param>
    public int? MemoryDelayMs(SupportLevel level, int step = 0) => level switch
    {
        SupportLevel.L1 => _config.MemoryDelaysMs[Math.Clamp(step, 0, _config.MemoryDelaysMs.Length - 1)],
        SupportLevel.L2 => _config.MemoryDelaysMs[0],
        _ => null,
    };

    private SupportState Normalize(SupportState state) => state with
    {
        MemoryDelayStep = state.Level == SupportLevel.L1 ? Math.Min(state.MemoryDelayStep, _config.MemoryDelaysMs.Length - 1) : 0,
    };

    private SupportDecision Down(SupportState state, int stepsDownThisSession)
    {
        if (state.Level == SupportLevel.L0)
        {
            return new SupportDecision(state with { GoodInRow = 0 }, SupportReason.AtBottom);
        }

        if (stepsDownThisSession >= _config.MaxDownStepsPerSession)
        {
            return new SupportDecision(state with { GoodInRow = 0 }, SupportReason.SessionDownLimit);
        }

        if (state.Level == SupportLevel.L1 && state.MemoryDelayStep < _config.MemoryDelaysMs.Length - 1)
        {
            return new SupportDecision(new SupportState(SupportLevel.L1, state.MemoryDelayStep + 1), SupportReason.MemoryDelayRaised);
        }

        return new SupportDecision(new SupportState(state.Level + 1), SupportReason.StepDown);
    }

    private static SupportDecision Up(SupportState state, SupportReason reason) =>
        state.Level == SupportLevel.L4
            ? new SupportDecision(state, SupportReason.AtTop)
            : new SupportDecision(new SupportState(state.Level - 1), reason);
}
