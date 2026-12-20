using PenForLang.Core;

namespace PenForLang.Learner;

/// <summary>
/// Нейтральный контекст попытки: разрывает цикл Learner ↔ Lesson (ARCHITECTURE.md §2.3, A05).
/// <c>Lesson</c> строит его сам; <c>AttemptFactsBuilder</c> (T1.19) превращает контекст и результат оценки в <see cref="AttemptFacts"/>.
/// Запись с <c>required init</c>-свойствами: новое поле (T0.9b) не ломает существующие вызовы.
/// </summary>
public sealed record AttemptContext
{
    /// <summary>Код упражнения (<c>E04</c>, <c>E39</c>…).</summary>
    public required string ExerciseCode { get; init; }

    /// <summary>Режим попытки.</summary>
    public required AttemptMode Mode { get; init; }

    /// <summary>Целевой элемент задания.</summary>
    public required ItemId Target { get; init; }

    /// <summary>Уровень опоры.</summary>
    public required SupportLevel Level { get; init; }

    /// <summary>Контекст буквы; <c>null</c>, если цель — не буква.</summary>
    public LetterContext? LetterContext { get; init; }

    /// <summary>Пробная попытка: пишется в историю, но статусы, коробки и опору не меняет (METHODOLOGY.md R11).</summary>
    public bool MeasurementOnly { get; init; }

    /// <summary>Выбранный вариант в заданиях с выбором (для <c>confusions_json</c>); <c>null</c> — выбора не было.</summary>
    public string? ChosenOption { get; init; }

    /// <summary>Верен ли ответ выбора; <c>null</c>, если выбора не было.</summary>
    public bool? ChoiceCorrect { get; init; }

    /// <summary>Условия эксперимента, действовавшие в задании.</summary>
    public ExperimentConditions Experiments { get; init; } = ExperimentConditions.None;
}
