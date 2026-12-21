namespace PenForLang.Infrastructure.Storage;

/// <summary>Ошибка хранилища, которую нужно показать человеку: база из будущего, подмена миграции, битый скрипт.</summary>
internal sealed class StorageException : Exception
{
    public StorageException(string message)
        : base(message)
    {
    }

    public StorageException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
