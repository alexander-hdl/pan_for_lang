using PenForLang.Application.Storage;
using PenForLang.Core;
using PenForLang.Learner;
using PenForLang.Testing;

namespace PenForLang.Infrastructure.Tests;

/// <summary>
/// Контракт портов <c>Application.Storage</c>: один набор ожиданий, который выполняют и SQLite, и эталон в памяти
/// (<see cref="InMemoryProgressDatabase"/>). Если эталон разойдётся с базой, сквозное сравнение «память против SQLite» перестанет что-либо доказывать.
/// </summary>
public abstract class ProgressPortContractTests
{
    private static readonly ItemId A = new("letter/zaner-bloser/a");
    private static readonly ItemId I = new("letter/zaner-bloser/i");

    /// <summary>Создаёт пустую базу; <paramref name="cleanup"/> вызывается в конце теста.</summary>
    private protected abstract IProgressDatabase Create(out IDisposable cleanup);

    private static StoredAttemptRecord Attempt(ItemId item, AttemptOutcome outcome, bool measurementOnly = false) =>
        new(EndToEndSupport.Attempt(item, Support.Day0, SupportLevel.L4, 0).Facts with { Outcome = outcome, MeasurementOnly = measurementOnly },
            new AttemptStatusExtras { Mode = AttemptMode.Memory });

    [Fact]
    public void Ids_start_from_one_and_profiles_come_back()
    {
        using IProgressDatabase db = Create(out IDisposable cleanup);
        using (cleanup)
        {
            using IProgressTransaction tx = db.Begin();
            Assert.Null(tx.Profiles.FirstOrDefault());
            long p1 = Support.NewProfile(tx);
            long p2 = Support.NewProfile(tx);
            Assert.Equal([1L, 2L], [p1, p2]);
            Assert.Equal(1, tx.Profiles.FirstOrDefault()!.Id);
            Assert.Equal("fox", tx.Profiles.Get(p2)!.AvatarKey);
            Assert.Null(tx.Profiles.Get(99));
        }
    }

    [Fact]
    public void Session_end_count_on_date_and_unknown_session()
    {
        using IProgressDatabase db = Create(out IDisposable cleanup);
        using (cleanup)
        {
            using IProgressTransaction tx = db.Begin();
            long profile = Support.NewProfile(tx);
            long s1 = Support.NewSession(tx, profile, Support.Day0);
            Support.NewSession(tx, profile, Support.Day0);
            Support.NewSession(tx, profile, Support.Day0.AddDays(1));
            Assert.Equal(2, tx.Sessions.CountOnDate(profile, Support.Day0));
            Assert.Null(tx.Sessions.Get(s1)!.EndReason);
            tx.Sessions.End(s1, "done", null);
            Assert.Equal("done", tx.Sessions.Get(s1)!.EndReason);
            Assert.NotNull(tx.Sessions.Get(s1)!.EndedAt);
            Assert.Throws<StorageException>(() => tx.Sessions.End(777, "x", null));
        }
    }

    [Fact]
    public void Attempt_for_a_missing_session_or_profile_is_a_storage_exception()
    {
        using IProgressDatabase db = Create(out IDisposable cleanup);
        using (cleanup)
        {
            using IProgressTransaction tx = db.Begin();
            long profile = Support.NewProfile(tx);
            long session = Support.NewSession(tx, profile);
            StorageException noSession = Assert.Throws<StorageException>(() => tx.Attempts.Insert(profile, session + 50, Attempt(A, AttemptOutcome.Correct)));
            Assert.Equal(StorageKeys.Constraint, noSession.Message);
            Assert.Throws<StorageException>(() => tx.Attempts.Insert(profile + 50, session, Attempt(A, AttemptOutcome.Correct)));
        }
    }

    [Fact]
    public void Attempts_history_count_and_recent_outcomes_window()
    {
        using IProgressDatabase db = Create(out IDisposable cleanup);
        using (cleanup)
        {
            using IProgressTransaction tx = db.Begin();
            long profile = Support.NewProfile(tx);
            long session = Support.NewSession(tx, profile);
            long a1 = tx.Attempts.Insert(profile, session, Attempt(A, AttemptOutcome.Correct));
            tx.Attempts.Insert(profile, session, Attempt(I, AttemptOutcome.Wrong));
            tx.Attempts.Insert(profile, session, Attempt(A, AttemptOutcome.NotApplicable));
            tx.Attempts.Insert(profile, session, Attempt(A, AttemptOutcome.Slow, measurementOnly: true));
            long a5 = tx.Attempts.Insert(profile, session, Attempt(A, AttemptOutcome.Slow));
            Assert.Equal([1L, 5L], [a1, a5]);
            Assert.Equal(5, tx.Attempts.Count(profile));
            Assert.Equal([1L, 3L, 4L, 5L], tx.Attempts.History(profile, A).Select(a => a.Id));
            Assert.Equal(AttemptOutcome.Wrong, tx.Attempts.Get(2)!.Record.Facts.Outcome);
            Assert.Null(tx.Attempts.Get(9));
            // «Не применимо» и пробные попытки в окно не входят; порядок — по возрастанию номера.
            Assert.Equal([AttemptOutcome.Correct, AttemptOutcome.Wrong, AttemptOutcome.Slow], tx.Attempts.RecentOutcomes(profile, 10));
            Assert.Equal([AttemptOutcome.Wrong, AttemptOutcome.Slow], tx.Attempts.RecentOutcomes(profile, 2));
            Assert.Empty(tx.Attempts.RecentOutcomes(profile, 0));
        }
    }

