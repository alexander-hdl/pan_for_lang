using PenForLang.Core;

namespace PenForLang.Learner;

/// <summary>
/// Нейтральный контекст попытки: разрывает цикл Learner ↔ Lesson (ARCHITECTURE.md §2.3, A05).
/// <c>Lesson</c> строит его сам; <c>AttemptFactsBuilder</c> (T1.19) превращает контекст и результат оценки в <see cref="AttemptFacts"/>.
/// </summary>
/// <param name="ExerciseCode">Код упражнения (<c>E04</c>, <c>E39</c>…).</param>
/// <param name="Mode">Режим попытки.</param>
/// <param name="Target">Целевой элемент задания.</param>
/// <param name="Level">Уровень опоры.</param>
/// <param name="LetterContext">Контекст буквы; <c>null</c>, если цель — не буква.</param>
/// <param name="MeasurementOnly">Пробная попытка: пишется в историю, но статусы, коробки и опору не меняет (METHODOLOGY.md R11).</param>
/// <param name="ChoiceCorrect">Ответ выбора: верен ли; <c>null</c>, если выбора не было.</param>
/// <param name="Experiments">Условия эксперимента, действовавшие в задании.</param>
public sealed record AttemptContext(
    string ExerciseCode,
    AttemptMode Mode,
    ItemId Target,
    SupportLevel Level,
    LetterContext? LetterContext,
    bool MeasurementOnly,
    bool? ChoiceCorrect,
    ExperimentConditions Experiments);
