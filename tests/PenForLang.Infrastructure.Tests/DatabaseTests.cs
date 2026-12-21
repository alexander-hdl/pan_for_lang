using Microsoft.Data.Sqlite;
using PenForLang.Application.Storage;
using PenForLang.Core;
using PenForLang.Core.Config;
using PenForLang.Infrastructure.Storage;
using PenForLang.Learner;
using PenForLang.Testing;

namespace PenForLang.Infrastructure.Tests;

public class DatabaseTests
{
    private static readonly int LatestVersion = MigrationScript.Embedded()[^1].Version;

    [Fact]
    public void FreshDatabase_HasAllTables_VersionAndPragmas()
    {
        using var db = new TempDb();
        using (Support.Open(db))
        {
        }

        Assert.Equal(LatestVersion, Support.ScalarInt(db, "PRAGMA user_version"));
        Assert.Equal(LatestVersion, Support.ScalarInt(db, "SELECT COUNT(*) FROM schema_migrations"));
        foreach (string table in new[] { "profiles", "sessions", "attempts", "item_state", "card_state", "pause_stats" })
        {
            Assert.Equal(1, Support.ScalarInt(db, $"SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = '{table}'"));
        }

        Assert.Equal("wal", Support.ScalarText(db, "PRAGMA journal_mode"));
    }

    [Fact]
    public void OpenDatabase_HasForeignKeysOn_AndSynchronousNormal()
    {
        using var db = new TempDb();
        using SqliteProgressDatabase database = Support.Open(db);
        using IProgressTransaction tx = database.Begin();
        // Внешний ключ действует: занятие несуществующего ученика не пишется.
        Assert.IsType<SqliteException>(Assert.Throws<StorageException>(() => tx.Sessions.Start(999, new NewSession("regular", Support.Day0, "none", "h", 0, "{}"))).InnerException);
    }

    [Fact]
    public void MigrationChecksums_AreStored_AndStable()
    {
        using var db = new TempDb();
        using (Support.Open(db))
        {
        }

        foreach (MigrationScript script in MigrationScript.Embedded())
        {
            Assert.Equal(script.Checksum, Support.ScalarText(db, $"SELECT checksum FROM schema_migrations WHERE version = {script.Version}"));
        }

        // CRLF и LF дают одну сумму: git может сменить концы строк.
        Assert.Equal(MigrationScript.Hash("a\nb"), MigrationScript.Hash("a\r\nb"));
    }

    [Fact]
    public void Reopen_KeepsData_AndDoesNotReapplyMigrations()
    {
        using var db = new TempDb();
        long profile;
        using (SqliteProgressDatabase first = Support.Open(db))
        using (IProgressTransaction tx = first.Begin())
        {
            profile = Support.NewProfile(tx);
            tx.Commit();
        }

        using SqliteProgressDatabase second = Support.Open(db);
        using IProgressTransaction read = second.Begin();
        StoredProfile? stored = read.Profiles.Get(profile);
        Assert.NotNull(stored);
        Assert.Equal("Тест", stored.DisplayName);
        Assert.Equal(LatestVersion, Support.ScalarInt(db, "SELECT COUNT(*) FROM schema_migrations"));
    }

    [Fact]
    public void MigrationV1ToV2_KeepsExistingRows_AndAddsColumns()
    {
        using var db = new TempDb();
        using (Support.Open(db, maxVersion: 1))
        {
            Assert.Equal(1, Support.ScalarInt(db, "PRAGMA user_version"));
        }

        Support.Raw(db, "INSERT INTO profiles (id, display_name, avatar_key, teach_style, print_style, pack_id, created_at) VALUES (1, 'Аня', 'cat', 'cursive', 'print', 'p', '2026-03-02T08:00:00.000Z')");
        Support.Raw(db, "INSERT INTO item_state (profile_id, item_id, status, support_level) VALUES (1, 'letter/zaner-bloser/a', 'learning', 'L2')");
        const int itemsBefore = 1;

        // Версия 1 ещё без колонок V0002.
        Assert.Equal(0, Support.ScalarInt(db, "SELECT COUNT(*) FROM pragma_table_info('item_state') WHERE name = 'good_in_row'"));

        using (SqliteProgressDatabase v2 = Support.Open(db))
        {
            using IProgressTransaction tx = v2.Begin();
            ItemProgress? item = tx.Items.Get(1, new ItemId("letter/zaner-bloser/a"));
            Assert.NotNull(item);
            Assert.Equal(PenForLang.Learner.MasteryStatus.Learning, item.Status);
            Assert.Equal(PenForLang.Core.SupportLevel.L2, item.Support.Level);
            Assert.Equal(0, item.Support.GoodInRow);
        }

        Assert.Equal(LatestVersion, Support.ScalarInt(db, "PRAGMA user_version"));
        Assert.Equal(itemsBefore, Support.ScalarInt(db, "SELECT COUNT(*) FROM item_state"));
        Assert.Equal(1, Support.ScalarInt(db, "SELECT COUNT(*) FROM pragma_table_info('item_state') WHERE name = 'good_in_row'"));
    }

    [Fact]
    public void MigrationOfExistingDatabase_MakesBackupBeforeApplying()
    {
        using var db = new TempDb();
        using (Support.Open(db, maxVersion: 1))
        {
        }

        Assert.False(Directory.Exists(db.BackupsDirectory));   // свежая база копии не требует
        using (Support.Open(db))
        {
        }

        string[] backups = Directory.GetFiles(db.BackupsDirectory);
        string backup = Assert.Single(backups);
        Assert.StartsWith("data.v1.20260302T080000Z", Path.GetFileName(backup), StringComparison.Ordinal);
    }

