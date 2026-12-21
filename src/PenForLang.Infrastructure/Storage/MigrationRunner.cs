using System.Globalization;
using Microsoft.Data.Sqlite;
using PenForLang.Application.Storage;
using PenForLang.Core;

namespace PenForLang.Infrastructure.Storage;

/// <summary>
/// Применение миграций (ARCHITECTURE.md §3.5): только вперёд, с контрольными суммами, версия в <c>PRAGMA user_version</c>
/// и в таблице <c>schema_migrations</c>. Все недостающие миграции применяются в <b>одной</b> транзакции (отступление от §3.5, где
/// транзакция на миграцию): сбой любой из них оставляет файл таким, каким он был. Перед применением к существующей базе — копия
/// <c>backups/data.v{old}.{timestamp}.db</c> через backup API SQLite.
/// </summary>
internal static class MigrationRunner
{
    /// <summary>Приводит базу к последней версии из <paramref name="scripts"/> (или к <paramref name="maxVersion"/>, если задана).</summary>
    /// <exception cref="StorageException">База новее программы, контрольная сумма не сошлась, скрипт не выполнился.</exception>
    public static void Apply(SqliteConnection connection, string databasePath, IReadOnlyList<MigrationScript> scripts, StorageOptions options, IClock clock, int? maxVersion = null)
    {
        int known = scripts.Count == 0 ? 0 : scripts[^1].Version;
        int target = Math.Min(maxVersion ?? known, known);
        int current = ScalarInt(connection, "PRAGMA user_version");
        if (current > known)
        {
            throw new StorageException($"Database schema version {current} is newer than this program supports ({known}). The file was not changed; update the program.");
        }

        Dictionary<int, string> applied = ReadApplied(connection);
        foreach ((int version, string checksum) in applied)
        {
            MigrationScript? script = scripts.FirstOrDefault(s => s.Version == version);
            if (script is null)
            {
                throw new StorageException($"Database records migration V{version} that this program does not know. The file was not changed.");
            }

            if (script.Checksum != checksum)
            {
                throw new StorageException($"Migration V{version} ({script.Name}) was changed after it was applied (checksum mismatch). The file was not changed.");
            }
        }

        if (current >= target)
        {
            return;
        }

        if (current > 0)
        {
            Backup(connection, databasePath, current, options, clock);
        }

        using SqliteTransaction tx = connection.BeginTransaction();
        try
        {
            Execute(connection, tx, "CREATE TABLE IF NOT EXISTS schema_migrations (version INTEGER PRIMARY KEY, name TEXT NOT NULL, checksum TEXT NOT NULL, applied_at TEXT NOT NULL)");
            foreach (MigrationScript script in scripts.Where(s => s.Version > current && s.Version <= target))
            {
                Execute(connection, tx, script.Sql);
                using SqliteCommand insert = connection.CreateCommand();
                insert.Transaction = tx;
                insert.CommandText = "INSERT INTO schema_migrations (version, name, checksum, applied_at) VALUES ($v, $n, $c, $t)";
                insert.Parameters.AddWithValue("$v", script.Version);
                insert.Parameters.AddWithValue("$n", script.Name);
                insert.Parameters.AddWithValue("$c", script.Checksum);
                insert.Parameters.AddWithValue("$t", SqlFormat.Time(clock.UtcNow));
                insert.ExecuteNonQuery();
            }

            Execute(connection, tx, "PRAGMA user_version = " + target.ToString(CultureInfo.InvariantCulture));
            tx.Commit();
        }
        catch (SqliteException ex)
        {
            tx.Rollback();
            throw new StorageException("Migration failed; the database was rolled back to its previous version: " + ex.Message, ex);
        }
    }

    private static Dictionary<int, string> ReadApplied(SqliteConnection connection)
    {
        var result = new Dictionary<int, string>();
        using SqliteCommand exists = connection.CreateCommand();
        exists.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'schema_migrations'";
        if (Convert.ToInt64(exists.ExecuteScalar(), CultureInfo.InvariantCulture) == 0)
        {
            return result;
        }

        using SqliteCommand select = connection.CreateCommand();
        select.CommandText = "SELECT version, checksum FROM schema_migrations";
        using SqliteDataReader reader = select.ExecuteReader();
        while (reader.Read())
        {
            result[reader.GetInt32(0)] = reader.GetString(1);
        }

        return result;
    }

    private static void Backup(SqliteConnection connection, string databasePath, int oldVersion, StorageOptions options, IClock clock)
    {
        if (options.BackupsKeep == 0)
        {
            return;
        }

        string directory = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(databasePath))!, "backups");
        Directory.CreateDirectory(directory);
        string stamp = clock.UtcNow.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        string target = Path.Combine(directory, $"data.v{oldVersion}.{stamp}.db");
        var csb = new SqliteConnectionStringBuilder { DataSource = target, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false };
        using (var copy = new SqliteConnection(csb.ToString()))
        {
            copy.Open();
            connection.BackupDatabase(copy);
        }

        // Старшие копии (по метке времени в имени) удаляются сверх лимита.
        string[] old = [.. Directory.GetFiles(directory, "data.v*.db").OrderByDescending(f => Path.GetFileName(f).Split('.')[^2], StringComparer.Ordinal)];
        foreach (string file in old.Skip(options.BackupsKeep))
        {
            File.Delete(file);
        }
    }

    private static int ScalarInt(SqliteConnection connection, string sql)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static void Execute(SqliteConnection connection, SqliteTransaction tx, string sql)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
