namespace PenForLang.Application.Storage;

/// <summary>Ошибка хранилища, которую нужно показать человеку: база из будущего, подмена миграции, битый скрипт.</summary>
public sealed class StorageException : Exception
{
    /// <summary>Создаёт исключение с сообщением.</summary>
    public StorageException(string message)
        : base(message)
    {
    }

    /// <summary>Создаёт исключение с сообщением и причиной.</summary>
    public StorageException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
