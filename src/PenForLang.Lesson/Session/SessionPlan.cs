using PenForLang.Lesson.Exercises;

namespace PenForLang.Lesson.Session;

/// <summary>Пояснение к плану: только ключ (текст подбирает слой интерфейса) и необязательный элемент.</summary>
/// <param name="Key">Ключ пояснения, например <c>plan.noNew.lowSuccess</c>.</param>
/// <param name="Item">Элемент, к которому относится пояснение; <c>null</c> — к плану в целом.</param>
public sealed record PlanNote(string Key, string? Item);

/// <summary>План занятия: упорядоченные задания и пояснения. Сериализуется в <c>sessions.plan_json</c> через <see cref="LessonJsonContext"/>.</summary>
/// <param name="Tasks">Задания по порядку.</param>
/// <param name="Notes">Пояснения (почему нет нового, что пропущено).</param>
public sealed record SessionPlan(IReadOnlyList<TaskSpec> Tasks, IReadOnlyList<PlanNote> Notes);
