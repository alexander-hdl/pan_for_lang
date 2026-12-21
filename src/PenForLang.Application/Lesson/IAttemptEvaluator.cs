using PenForLang.Ink;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;

namespace PenForLang.Application.Lesson;

/// <summary>
/// Порт оценки письма. Реализует корень композиции (настоящий оценщик живёт в <c>Evaluation</c>, а <c>Application</c> на него не ссылается: граф R5).
/// <c>null</c> — оценка не удалась или «не распознано» (<c>U0</c>).
/// </summary>
public interface IAttemptEvaluator
{
    /// <summary>Оценивает попытку письма.</summary>
    /// <param name="task">Задание.</param>
    /// <param name="ink">Чернила попытки.</param>
    /// <param name="mode">Режим оценки.</param>
    /// <param name="ct">Отмена.</param>
    /// <returns>Результат оценки или <c>null</c>.</returns>
    Task<EvaluatedAttempt?> EvaluateAsync(TaskSpec task, InkAttempt ink, AttemptEvaluationMode mode, CancellationToken ct);
}

/// <summary>Результат оценки одной попытки в виде, нужном сервису занятия.</summary>
/// <param name="Input">Вход сборщика фактов (<see cref="AttemptEvaluationInput.LocalDate"/> сервис заменит датой занятия).</param>
/// <param name="Extras">Добавки к фактам цели (форма, стоп-ошибка…); режим сервис выставит по режиму оценки.</param>
/// <param name="Findings">Находки с приоритетом и ключами фраз для обратной связи.</param>
public sealed record EvaluatedAttempt(AttemptEvaluationInput Input, AttemptStatusExtras Extras, IReadOnlyList<EvaluatedFinding> Findings);

/// <summary>Находка оценщика для обратной связи.</summary>
/// <param name="Code">Код ошибки (<c>L1</c>, <c>P2</c>…).</param>
/// <param name="Axis">Ось.</param>
/// <param name="IsStop">Стоп-ошибка в этом режиме.</param>
/// <param name="IsProcess">Процессная ошибка.</param>
/// <param name="Priority">Приоритет: меньше — важнее.</param>
/// <param name="PhraseKey">Ключ фразы подсказки; <c>null</c> — подсказки нет.</param>
public sealed record EvaluatedFinding(string Code, FindingAxis Axis, bool IsStop, bool IsProcess, int Priority, string? PhraseKey);
