using System.Collections.Immutable;
using PenForLang.Application.Storage;
using PenForLang.Core;
using PenForLang.Core.Config;
using PenForLang.Infrastructure.Storage;
using PenForLang.Learner;
using PenForLang.Testing;

namespace PenForLang.Infrastructure.Tests;

public class ProgressStoreTests
{
    private static readonly ItemId A = new("letter/zaner-bloser/a");
    private static readonly ItemId I = new("letter/zaner-bloser/i");
    private static readonly ItemId T = new("letter/zaner-bloser/t");

    /// <summary>Попытки одного занятия: три буквы по кругу, часть ошибок, часть без процесса, одна с подсказкой.</summary>
    private static List<Script> SessionScript(DateOnly date, int rounds, int offset)
    {
        var list = new List<Script>();
        ItemId[] letters = [A, I, T];
        for (int r = 0; r < rounds; r++)
        {
            foreach (ItemId letter in letters)
            {
                int n = r + offset + Array.IndexOf(letters, letter);
                bool wrong = n % 7 == 3;
                bool processBad = n % 5 == 4;
                list.Add(new Script(
                    letter, date,
                    wrong ? AttemptOutcome.Wrong : n % 4 == 1 ? AttemptOutcome.Slow : AttemptOutcome.Correct,
                    !processBad && !wrong,
                    wrong ? 0.3 : 0.75 + (n % 3) * 0.1,
                    [400 + (n * 37 % 900), 250 + (n * 53 % 700), 900 + (n * 11 % 300)],
                    Hint: n % 9 == 8));
            }
        }

        return list;
    }

    [Fact]
    public void EndToEnd_TwoSessionsWithDatabase_EqualRulesInMemory()
    {
        ConfigSnapshot snapshot = Support.RealSnapshot();
        PauseLedgerConfig pauseConfig = LearningDriver.PauseConfig(snapshot);
        FakeClock clock = Support.Clock();
        var driver = new LearningDriver(snapshot, clock.UtcNow);
        DateOnly day2 = Support.Day0.AddDays(2);
        List<Script> session1 = SessionScript(Support.Day0, 8, 0);
        List<Script> session2 = SessionScript(day2, 8, 5);

        // Эталон: те же попытки через правила в памяти, без базы.
        var memory = new MemoryState(pauseConfig, 1);
        foreach (Script s in session1)
        {
            driver.Record(memory, s);
        }

        memory.StartSession(2);
        foreach (Script s in session2)
        {
            driver.Record(memory, s);
        }

        // С базой: каждое занятие — своё соединение (между занятиями база закрывается и открывается заново), каждая попытка — своя транзакция.
        using var db = new TempDb();
        long profile;
        long[] sessions = new long[2];
        using (SqliteProgressDatabase database = Support.Open(db, clock))
        {
            using IProgressTransaction tx = database.Begin();
            profile = Support.NewProfile(tx);
            sessions[0] = Support.NewSession(tx, profile, Support.Day0);
            tx.Commit();
        }

        RunSession(db, clock, driver, pauseConfig, profile, sessions[0], session1);
        using (SqliteProgressDatabase database = Support.Open(db, clock))
        {
            using IProgressTransaction tx = database.Begin();
            tx.Sessions.End(sessions[0], "done", 600000);
            sessions[1] = Support.NewSession(tx, profile, day2);
            tx.Commit();
        }

        Assert.Equal([1L, 2L], sessions);
        RunSession(db, clock, driver, pauseConfig, profile, sessions[1], session2);

        using SqliteProgressDatabase final = Support.Open(db, clock);
        using IProgressTransaction read = final.Begin();
        Assert.Equal(session1.Count + session2.Count, read.Attempts.Count(profile));
        int movedStatuses = 0;
        int movedBoxes = 0;
        foreach (ItemId item in new[] { A, I, T })
        {
            ItemProgress expected = memory.Item(item)!;
            ItemProgress actual = read.Items.Get(profile, item)!;
            Assert.Equal(expected, actual);
            Assert.Equal(memory.Card(item, CardKind.WriteSoundCursive), read.Cards.Get(profile, item, CardKind.WriteSoundCursive));
            Assert.Equal(
                memory.History(item).Select(a => a.ToStatusAttempt() with { Session = null }),
                read.Attempts.History(profile, item).Select(a => a.ToStatusAttempt() with { Session = null }));
            Assert.Equal(
                memory.History(item).Select(a => a.Record.Facts),
                read.Attempts.History(profile, item).Select(a => a.Record.Facts));
            movedStatuses += expected.Status > MasteryStatus.Locked ? 1 : 0;
            movedBoxes += memory.Card(item, CardKind.WriteSoundCursive)!.Box > 0 ? 1 : 0;
        }

        PauseLedger restored = read.Pauses.Load(profile, pauseConfig);
        Assert.Equal(memory.Pauses.Samples(PauseKind.Letter), restored.Samples(PauseKind.Letter));
        Assert.Equal(memory.Pauses.Summary(PauseKind.Letter), restored.Summary(PauseKind.Letter));

        // Тест не вырожден: правила действительно что-то сдвинули (статусы, коробки, опору, окно пауз).
        Assert.True(movedStatuses > 0, "no item left the Locked status");
        Assert.True(movedBoxes > 0, "no card left box 0");
        Assert.Contains(new[] { A, I, T }, item => memory.Item(item)!.Support != new SupportState(SupportLevel.L4));
        Assert.True(restored.Samples(PauseKind.Letter).Length > 20);
    }

