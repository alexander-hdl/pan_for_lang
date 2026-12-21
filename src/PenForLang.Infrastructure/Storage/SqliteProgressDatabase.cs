using Microsoft.Data.Sqlite;
using PenForLang.Core;

namespace PenForLang.Infrastructure.Storage;

/// <summary>
/// Файл <c>data.db</c> (§3.5): WAL, <c>foreign_keys=ON</c>, <c>synchronous=NORMAL</c>. Путь выбирает корень композиции;
/// при открытии применяются недостающие миграции. Одно соединение — один пишущий поток.
/// </summary>
internal sealed class SqliteProgressDatabase : IProgressDatabase
{
    private readonly SqliteConnection _connection;
    private readonly IClock _clock;
    private bool _transactionOpen;

    private SqliteProgressDatabase(SqliteConnection connection, IClock clock)
    {
        _connection = connection;
        _clock = clock;
    }

    /// <summary>Открывает (создаёт) базу и приводит схему к последней версии.</summary>
    /// <param name="path">Файл базы; путь выбирает корень композиции.</param>
    /// <param name="options">Настройки из <c>storage.json</c>.</param>
    /// <param name="clock">Источник времени (метки миграций, копий, строк).</param>
    /// <param name="scripts">Только для тестов: набор миграций вместо встроенных.</param>
    /// <param name="maxVersion">Только для тестов миграции: остановиться на этой версии.</param>
    /// <exception cref="StorageException">База новее программы или миграция не применилась; файл при этом не тронут.</exception>
    public static SqliteProgressDatabase Open(string path, StorageOptions options, IClock clock, IReadOnlyList<MigrationScript>? scripts = null, int? maxVersion = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(clock);
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,   // файл освобождается при Dispose (тесты удаляют его, пользователь копирует)
            ForeignKeys = true,
        };
        var connection = new SqliteConnection(builder.ToString());
        try
        {
            connection.Open();
            Pragma(connection, "busy_timeout = " + options.BusyTimeoutMs.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Pragma(connection, "foreign_keys = ON");
            MigrationRunner.Apply(connection, path, scripts ?? MigrationScript.Embedded(), options, clock, maxVersion);
            Pragma(connection, "journal_mode = WAL");
            Pragma(connection, "synchronous = NORMAL");
            return new SqliteProgressDatabase(connection, clock);
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    public IProgressTransaction Begin()
    {
        if (_transactionOpen)
        {
            throw new InvalidOperationException("A transaction is already open on this database.");
        }

        _transactionOpen = true;
        return new SqliteProgressTransaction(_connection, _clock, () => _transactionOpen = false);
    }

    public void Dispose() => _connection.Dispose();

    private static void Pragma(SqliteConnection connection, string pragma)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "PRAGMA " + pragma;
        command.ExecuteNonQuery();
    }
}
