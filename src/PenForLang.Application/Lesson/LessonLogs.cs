namespace PenForLang.Application.Lesson;

/// <summary>
/// Журнал сбоев занятия: исключение оценщика, ошибка сценария, ошибка записи. Сбой не роняет занятие (§4.1: «исключение → лог, попытка na»).
/// Реализация не должна бросать исключений.
/// </summary>
public interface ILessonLog
{
    /// <summary>Записывает предупреждение.</summary>
    /// <param name="key">Ключ события (<c>lesson.evaluator.failed</c>…): латиница, без пользовательских строк.</param>
    /// <param name="detail">Подробности для разработчика (сообщение исключения); <c>null</c> — нет.</param>
    void Warn(string key, string? detail);
}

/// <summary>Журнал, который ничего не пишет.</summary>
public sealed class NullLessonLog : ILessonLog
{
    /// <summary>Единственный экземпляр.</summary>
    public static NullLessonLog Instance { get; } = new();

    /// <inheritdoc />
    public void Warn(string key, string? detail)
    {
    }
}

/// <summary>Журнал в памяти для тестов.</summary>
public sealed class ListLessonLog : ILessonLog
{
    private readonly List<(string Key, string? Detail)> _entries = [];
    private readonly object _gate = new();

    /// <summary>Копия записей по порядку.</summary>
    public IReadOnlyList<(string Key, string? Detail)> Entries
    {
        get
        {
            lock (_gate)
            {
                return [.. _entries];
            }
        }
    }

    /// <inheritdoc />
    public void Warn(string key, string? detail)
    {
        lock (_gate)
        {
            _entries.Add((key, detail));
        }
    }
}
