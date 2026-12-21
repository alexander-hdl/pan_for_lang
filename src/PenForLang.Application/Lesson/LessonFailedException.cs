namespace PenForLang.Application.Lesson;

/// <summary>
/// Занятие в состоянии <see cref="LessonStatus.Failed"/> (сбой записи): новые задания не запускаются.
/// <see cref="Exception.Message"/> — ключ причины (<see cref="LessonSession.ErrorKey"/>), без пользовательских строк.
/// </summary>
public sealed class LessonFailedException : InvalidOperationException
{
    /// <summary>Создаёт исключение с ключом причины.</summary>
    /// <param name="errorKey">Ключ причины (<c>lesson.save.failed</c>).</param>
    public LessonFailedException(string errorKey)
        : base(errorKey)
    {
    }
}