    private static void RunSession(TempDb db, FakeClock clock, LearningDriver driver, PauseLedgerConfig pauseConfig, long profile, long session, List<Script> script)
    {
        using SqliteProgressDatabase database = Support.Open(db, clock);
        foreach (Script s in script)
        {
            using IProgressTransaction tx = database.Begin();
            var state = new DbState(tx, profile, session, pauseConfig);
            driver.Record(state, s);
            tx.Pauses.Save(profile, state.Pauses, s.Date);
            tx.Commit();
            clock.Advance(TimeSpan.FromSeconds(20));
        }
    }

    [Fact]
    public void RoundTrip_EveryState_ComesBackEqual_AfterReopen()
    {
        using var db = new TempDb();
        FakeClock clock = Support.Clock();
        PauseLedgerConfig pauseConfig = LearningDriver.PauseConfig(Support.RealSnapshot());
        var item = new ItemProgress
        {
            Item = A,
            Status = MasteryStatus.Stable,
            Support = new SupportState(SupportLevel.L1, MemoryDelayStep: 2, GoodInRow: 3, ProcessErrorsInRow: 1),
            FirstEncounterOn = Support.Day0,
            LastSeen = Support.Day0.AddDays(4),
            StatusChangedAt = clock.UtcNow.AddHours(1),
            DemoShown = true,
            CopyDone = true,
            HistoryCutoffId = 7,
            LastProcessedAttemptId = 12,
            StableSinceAttemptId = 9,
        };
        var card = new CardState(A, CardKind.WriteSoundCursive, 4, Support.Day0.AddDays(9), true, 2, AttemptOutcome.Slow, Support.Day0.AddDays(3));
        var experiments = new ExperimentConditions(["E1", "E2"], new Dictionary<string, string> { ["thresholds.slowBand"] = "0.5" }.ToImmutableDictionary());
        var record = new StoredAttemptRecord(
            new AttemptFacts
            {
                Item = A,
                Card = CardKind.WriteSoundCursive,
                ExerciseCode = "E5",
                Level = SupportLevel.L0,
                LocalDate = Support.Day0,
                Outcome = AttemptOutcome.NotApplicable,
                Selection = AxisOutcome.NotCredited,
                Execution = AxisOutcome.Failed,
                Confidence = Confidence.Low,
                LetterContext = LetterContext.WordFirst,
                PreviousLetter = "t",
                NextLetter = "n",
                ChosenOption = "a",
                Implicit = true,
                MeasurementOnly = true,
                ProcessOk = false,
                LatencyMs = 1234,
                DurationMs = 4321,
                HintUsed = true,
                GaveUp = true,
                Experiments = experiments,
            },
            new AttemptStatusExtras
            {
                Mode = AttemptMode.Dictation,
                Form = 0.42,
                Stop = StopErrorKind.Process,
                CrossAlphabetSubstitution = true,
                PhraseStart = true,
                Pair = "ta",
                AllGraphemesCorrect = true,
                ExtraLifts = 2,
                HeadReviewIntervalDays = 14,
            });
        PauseLedger ledger = PauseLedger.Create(pauseConfig)
            .Add(PauseKind.Letter, [500, 700, 650]).Add(PauseKind.Word, [1200, 1500]).Add(PauseKind.Phrase, [2000]);
        long profile;
        long attemptId;

        using (SqliteProgressDatabase first = Support.Open(db, clock))
        using (IProgressTransaction tx = first.Begin())
        {
            profile = Support.NewProfile(tx);
            long session = Support.NewSession(tx, profile);
            tx.Items.Save(profile, item);
            tx.Cards.Save(profile, card);
            attemptId = tx.Attempts.Insert(profile, session, record);
            tx.Pauses.Save(profile, ledger, Support.Day0);
            tx.Commit();
        }

        using SqliteProgressDatabase second = Support.Open(db, clock);
        using IProgressTransaction read = second.Begin();
        Assert.Equal(item, read.Items.Get(profile, A));
        Assert.Equal(card, read.Cards.Get(profile, A, CardKind.WriteSoundCursive));
        StoredAttempt stored = read.Attempts.Get(attemptId)!;
        // ExperimentConditions сравнивается по ссылкам на массив, поэтому содержимое проверяем отдельно.
        Assert.Equal(record.Facts with { Experiments = ExperimentConditions.None }, stored.Record.Facts with { Experiments = ExperimentConditions.None });
        Assert.Equal(experiments.Ids, stored.Record.Facts.Experiments.Ids);
        Assert.Equal(experiments.Overrides, stored.Record.Facts.Experiments.Overrides);
        Assert.Equal(record.Extras, stored.Record.Extras);
        Assert.Equal(clock.UtcNow, stored.StartedAt);
        PauseLedger back = read.Pauses.Load(profile, pauseConfig);
        foreach (PauseKind kind in Enum.GetValues<PauseKind>())
        {
            Assert.Equal(ledger.Samples(kind), back.Samples(kind));
            Assert.Equal(ledger.Summary(kind), back.Summary(kind));
        }

        Assert.Single(read.Cards.Due(profile, Support.Day0.AddDays(9)));
        Assert.Empty(read.Cards.Due(profile, Support.Day0.AddDays(8)));
    }

