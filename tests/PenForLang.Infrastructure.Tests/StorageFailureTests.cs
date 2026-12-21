using System.Text.Json;
using Microsoft.Data.Sqlite;
using PenForLang.Application.Lesson;
using PenForLang.Application.Storage;
using PenForLang.Core;
using PenForLang.Infrastructure.Storage;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;
using PenForLang.Testing;

namespace PenForLang.Infrastructure.Tests;

/// <summary>База-обёртка: на заданном по счёту Commit бросает <see cref="StorageException"/> и не фиксирует (Dispose откатывает), как при сбое диска.</summary>
internal sealed class FailingCommitDatabase(IProgressDatabase inner, Func<IProgressDatabase, string> snapshot) : IProgressDatabase
{
    public int Commits { get; private set; }

    /// <summary>Номер Commit (по общему счёту), который должен упасть.</summary>
    public int FailOnCommit { get; set; } = int.MaxValue;

    /// <summary>Снимок состояния базы на момент начала транзакции, чей Commit упал.</summary>
    public string? SnapshotBeforeFailedTransaction { get; private set; }

    public IProgressTransaction Begin()
    {
        string before = snapshot(inner);
        return new Tx(this, inner.Begin(), before);
    }

    public void Dispose() => inner.Dispose();

    private sealed class Tx(FailingCommitDatabase owner, IProgressTransaction tx, string before) : IProgressTransaction
    {
        public IProfileRepository Profiles => tx.Profiles;

        public ISessionRepository Sessions => tx.Sessions;

        public IAttemptRepository Attempts => tx.Attempts;

        public IItemStateRepository Items => tx.Items;

        public ICardRepository Cards => tx.Cards;

        public IPauseRepository Pauses => tx.Pauses;

        public void Commit()
        {
            owner.Commits++;
            if (owner.Commits == owner.FailOnCommit)
            {
                owner.SnapshotBeforeFailedTransaction = before;
                throw new StorageException(StorageKeys.Failed);
            }

            tx.Commit();
        }

        public void Dispose() => tx.Dispose();
    }
}

public class StorageFailureTests
{
    private static string Snapshot(IProgressDatabase db, long profileId)
    {
        PenForLang.Core.Config.ConfigSnapshot config = Support.RealSnapshot();
        using IProgressTransaction tx = db.Begin();
        PauseLedger pauses = tx.Pauses.Load(profileId, LearningDriver.PauseConfig(config));
        return JsonSerializer.Serialize(new
        {
            Items = tx.Items.All(profileId),
            Cards = tx.Cards.All(profileId),
            Attempts = tx.Attempts.Count(profileId),
            Pauses = Enum.GetValues<PauseKind>().Select(k => pauses.Samples(k).ToArray()).ToArray(),
        });
    }

    private static async Task<int> RunUntilFailureAsync(LessonRig rig, LessonSession session)
    {
        int run = 0;
        while (session.NextTask() is { } task)
        {
            await session.RunTaskAsync(task, rig.Host, CancellationToken.None);
            Assert.True(++run < 200, "the lesson does not terminate");
        }

        return run;
    }

    private static void AssertFailedSession(LessonRig rig, LessonSession session, LessonSummary summary, int attemptsInDb)
    {
        Assert.Equal(LessonStatus.Failed, session.Status);
        Assert.Equal("lesson.save.failed", session.ErrorKey);
        Assert.Null(session.NextTask());
        Assert.Equal("lesson.save.failed", summary.ErrorKey);
        Assert.Equal(LessonSession.FailedReason, summary.EndReason);
        Assert.Equal(attemptsInDb, summary.AttemptsRecorded);
        Assert.Single(rig.Log.Entries, e => e.Key == "lesson.save.failed");
    }