    [Fact]
    public void Backups_AreTrimmedToConfiguredCount()
    {
        using var db = new TempDb();
        Directory.CreateDirectory(db.BackupsDirectory);
        foreach (string stamp in new[] { "20250101T000000Z", "20250102T000000Z", "20250103T000000Z", "20250104T000000Z" })
        {
            File.WriteAllText(Path.Combine(db.BackupsDirectory, $"data.v1.{stamp}.db"), "x");
        }

        using (Support.Open(db, maxVersion: 1))
        {
        }

        using (Support.Open(db))
        {
        }

        string[] names = [.. Directory.GetFiles(db.BackupsDirectory).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal)];
        Assert.Equal(Support.Options.BackupsKeep, names.Length);
        Assert.DoesNotContain(names, n => n.Contains("20250101", StringComparison.Ordinal));
        Assert.Contains(names, n => n.Contains("20260302", StringComparison.Ordinal));
    }

    [Fact]
    public void DatabaseFromTheFuture_IsRefused_WithoutChangingTheFile()
    {
        using var db = new TempDb();
        using (Support.Open(db))
        {
        }

        using (var raw = new SqliteConnection($"Data Source={db.FilePath};Pooling=False"))
        {
            raw.Open();
            using SqliteCommand c = raw.CreateCommand();
            c.CommandText = "PRAGMA user_version = " + (LatestVersion + 5);
            c.ExecuteNonQuery();
        }

        byte[] before = File.ReadAllBytes(db.FilePath);
        StorageException ex = Assert.Throws<StorageException>(() => Support.Open(db));
        Assert.Contains("newer", ex.Message, StringComparison.Ordinal);
        Assert.Equal(before, File.ReadAllBytes(db.FilePath));
    }

    [Fact]
    public void ChangedMigrationScript_IsRefused()
    {
        using var db = new TempDb();
        using (Support.Open(db))
        {
        }

        var tampered = MigrationScript.Embedded().Select(s => s.Version == 1 ? s with { Sql = s.Sql + "\n-- changed" } : s).ToList();
        StorageException ex = Assert.Throws<StorageException>(() => Support.Open(db, scripts: tampered));
        Assert.Contains("checksum", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FailingMigration_RollsBackEverything_AndKeepsOldVersion()
    {
        using var db = new TempDb();
        using (Support.Open(db, maxVersion: 1))
        {
        }

        List<MigrationScript> scripts =
        [
            .. MigrationScript.Embedded().Where(s => s.Version == 1),
            new MigrationScript(2, "broken", "ALTER TABLE profiles ADD COLUMN extra TEXT; SELECT * FROM no_such_table;"),
        ];
        Assert.Throws<StorageException>(() => Support.Open(db, scripts: scripts));
        Assert.Equal(1, Support.ScalarInt(db, "PRAGMA user_version"));
        Assert.Equal(0, Support.ScalarInt(db, "SELECT COUNT(*) FROM pragma_table_info('profiles') WHERE name = 'extra'"));
        Assert.Equal(1, Support.ScalarInt(db, "SELECT COUNT(*) FROM schema_migrations"));
    }

    [Fact]
    public void AttemptWithoutSession_IsNotWritten_ForeignKeys()
    {
        using var db = new TempDb();
        using SqliteProgressDatabase database = Support.Open(db);
        using IProgressTransaction tx = database.Begin();
        long profile = Support.NewProfile(tx);
        StoredAttemptRecord attempt = EndToEndSupport.Attempt(new ItemId("letter/zaner-bloser/a"), Support.Day0, PenForLang.Core.SupportLevel.L2, 0);
        Assert.IsType<SqliteException>(Assert.Throws<StorageException>(() => tx.Attempts.Insert(profile, 12345, attempt)).InnerException);
        Assert.Equal(0, tx.Attempts.Count(profile));
    }

    [Fact]
    public void CardWithoutItemState_IsNotWritten_ForeignKeys()
    {
        using var db = new TempDb();
        using SqliteProgressDatabase database = Support.Open(db);
        using IProgressTransaction tx = database.Begin();
        long profile = Support.NewProfile(tx);
        var card = PenForLang.Learner.CardState.New(new ItemId("letter/zaner-bloser/a"), PenForLang.Learner.CardKind.WriteSoundCursive, Support.Day0);
        Assert.IsType<SqliteException>(Assert.Throws<StorageException>(() => tx.Cards.Save(profile, card)).InnerException);
    }

    [Fact]
    public void StorageOptions_ComeFromRealConfig_AndRejectBadValues()
    {
        StorageOptions options = StorageOptions.FromSnapshot(Support.RealSnapshot());
        Assert.Equal(5000, options.BusyTimeoutMs);
        Assert.Equal(5, options.BackupsKeep);

        ConfigSnapshot bad = ConfigSnapshot.FromRawValues([new("storage.busyTimeoutMs", "-1"), new("storage.backupsKeep", "\"x\"")]);
        ConfigException ex = Assert.Throws<ConfigException>(() => StorageOptions.FromSnapshot(bad));
        Assert.Contains("storage.busyTimeoutMs", ex.Message, StringComparison.Ordinal);
        Assert.Contains("storage.backupsKeep", ex.Message, StringComparison.Ordinal);
    }
}
