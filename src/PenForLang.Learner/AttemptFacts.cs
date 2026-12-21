using PenForLang.Core;

namespace PenForLang.Learner;

/// <summary>
/// Факт попытки по одному элементу (ARCHITECTURE.md §4.3): слово, буква на позиции, ожидаемое соединение или диграф.
/// Единственный вход <c>KnowledgeUpdater.Apply</c> (A05); модель знаний не видит ни оценщик, ни чернила.
/// Запись с <c>required init</c>-свойствами: новое поле (T0.9b) не ломает существующие вызовы.
/// </summary>
/// <remarks>
/// TODO(T0.9a): состав полей собран из таблицы <c>attempts</c> (§3.5) и METHODOLOGY.md §8.1 «Поля попытки»;
/// архитектура не даёт отдельного перечня — окончательный состав уточняет T1.19. Поля <c>niv</c>, <c>pen_lifts</c>, <c>pauses_250</c>,
/// <c>form</c> и т. п. добавляются вместе с <c>EvaluationSummary</c> (T0.9b).
/// </remarks>
public sealed record AttemptFacts
{
    /// <summary>Элемент, которому зачисляется факт.</summary>
    public required ItemId Item { get; init; }

    /// <summary>Вид карточки.</summary>
    public required CardKind Card { get; init; }

    /// <summary>Код упражнения.</summary>
    public required string ExerciseCode { get; init; }

    /// <summary>Уровень опоры.</summary>
    public required SupportLevel Level { get; init; }

    /// <summary>Локальная дата попытки (<c>attempts.local_date</c>): по ней считаются «раз в день», <c>practice_days</c> и сроки.</summary>
    public required DateOnly LocalDate { get; init; }

    /// <summary>Общий исход.</summary>
    public required AttemptOutcome Outcome { get; init; }

    /// <summary>Исход по оси выбора.</summary>
    public required AxisOutcome Selection { get; init; }

    /// <summary>Исход по оси исполнения.</summary>
    public required AxisOutcome Execution { get; init; }

    /// <summary>Уверенность оценки; при <see cref="Confidence.Low"/> статус не повышается, а оси получают «не применимо» (§4.1).</summary>
    public required Confidence Confidence { get; init; }

    /// <summary>Контекст буквы; <c>null</c> для не-букв.</summary>
    public LetterContext? LetterContext { get; init; }

    /// <summary>Левый сосед буквы в слове (для <c>contexts</c>); <c>null</c>, если нет.</summary>
    public string? PreviousLetter { get; init; }

    /// <summary>Правый сосед буквы в слове; <c>null</c>, если нет.</summary>
    public string? NextLetter { get; init; }

    /// <summary>Выбранный вариант в заданиях с выбором (для <c>confusions_json</c>); <c>null</c> — выбора не было.</summary>
    public string? ChosenOption { get; init; }

    /// <summary>Неявное зачисление: факт получен из слова, а не из попытки по самой карточке.</summary>
    public bool Implicit { get; init; }

    /// <summary>Пробная попытка: в историю пишется, состояние не меняет.</summary>
    public bool MeasurementOnly { get; init; }

    /// <summary>Процесс письма верен; <c>null</c>, если не оценивался.</summary>
    public bool? ProcessOk { get; init; }

    /// <summary>Латентность, мс; <c>null</c>, если не измерялась.</summary>
    public int? LatencyMs { get; init; }

    /// <summary>Длительность, мс; <c>null</c>, если не измерялась.</summary>
    public int? DurationMs { get; init; }

    /// <summary>Подсказка использована.</summary>
    public bool HintUsed { get; init; }

    /// <summary>
    /// Ребёнок нажал «Не помню» (E39): факт попытки; исход <see cref="AttemptOutcome.Wrong"/> по карточке значения без оценки написания.
    /// Источник события — <c>InkCompletion.GiveUp</c> в <c>Ink</c>.
    /// </summary>
    public bool GaveUp { get; init; }

    /// <summary>Условия эксперимента.</summary>
    public ExperimentConditions Experiments { get; init; } = ExperimentConditions.None;
}
