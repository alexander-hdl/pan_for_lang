namespace PenForLang.Application.Storage;

/// <summary>
/// Ключи причин сбоя хранилища (<see cref="Exception.Message"/> исключения <see cref="StorageException"/> у ошибок, обёрнутых реализацией порта): латиница, без пользовательских строк.
/// Подробности движка лежат в <see cref="Exception.InnerException"/>.
/// </summary>
public static class StorageKeys
{
    /// <summary>Файл базы занят другим соединением (SQLITE_BUSY / SQLITE_LOCKED).</summary>
    public const string Busy = "storage.busy";

    /// <summary>Нарушено ограничение схемы (внешний ключ, уникальность).</summary>
    public const string Constraint = "storage.constraint";

    /// <summary>Прочий сбой движка или соединения.</summary>
    public const string Failed = "storage.failed";

    /// <summary>Транзакция уже открыта на этой базе.</summary>
    public const string TransactionOpen = "storage.transaction.open";
}
