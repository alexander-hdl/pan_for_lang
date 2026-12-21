using PenForLang.Core.Config;

namespace PenForLang.Infrastructure.Storage;

/// <summary>Настройки хранилища из <c>content/config/storage.json</c> (ключи <c>storage.*</c>).</summary>
public sealed record StorageOptions
{
    /// <summary>Ключ конфигурации: ожидание занятой базы, мс.</summary>
    public const string BusyTimeoutKey = "storage.busyTimeoutMs";
    /// <summary>Ключ конфигурации: число хранимых копий.</summary>
    public const string BackupsKeepKey = "storage.backupsKeep";

    /// <summary>Сколько миллисекунд ждать освобождения занятой базы (<c>PRAGMA busy_timeout</c>), не меньше 0.</summary>
    public required int BusyTimeoutMs { get; init; }

    /// <summary>Сколько копий <c>backups/data.v*.db</c> хранить; старшие удаляются, не меньше 0.</summary>
    public required int BackupsKeep { get; init; }

    /// <exception cref="ConfigException">Ключа нет, у него не тот тип или значение вне допустимого.</exception>
    public static StorageOptions FromSnapshot(ConfigSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var issues = new List<string>();
        int busy = Read(snapshot, BusyTimeoutKey, issues);
        int keep = Read(snapshot, BackupsKeepKey, issues);
        return issues.Count > 0 ? throw new ConfigException(issues) : new StorageOptions { BusyTimeoutMs = busy, BackupsKeep = keep };
    }

    private static int Read(ConfigSnapshot snapshot, string key, List<string> issues)
    {
        try
        {
            int value = snapshot.GetInt(key);
            if (value < 0)
            {
                issues.Add($"{key}: must not be negative");
            }

            return value;
        }
        catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException or FormatException)
        {
            issues.Add($"{key}: {ex.Message}");
            return 0;
        }
    }
}