    [Fact]
    public void Items_and_cards_are_replaced_and_ordered_and_card_needs_its_item()
    {
        using IProgressDatabase db = Create(out IDisposable cleanup);
        using (cleanup)
        {
            using IProgressTransaction tx = db.Begin();
            long profile = Support.NewProfile(tx);
            Assert.Throws<StorageException>(() => tx.Cards.Save(profile, CardState.New(A, CardKind.WriteSoundCursive, Support.Day0)));
            tx.Items.Save(profile, ItemProgress.New(I, SupportLevel.L4));
            tx.Items.Save(profile, ItemProgress.New(A, SupportLevel.L4));
            tx.Items.Save(profile, ItemProgress.New(A, SupportLevel.L4) with { DemoShown = true });
            Assert.Equal([A, I], tx.Items.All(profile).Select(i => i.Item));
            Assert.True(tx.Items.Get(profile, A)!.DemoShown);
            Assert.Null(tx.Items.Get(profile, new ItemId("letter/zaner-bloser/z")));

            tx.Cards.Save(profile, CardState.New(I, CardKind.WriteSoundCursive, Support.Day0.AddDays(5)));
            tx.Cards.Save(profile, CardState.New(A, CardKind.WriteSoundCursive, Support.Day0.AddDays(2)));
            tx.Cards.Save(profile, CardState.New(A, CardKind.WriteSoundCursive, Support.Day0.AddDays(3)));
            Assert.Equal([A, I], tx.Cards.All(profile).Select(c => c.Item));
            Assert.Equal(Support.Day0.AddDays(3), tx.Cards.Get(profile, A, CardKind.WriteSoundCursive)!.DueOn);
            Assert.Equal([A], tx.Cards.Due(profile, Support.Day0.AddDays(4)).Select(c => c.Item));
            Assert.Equal(2, tx.Cards.Due(profile, Support.Day0.AddDays(5)).Count);
        }
    }

    [Fact]
    public void Pauses_roundtrip_and_empty_ledger_clears()
    {
        using IProgressDatabase db = Create(out IDisposable cleanup);
        using (cleanup)
        {
            PauseLedgerConfig config = LearningDriver.PauseConfig(Support.RealSnapshot());
            using IProgressTransaction tx = db.Begin();
            long profile = Support.NewProfile(tx);
            PauseLedger ledger = PauseLedger.Create(config).Add(PauseKind.Letter, [500, 700]).Add(PauseKind.Word, [1200]);
            tx.Pauses.Save(profile, ledger, Support.Day0);
            PauseLedger back = tx.Pauses.Load(profile, config);
            Assert.Equal(ledger.Samples(PauseKind.Letter), back.Samples(PauseKind.Letter));
            Assert.Equal(ledger.Summary(PauseKind.Word), back.Summary(PauseKind.Word));
            tx.Pauses.Save(profile, PauseLedger.Create(config), Support.Day0);
            Assert.Empty(tx.Pauses.Load(profile, config).Samples(PauseKind.Letter));
        }
    }

    [Fact]
    public void Commit_persists_and_dispose_without_commit_rolls_back_including_ids()
    {
        using IProgressDatabase db = Create(out IDisposable cleanup);
        using (cleanup)
        {
            using (IProgressTransaction tx = db.Begin())
            {
                Support.NewProfile(tx);
                tx.Commit();
            }

            using (IProgressTransaction tx = db.Begin())
            {
                Support.NewProfile(tx);
                Assert.Equal(2, tx.Profiles.Get(2)!.Id);
            }

            using IProgressTransaction read = db.Begin();
            Assert.Null(read.Profiles.Get(2));
            Assert.Equal(2, Support.NewProfile(read));   // номер откатанной вставки свободен снова
            Assert.Equal(StorageKeys.TransactionOpen, Assert.Throws<StorageException>(() => db.Begin()).Message);
        }
    }
}

public sealed class SqliteProgressPortContractTests : ProgressPortContractTests
{
    private protected override IProgressDatabase Create(out IDisposable cleanup)
    {
        var file = new TempDb();
        var db = Support.Open(file);
        cleanup = new Cleanup(db, file);
        return db;
    }

    private sealed class Cleanup(IDisposable db, TempDb file) : IDisposable
    {
        public void Dispose()
        {
            db.Dispose();
            file.Dispose();
        }
    }
}

public sealed class InMemoryProgressPortContractTests : ProgressPortContractTests
{
    private protected override IProgressDatabase Create(out IDisposable cleanup)
    {
        cleanup = new Nothing();
        return new InMemoryProgressDatabase(Support.Clock());
    }

    private sealed class Nothing : IDisposable
    {
        public void Dispose()
        {
        }
    }
}