    [Fact]
    public void PauseLedger_Saved_ThenEmptied_RemovesRows()
    {
        using var db = new TempDb();
        PauseLedgerConfig config = LearningDriver.PauseConfig(Support.RealSnapshot());
        using SqliteProgressDatabase database = Support.Open(db);
        using IProgressTransaction tx = database.Begin();
        long profile = Support.NewProfile(tx);
        tx.Pauses.Save(profile, PauseLedger.Create(config).Add(PauseKind.Letter, [600]), Support.Day0);
        Assert.Single(tx.Pauses.Load(profile, config).Samples(PauseKind.Letter));
        tx.Pauses.Save(profile, PauseLedger.Create(config), Support.Day0);
        Assert.Empty(tx.Pauses.Load(profile, config).Samples(PauseKind.Letter));
    }

    [Fact]
    public void ExceptionInTheMiddleOfRecording_LeavesNothing()
    {
        using var db = new TempDb();
        PauseLedgerConfig pauseConfig = LearningDriver.PauseConfig(Support.RealSnapshot());
        var driver = new LearningDriver(Support.RealSnapshot(), Support.Clock().UtcNow);
        using SqliteProgressDatabase database = Support.Open(db);
        long profile;
        long session;
        using (IProgressTransaction tx = database.Begin())
        {
            profile = Support.NewProfile(tx);
            session = Support.NewSession(tx, profile);
            tx.Commit();
        }

        // Первая попытка записана и зафиксирована.
        var first = new Script(A, Support.Day0, AttemptOutcome.Correct, true, 0.9, [500, 600]);
        using (IProgressTransaction tx = database.Begin())
        {
            var state = new DbState(tx, profile, session, pauseConfig);
            driver.Record(state, first);
            tx.Pauses.Save(profile, state.Pauses, Support.Day0);
            tx.Commit();
        }

        // Вторая падает после того, как попытка, элемент и карточка уже записаны в транзакцию.
        using (IProgressTransaction tx = database.Begin())
        {
            var state = new DbState(tx, profile, session, pauseConfig);
            driver.Record(state, new Script(A, Support.Day0, AttemptOutcome.Correct, true, 0.9, [700, 800]));
            tx.Pauses.Save(profile, state.Pauses, Support.Day0);
            Assert.Equal(2, tx.Attempts.Count(profile));
            // Обрыв: блок закрывается без Commit (так выглядит исключение или закрытие процесса), Dispose откатывает транзакцию.
        }

        using IProgressTransaction read = database.Begin();
        Assert.Equal(1, read.Attempts.Count(profile));
        Assert.Single(read.Attempts.History(profile, A));
        Assert.Equal([500, 600], read.Pauses.Load(profile, pauseConfig).Samples(PauseKind.Letter));
        Assert.Equal(first.Date, read.Items.Get(profile, A)!.LastSeen);
    }