    [Fact]
    public async Task Failed_commit_rolls_back_the_attempt_and_the_session_becomes_Failed()
    {
        using var rig = new LessonRig();
        FailingCommitDatabase wrapper = null!;
        rig.UseDatabase(db => wrapper = new FailingCommitDatabase(db, d => Snapshot(d, rig.ProfileId)));
        LessonSession session = rig.Service.StartSession(rig.ProfileId, LessonRig.Day0);
        wrapper.FailOnCommit = wrapper.Commits + 4;   // несколько записей проходят, затем Commit падает

        int tasksRun = await RunUntilFailureAsync(rig, session);
        LessonSummary summary = await session.FinishAsync("completed");

        Assert.NotNull(wrapper.SnapshotBeforeFailedTransaction);
        Assert.Equal(wrapper.SnapshotBeforeFailedTransaction, Snapshot(rig.RawDatabase, rig.ProfileId));   // как до попытки: ни полупопытки, ни карточки
        Assert.True(summary.AttemptsRecorded >= 1, "some attempts were saved before the failure");
        AssertFailedSession(rig, session, summary, summary.AttemptsRecorded);
        Assert.True(tasksRun < session.Plan.Tasks.Count, "the lesson stopped before the end of the plan");
        using IProgressTransaction tx = rig.RawDatabase.Begin();
        Assert.Equal(summary.AttemptsRecorded, tx.Attempts.Count(rig.ProfileId));
        Assert.Equal("failed", tx.Sessions.Get(session.SessionId)!.EndReason);   // закрытие занятия записалось отдельной транзакцией
        await Assert.ThrowsAsync<LessonFailedException>(() => session.RunTaskAsync(session.Plan.Tasks[0], rig.Host, CancellationToken.None));
    }

    [Fact]
    public async Task Broken_real_sqlite_rolls_back_the_attempt_and_the_session_becomes_Failed()
    {
        using var rig = new LessonRig();
        LessonSession session = rig.Service.StartSession(rig.ProfileId, LessonRig.Day0);
        TaskSpec first = session.NextTask()!;
        await session.RunTaskAsync(first, rig.Host, CancellationToken.None);   // E01: демонстрация, попыток нет, item_state записан
        string before = Snapshot(rig.RawDatabase, rig.ProfileId);

        // Настоящий сбой: таблицы паузы нет, поэтому попытка, элемент и карточка уже записаны в транзакцию, когда она падает на Pauses.Save.
        Support.Raw(rig.File, "DROP TABLE pause_stats");
        int guard = 0;
        while (session.NextTask() is { } task)
        {
            await session.RunTaskAsync(task, rig.Host, CancellationToken.None);
            Assert.True(++guard < 50);
        }

        LessonSummary summary = await session.FinishAsync("completed");

        AssertFailedSession(rig, session, summary, 0);
        using IProgressTransaction tx = rig.RawDatabase.Begin();
        Assert.Equal(0, tx.Attempts.Count(rig.ProfileId));
        Assert.Empty(tx.Cards.All(rig.ProfileId));
        Assert.Equal("failed", tx.Sessions.Get(session.SessionId)!.EndReason);
        Assert.NotEmpty(before);
    }

    [Fact]
    public async Task Failed_finish_does_not_throw_and_is_visible_in_the_summary()
    {
        using var rig = new LessonRig();
        FailingCommitDatabase wrapper = null!;
        rig.UseDatabase(db => wrapper = new FailingCommitDatabase(db, _ => string.Empty));
        LessonSession session = rig.Service.StartSession(rig.ProfileId, LessonRig.Day0);
        await RunUntilFailureAsync(rig, session);
        Assert.Equal(LessonStatus.Active, session.Status);
        wrapper.FailOnCommit = wrapper.Commits + 1;   // сам Finish не записывается

        LessonSummary summary = await session.FinishAsync("completed");

        Assert.Equal(LessonStatus.Failed, session.Status);
        Assert.Equal("lesson.save.failed", summary.ErrorKey);
        Assert.Equal("failed", summary.EndReason);
        Assert.Same(summary, await session.FinishAsync("completed"));
    }

    [Fact]
    public async Task Normal_lesson_ends_Finished_without_error()
    {
        using var rig = new LessonRig();
        (_, LessonSummary summary, LessonSession session) = await rig.RunAsync(LessonRig.Day0);
        Assert.Equal(LessonStatus.Finished, session.Status);
        Assert.Null(summary.ErrorKey);
        Assert.Equal(0, summary.FactsFailedCount);
        Assert.Null(session.NextTask());
    }

