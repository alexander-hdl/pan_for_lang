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

    /// <summary>Звук (карточка звука E40).</summary>
    Sound,

    /// <summary>Упражнение без цели (E28, бумажные упражнения).</summary>
    None,
}

/// <summary>Ссылка на целевой элемент задания (ARCHITECTURE.md §5.3).</summary>
/// <param name="Kind">Вид элемента.</param>
/// <param name="Value">Значение: буква, слово, фраза или идентификатор текста.</param>
/// <param name="Style">Стиль письма; <c>null</c> — стиль профиля.</param>
public sealed record ItemRef(ItemKind Kind, string Value, StyleId? Style)
{
    /// <summary>
    /// Идентификатор элемента модели знаний по формату §3.5: <c>letter/zaner-bloser/a</c>, <c>capital/zaner-bloser/A</c>,
    /// <c>digraph/sh</c>, <c>word/cat</c>.
    /// </summary>
    /// <remarks>
    /// TODO(T0.9a): <see cref="ItemKind.Grapheme"/> отображается в <c>digraph/…</c> (§3.5 называет только этот вид); соединения
    /// (<c>join/…/JF4</c>) выводит <c>IWordAnalyzer</c>, из <see cref="ItemKind.Pair"/> они не строятся.
    /// </remarks>
    /// <exception cref="InvalidOperationException">У вида элемента нет идентификатора модели знаний или не задан стиль.</exception>
    public ItemId ToItemId() => Kind switch
    {
        ItemKind.Letter => new ItemId($"letter/{RequireStyle()}/{Value}"),
        ItemKind.Capital => new ItemId($"capital/{RequireStyle()}/{Value}"),
        ItemKind.Word => new ItemId($"word/{Value}"),
        ItemKind.Grapheme => new ItemId($"digraph/{Value}"),
        _ => throw new InvalidOperationException($"Item kind {Kind} has no knowledge-model item id."),
    };

    private string RequireStyle() =>
        Style is { IsDefault: false } style
            ? style.Value
            : throw new InvalidOperationException($"Item kind {Kind} requires a style to build an item id.");
}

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
/// Запись с <c>required init</c>-свойствами: новое поле (T0.9b) не ломает существующие вызовы.
/// </summary>
public sealed record TaskSpec
{
    /// <summary>Идентификатор задания.</summary>
    public required TaskId Id { get; init; }

    /// <summary>Код упражнения (<c>E04</c>).</summary>
    public required string ExerciseCode { get; init; }

    /// <summary>Целевой элемент.</summary>
    public required ItemRef Target { get; init; }

    /// <summary>Уровень опоры.</summary>
    public required SupportLevel Level { get; init; }

    /// <summary>Режим сценария.</summary>
    public required ScenarioMode Scenario { get; init; }

    /// <summary>Политика обратной связи.</summary>
    public required FeedbackPolicyKind FeedbackPolicy { get; init; }

    /// <summary>Ведущая рука.</summary>
    public required Handedness Handedness { get; init; }

    /// <summary>Seed детерминированной случайности задания.</summary>
    public required ulong Seed { get; init; }

    /// <summary>Происхождение задания.</summary>
    public required TaskOrigin Origin { get; init; }

    /// <summary>Живой канал подсказок включён (только L4–L2; условие H5 может его выключить).</summary>
    public bool InstantCues { get; init; }

    /// <summary>Пробный режим: попытки пишутся, состояние не меняется (METHODOLOGY.md R11).</summary>
    public bool MeasurementOnly { get; init; }

    /// <summary>Условия эксперимента.</summary>
    public ExperimentConditions Experiments { get; init; } = ExperimentConditions.None;
}