    [Fact]
    public void FailedWrite_InsideTransaction_RollsBackTheWholeAttempt()
    {
        using var db = new TempDb();
        using SqliteProgressDatabase database = Support.Open(db);
        long profile;
        long session;
        using (IProgressTransaction tx = database.Begin())
        {
            profile = Support.NewProfile(tx);
            session = Support.NewSession(tx, profile);
            tx.Commit();
        }

        // Настоящий сбой записи: карточка без строки item_state нарушает внешний ключ уже после записи попытки.
        Assert.ThrowsAny<Exception>(() =>
        {
            using IProgressTransaction tx = database.Begin();
            tx.Attempts.Insert(profile, session, EndToEndSupport.Attempt(A, Support.Day0, SupportLevel.L4, 0));
            tx.Cards.Save(profile, CardState.New(A, CardKind.WriteSoundCursive, Support.Day0));
            tx.Commit();
        });

        using IProgressTransaction read = database.Begin();
        Assert.Equal(0, read.Attempts.Count(profile));
        Assert.Null(read.Cards.Get(profile, A, CardKind.WriteSoundCursive));
    }

    [Fact]
    public void SecondTransaction_WhileOneIsOpen_IsRefused()
    {
        using var db = new TempDb();
        using SqliteProgressDatabase database = Support.Open(db);
        using IProgressTransaction tx = database.Begin();
        Assert.Equal(StorageKeys.TransactionOpen, Assert.Throws<StorageException>(() => database.Begin()).Message);
    }

    [Fact]
    public void Session_CanBeEnded_AndRead()
    {
        using var db = new TempDb();
        FakeClock clock = Support.Clock();
        using SqliteProgressDatabase database = Support.Open(db, clock);
        using IProgressTransaction tx = database.Begin();
        long profile = Support.NewProfile(tx);
        long session = Support.NewSession(tx, profile);
        clock.Advance(TimeSpan.FromMinutes(10));
        tx.Sessions.End(session, "done", 600000);
        StoredSession stored = tx.Sessions.Get(session)!;
        Assert.Equal("done", stored.EndReason);
        Assert.Equal(TimeSpan.FromMinutes(10), stored.EndedAt - stored.StartedAt);
        Assert.Throws<StorageException>(() => tx.Sessions.End(777, "x", null));
    }
}