    [Fact]
    public async Task Facts_failure_is_counted_in_the_summary_and_is_not_a_storage_failure()
    {
        using var rig = new LessonRig();
        rig.Evaluator.MismatchWhen = t => t.ExerciseCode == "E03";

        (IReadOnlyList<TaskSpec> tasks, LessonSummary summary, LessonSession session) = await rig.RunAsync(LessonRig.Day0);

        int e03 = tasks.Count(t => t.ExerciseCode == "E03");
        Assert.True(e03 > 0);
        Assert.True(summary.FactsFailedCount >= e03, $"counted {summary.FactsFailedCount}, E03 runs {e03}");
        Assert.Equal(LessonStatus.Finished, session.Status);
        Assert.Null(summary.ErrorKey);
        Assert.Equal("completed", summary.EndReason);
        Assert.Equal(summary.FactsFailedCount, rig.Log.Entries.Count(e => e.Key == "lesson.facts.failed"));   // по одной записи на попытку
        Assert.DoesNotContain(rig.Log.Entries, e => e.Key == "lesson.save.failed");
    }

    [Fact]
    public void Sqlite_errors_in_repositories_are_storage_exceptions_with_the_original_inside()
    {
        using var file = new TempDb();
        using SqliteProgressDatabase db = Support.Open(file);
        using IProgressTransaction tx = db.Begin();
        long profile = Support.NewProfile(tx);
        long session = Support.NewSession(tx, profile);

        StorageException ex = Assert.Throws<StorageException>(() =>
            tx.Attempts.Insert(profile, session + 100, EndToEndSupport.Attempt(new ItemId("letter/zaner-bloser/a"), Support.Day0, SupportLevel.L4, 0)));

        Assert.Equal(StorageKeys.Constraint, ex.Message);
        Assert.IsType<SqliteException>(ex.InnerException);
    }

    [Theory]
    [InlineData(5, StorageKeys.Busy)]
    [InlineData(6, StorageKeys.Busy)]
    [InlineData(19, StorageKeys.Constraint)]
    [InlineData(1, StorageKeys.Failed)]
    public void Sqlite_error_codes_map_to_reason_keys(int code, string key)
    {
        var original = new SqliteException("boom", code);
        StorageException ex = StorageGuard.Wrap(original);
        Assert.Equal(key, ex.Message);
        Assert.Same(original, ex.InnerException);
        Assert.Equal(StorageKeys.Failed, StorageGuard.Wrap(new InvalidOperationException()).Message);
    }

    [Fact]
    public void Begin_failure_is_a_storage_exception_and_does_not_leave_the_slot_taken()
    {
        using var file = new TempDb();
        using SqliteProgressDatabase db = Support.Open(file);
        using IProgressTransaction tx = db.Begin();   // слот занят: второй Begin отказывает ключом, а не падает чужим исключением
        Assert.Equal(StorageKeys.TransactionOpen, Assert.Throws<StorageException>(() => db.Begin()).Message);
        tx.Dispose();
        using IProgressTransaction again = db.Begin();
        Assert.Equal(1, Support.NewProfile(again));
    }

    [Fact]
    public void Dispose_with_failing_rollback_does_not_throw_and_frees_the_database()
    {
        using var file = new TempDb();
        using SqliteProgressDatabase db = Support.Open(file);
        db.RollbackProbe = () => throw new InvalidOperationException("rollback is broken");

        IProgressTransaction tx = db.Begin();
        Support.NewProfile(tx);
        tx.Dispose();   // без Commit: откат падает, но Dispose молчит

        db.RollbackProbe = null;
        using IProgressTransaction next = db.Begin();   // не «транзакция уже открыта»
        Assert.Null(next.Profiles.FirstOrDefault());     // и неподтверждённое не сохранилось
        tx.Dispose();   // повторный Dispose безопасен
    }
}
