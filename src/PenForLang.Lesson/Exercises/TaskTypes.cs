using PenForLang.Core;

namespace PenForLang.Lesson.Exercises;

/// <summary>Вид целевого элемента задания (ARCHITECTURE.md §5.3, <c>ItemRef</c>).</summary>
public enum ItemKind
{
    /// <summary>Строчная буква.</summary>
    Letter,

    /// <summary>Заглавная буква.</summary>
    Capital,

    /// <summary>Пара букв.</summary>
    Pair,

    /// <summary>Слово.</summary>
    Word,

    /// <summary>Фраза.</summary>
    Phrase,

    /// <summary>Мини-текст (E36).</summary>
    Text,

    /// <summary>Последовательность (спринт).</summary>
    Sequence,

    /// <summary>Графема.</summary>
    Grapheme,

    /// <summary>Набор гласных (E32).</summary>
    VowelSet,
}

/// <summary>Ссылка на целевой элемент задания (ARCHITECTURE.md §5.3).</summary>
/// <param name="Kind">Вид элемента.</param>
/// <param name="Value">Значение: буква, слово, фраза или идентификатор текста.</param>
/// <param name="Style">Стиль письма; <c>null</c> — стиль профиля.</param>
public sealed record ItemRef(ItemKind Kind, string Value, StyleId? Style);

/// <summary>Режим сценария (ARCHITECTURE.md §5.2, «Флаги задания»).</summary>
public enum ScenarioMode
{
    /// <summary>Первое знакомство с элементом.</summary>
    FirstEncounter,

    /// <summary>Адаптивный режим.</summary>
    Adaptive,

    /// <summary>Цикл исправления.</summary>
    Repair,

    /// <summary>Итоговая или повторная проверка.</summary>
    Final,
}

/// <summary>Вид политики обратной связи (ARCHITECTURE.md §5.2, «Политики обратной связи»).</summary>
public enum FeedbackPolicyKind
{
    /// <summary>По статусу элемента (METHODOLOGY.md §7.2).</summary>
    ByStatus,

    /// <summary>Только стоп-ошибки (диктант, спринт).</summary>
    StopOnly,

    /// <summary>Сводка после серии; длина серии — в <c>params.json</c>.</summary>
    SummaryAfterSeries,

    /// <summary>Без обратной связи (диагностика, итоговая проверка).</summary>
    None,

    /// <summary>
    /// v1.3: после ошибки значения — слово и его звук, у E38 — правильная картинка, слово и перевод.
    /// Это ответ, а не подсказка (METHODOLOGY.md §14.4); прежние политики его не покрывают.
    /// </summary>
    RevealAnswer,
}

/// <summary>Происхождение задания (<c>session_tasks.origin</c>, ARCHITECTURE.md §3.5).</summary>
public enum TaskOrigin
{
    /// <summary>По плану занятия.</summary>
    Plan,

    /// <summary>Повтор через несколько заданий (<c>Requeue</c>).</summary>
    Requeue,

    /// <summary>Первое знакомство.</summary>
    FirstEncounter,

    /// <summary>Рантайм-адаптация.</summary>
    Adaptation,

    /// <summary>Повтор после <c>U0</c>.</summary>
    RetryU0,
}

/// <summary>
/// Задание: код упражнения, целевой элемент, уровень опоры, режим, политика обратной связи, рука, условия эксперимента и seed
/// (ARCHITECTURE.md §5.1, §5.3). Числовые параметры сценария лежат в <c>content/exercises/params.json</c>, не здесь.
/// </summary>
/// <param name="Id">Идентификатор задания.</param>
/// <param name="ExerciseCode">Код упражнения (<c>E04</c>).</param>
/// <param name="Target">Целевой элемент.</param>
/// <param name="Level">Уровень опоры.</param>
/// <param name="Scenario">Режим сценария.</param>
/// <param name="FeedbackPolicy">Политика обратной связи.</param>
/// <param name="InstantCues">Живой канал подсказок включён (только L4–L2; условие H5 может его выключить).</param>
/// <param name="MeasurementOnly">Пробный режим: попытки пишутся, состояние не меняется (METHODOLOGY.md R11).</param>
/// <param name="Handedness">Ведущая рука.</param>
/// <param name="Experiments">Условия эксперимента.</param>
/// <param name="Seed">Seed детерминированной случайности задания.</param>
/// <param name="Origin">Происхождение задания.</param>
public sealed record TaskSpec(
    TaskId Id,
    string ExerciseCode,
    ItemRef Target,
    SupportLevel Level,
    ScenarioMode Scenario,
    FeedbackPolicyKind FeedbackPolicy,
    bool InstantCues,
    bool MeasurementOnly,
    Handedness Handedness,
    ExperimentConditions Experiments,
    ulong Seed,
    TaskOrigin Origin);
