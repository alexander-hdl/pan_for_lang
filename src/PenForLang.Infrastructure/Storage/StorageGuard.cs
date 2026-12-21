using Microsoft.Data.Sqlite;
using PenForLang.Application.Storage;

namespace PenForLang.Infrastructure.Storage;

/// <summary>Перевод сбоев SQLite и соединения в <see cref="StorageException"/> с ключом причины (<see cref="StorageKeys"/>).</summary>
internal static class StorageGuard
{
    /// <summary>Сбой движка или соединения (но не <see cref="StorageException"/>, уже оформленный репозиторием).</summary>
    public static bool IsStorageFailure(Exception ex) => ex is SqliteException or InvalidOperationException or ObjectDisposedException;

    public static StorageException Wrap(Exception ex)
    {
        string key = ex is SqliteException { SqliteErrorCode: 5 or 6 } ? StorageKeys.Busy
            : ex is SqliteException { SqliteErrorCode: 19 } ? StorageKeys.Constraint
            : StorageKeys.Failed;
        return new StorageException(key, ex);
    }

    public static T Run<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (Exception ex) when (IsStorageFailure(ex))
        {
            throw Wrap(ex);
        }
    }

    public static void Run(Action action) => Run<object?>(() =>
    {
        action();
        return null;
    });
}
