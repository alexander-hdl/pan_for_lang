using PenForLang.Application.Knowledge;
using PenForLang.Application.Storage;
using PenForLang.Core;
using PenForLang.Infrastructure.Storage;
using PenForLang.Learner;

namespace PenForLang.Infrastructure.Tests;

/// <summary>Чтение для планировщика и совпадение <see cref="KnowledgeUpdater"/> на базе и в памяти.</summary>
public class KnowledgeStorageTests
{
    private static readonly ItemId A = new("letter/zaner-bloser/a");
    private static readonly ItemId B = new("letter/zaner-bloser/b");
    private static readonly ItemId Cat = new("word/cat");

    private static AttemptFacts Fact(ItemId item, DateOnly date, AttemptOutcome outcome, string code = "E05", CardKind card = CardKind.WriteSoundCursive, bool measurement = false) => new()
    {
        Item = item,
        Card = card,
        ExerciseCode = code,
        Level = SupportLevel.L4,
        LocalDate = date,
        Outcome = outcome,
        Selection = AxisOutcome.Ok,
        Execution = outcome == AttemptOutcome.Wrong ? AxisOutcome.Failed : AxisOutcome.Ok,
        Confidence = Confidence.High,
        LetterContext = LetterContext.Isolated,
        ProcessOk = outcome != AttemptOutcome.Wrong,
        MeasurementOnly = measurement,
    };

    [Fact]
    public void ReadMethodsForPlanner_ReturnWhatWasWritten()
    {
        using var temp = new TempDb();
        using SqliteProgressDatabase db = Support.Open(temp);
        using IProgressTransaction tx = db.Begin();
        Assert.Null(tx.Profiles.FirstOrDefault());
        long profile = Support.NewProfile(tx);
        long session = Support.NewSession(tx, profile);
        Assert.Equal("Тест", tx.Profiles.FirstOrDefault()!.DisplayName);
        Assert.Equal(1, tx.Sessions.CountOnDate(profile, Support.Day0));
        Assert.Equal(0, tx.Sessions.CountOnDate(profile, Support.Day0.AddDays(1)));
        Support.NewSession(tx, profile);
        Assert.Equal(2, tx.Sessions.CountOnDate(profile, Support.Day0));

        var state = new TransactionKnowledgeState(tx, profile, session);
        AttemptFacts[] facts =
        [
            Fact(A, Support.Day0, AttemptOutcome.Correct),
            Fact(B, Support.Day0, AttemptOutcome.Wrong),
            Fact(A, Support.Day0, AttemptOutcome.Slow, measurement: true),
            Fact(A, Support.Day0, AttemptOutcome.NotApplicable),
            Fact(B, Support.Day0, AttemptOutcome.Slow),
        ];
        KnowledgeUpdater.FromSnapshot(Support.RealSnapshot()).ApplyFacts(state, facts, [], Support.Clock().UtcNow, 0);

        Assert.Equal([A, B], tx.Items.All(profile).Select(i => i.Item));
        Assert.Equal([A, B], tx.Cards.All(profile).Select(c => c.Item));
        // Пробная попытка и «не применимо» в окно не входят; порядок — по возрастанию.
        Assert.Equal([AttemptOutcome.Correct, AttemptOutcome.Wrong, AttemptOutcome.Slow], tx.Attempts.RecentOutcomes(profile, 10));
        Assert.Equal([AttemptOutcome.Wrong, AttemptOutcome.Slow], tx.Attempts.RecentOutcomes(profile, 2));
        Assert.Empty(tx.Attempts.RecentOutcomes(profile, 0));
        Assert.Empty(tx.Items.All(profile + 1));
    }

    [Fact]
    public void SameFacts_OnSqliteAndInMemory_GiveSameBoxesStatusesAndSupport()
    {
        DateOnly d0 = Support.Day0;
        List<AttemptFacts[]> calls = [];
        for (int day = 0; day < 6; day++)
        {
            DateOnly date = d0.AddDays(day);
            calls.Add(
            [
                Fact(A, date, day == 3 ? AttemptOutcome.Wrong : AttemptOutcome.Correct, day == 0 ? "E01" : "E05"),
                Fact(B, date, day % 2 == 0 ? AttemptOutcome.Correct : AttemptOutcome.Slow),
                Fact(Cat, date, AttemptOutcome.Correct, "E37", CardKind.WriteWord),
                Fact(A, date, AttemptOutcome.Wrong, measurement: true),
            ]);
        }

        KnowledgeUpdater updater = KnowledgeUpdater.FromSnapshot(Support.RealSnapshot());
        DateTimeOffset now = Support.Clock().UtcNow;
        var memory = new InMemoryKnowledgeState(1, 1);
        foreach (AttemptFacts[] facts in calls)
        {
            updater.ApplyFacts(memory, facts, [], now, 0);
        }

        using var temp = new TempDb();
        using SqliteProgressDatabase db = Support.Open(temp);
        using IProgressTransaction tx = db.Begin();
        long profile = Support.NewProfile(tx);
        long session = Support.NewSession(tx, profile);
        var stored = new TransactionKnowledgeState(tx, profile, session);
        foreach (AttemptFacts[] facts in calls)
        {
            updater.ApplyFacts(stored, facts, [], now, 0);
        }

        Assert.Equal(memory.Items.OrderBy(i => i.Item.Value).ToList(), tx.Items.All(profile));
        Assert.Equal(memory.Cards.OrderBy(c => c.Item.Value).ThenBy(c => c.Kind).ToList(), tx.Cards.All(profile));
        Assert.Equal(memory.Attempts.Count, tx.Attempts.Count(profile));
        Assert.Contains(tx.Items.All(profile), i => i.Support.Level != SupportLevel.L4 || i.Status != MasteryStatus.Locked);
    }
}
