using PenForLang.Core;

namespace PenForLang.Learner;

/// <summary>
/// Факт попытки по одному элементу (ARCHITECTURE.md §4.3): слово, буква на позиции, ожидаемое соединение или диграф.
/// Единственный вход <c>KnowledgeUpdater.Apply</c> (A05); модель знаний не видит ни оценщик, ни чернила.
/// </summary>
/// <remarks>
/// TODO(T0.9a): состав полей собран из таблицы <c>attempts</c> (§3.5) и METHODOLOGY.md §8.1 «Поля попытки»;
/// архитектура не даёт отдельного перечня — окончательный состав уточняет T1.19.
/// Поля попытки <c>niv</c>, <c>pen_lifts</c>, <c>pauses_250</c>, <c>form</c> и т. п. добавляются вместе с <c>EvaluationSummary</c> (T0.9b).
/// </remarks>
/// <param name="Item">Элемент, которому зачисляется факт.</param>
/// <param name="Card">Вид карточки.</param>
/// <param name="ExerciseCode">Код упражнения.</param>
/// <param name="Level">Уровень опоры.</param>
/// <param name="LetterContext">Контекст буквы; <c>null</c> для не-букв.</param>
/// <param name="PreviousLetter">Левый сосед буквы в слове (для <c>contexts</c>); <c>null</c>, если нет.</param>
/// <param name="NextLetter">Правый сосед буквы в слове; <c>null</c>, если нет.</param>
/// <param name="Outcome">Общий исход.</param>
/// <param name="Selection">Исход по оси выбора.</param>
/// <param name="Execution">Исход по оси исполнения.</param>
/// <param name="Implicit">Неявное зачисление: факт получен из слова, а не из попытки по самой карточке.</param>
/// <param name="MeasurementOnly">Пробная попытка: в историю пишется, состояние не меняет.</param>
/// <param name="ProcessOk">Процесс письма верен; <c>null</c>, если не оценивался.</param>
/// <param name="LatencyMs">Латентность, мс; <c>null</c>, если не измерялась.</param>
/// <param name="DurationMs">Длительность, мс; <c>null</c>, если не измерялась.</param>
/// <param name="HintUsed">Подсказка использована.</param>
/// <param name="GaveUp">Ребёнок нажал «Не помню» (E39): исход <see cref="AttemptOutcome.Wrong"/> по карточке значения без оценки написания.</param>
/// <param name="Experiments">Условия эксперимента.</param>
public sealed record AttemptFacts(
    ItemId Item,
    CardKind Card,
    string ExerciseCode,
    SupportLevel Level,
    LetterContext? LetterContext,
    string? PreviousLetter,
    string? NextLetter,
    AttemptOutcome Outcome,
    AxisOutcome Selection,
    AxisOutcome Execution,
    bool Implicit,
    bool MeasurementOnly,
    bool? ProcessOk,
    int? LatencyMs,
    int? DurationMs,
    bool HintUsed,
    bool GaveUp,
    ExperimentConditions Experiments);
