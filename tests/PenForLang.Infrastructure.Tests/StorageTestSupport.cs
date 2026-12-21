using Microsoft.Data.Sqlite;
using PenForLang.Application.Storage;
using PenForLang.Core;
using PenForLang.Core.Config;
using PenForLang.Infrastructure.Storage;
using PenForLang.Learner;
using PenForLang.Testing;

namespace PenForLang.Infrastructure.Tests;

/// <summary>Временный каталог с базой: после теста удаляется целиком (вместе с -wal, -shm и backups).</summary>
internal sealed class TempDb : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "pfl-r4-" + Path.GetRandomFileName());

    public TempDb()
    {
        Directory.CreateDirectory(_directory);
        FilePath = Path.Combine(_directory, "data.db");
    }

    public string FilePath { get; }

    public string BackupsDirectory => Path.Combine(_directory, "backups");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, recursive: true);
    }
}

internal static class Support
{
    public static readonly StorageOptions Options = new() { BusyTimeoutMs = 1000, BackupsKeep = 3 };

    public static readonly DateOnly Day0 = new(2026, 3, 2);

    public static FakeClock Clock() => new(new DateTimeOffset(2026, 3, 2, 8, 0, 0, TimeSpan.Zero));

    public static SqliteProgressDatabase Open(TempDb db, IClock? clock = null, IReadOnlyList<MigrationScript>? scripts = null, int? maxVersion = null) =>
        SqliteProgressDatabase.Open(db.FilePath, Options, clock ?? Clock(), scripts, maxVersion);

    public static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "PenForLang.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("PenForLang.sln not found above the test binaries.");
    }

    public static ConfigSnapshot RealSnapshot()
    {
        var source = new InMemoryContentSource();
        foreach (string file in Directory.GetFiles(Path.Combine(RepoRoot(), "content", "config"), "*.json"))
        {
            source.Add("config/" + Path.GetFileName(file), File.ReadAllText(file));
        }

        return ConfigLoader.Load(source);
    }

    public static long NewProfile(IProgressTransaction tx) =>
        tx.Profiles.Create(new NewProfile("Тест", "fox", "cursive", "print", "en-block1"));

    public static long NewSession(IProgressTransaction tx, long profileId, DateOnly? date = null) =>
        tx.Sessions.Start(profileId, new NewSession("regular", date ?? Day0, "none", "hash", 0, "{}"));

    public static void Raw(TempDb db, string sql)
    {
        using var c = new SqliteConnection($"Data Source={db.FilePath};Pooling=False");
        c.Open();
        using SqliteCommand cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    public static int ScalarInt(TempDb db, string sql)
    {
        using var c = new SqliteConnection($"Data Source={db.FilePath};Pooling=False");
        c.Open();
        using SqliteCommand cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt32(cmd.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    public static string ScalarText(TempDb db, string sql)
    {
        using var c = new SqliteConnection($"Data Source={db.FilePath};Pooling=False");
        c.Open();
        using SqliteCommand cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToString(cmd.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture)!;
    }
}
