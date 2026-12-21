using PenForLang.Application.Knowledge;
using PenForLang.Application.Storage;
using PenForLang.Core;
using PenForLang.Core.Config;
using PenForLang.Learner;

namespace PenForLang.Application.Tests;

/// <summary>Обновление знаний по фактам на реальной конфигурации и состоянии в памяти.</summary>
public class KnowledgeUpdaterTests
{
    private static readonly ItemId LetterA = new("letter/zaner-bloser/a");
    private static readonly ItemId Cat = new("word/cat");
    private static readonly DateOnly Day0 = new(2026, 3, 2);
    private static readonly DateTimeOffset Now = new(2026, 3, 2, 8, 0, 0, TimeSpan.Zero);

    internal static ConfigSnapshot RealSnapshot()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "PenForLang.sln")))
        {
            root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("PenForLang.sln not found above the test binaries.");
        }

        var source = new InMemoryContentSource();
        foreach (string file in Directory.GetFiles(Path.Combine(root, "content", "config"), "*.json"))
        {
            source.Add("config/" + Path.GetFileName(file), File.ReadAllText(file));
        }

        return ConfigLoader.Load(source);
    }

    internal static AttemptFacts Fact(
        ItemId item, DateOnly date, AttemptOutcome outcome = AttemptOutcome.Correct, string code = "E05",
        CardKind card = CardKind.WriteSoundCursive, bool measurement = false, bool isImplicit = false, Confidence confidence = Confidence.High) => new()
        {
            Item = item,
            Card = card,
            ExerciseCode = code,
            Level = SupportLevel.L4,
            LocalDate = date,
            Outcome = outcome,
            Selection = AxisOutcome.Ok,
            Execution = outcome == AttemptOutcome.Wrong ? AxisOutcome.Failed : AxisOutcome.Ok,
            Confidence = confidence,
            LetterContext = Learner.LetterContext.Isolated,
            ProcessOk = outcome != AttemptOutcome.Wrong,
            MeasurementOnly = measurement,
            Implicit = isImplicit,
        };

    private static KnowledgeUpdater Updater() => KnowledgeUpdater.FromSnapshot(RealSnapshot());

    [Fact]
    public void CorrectLetter_MovesCardFromBox0To1_AndCreatesItemState()
    {
        var state = new InMemoryKnowledgeState();
        KnowledgeUpdate result = Updater().ApplyFacts(state, [Fact(LetterA, Day0)], [], Now, 0);

        FactUpdate u = Assert.Single(result.Facts);
        Assert.Equal(1, u.AttemptId);
        Assert.Null(u.ItemBefore);
        Assert.Equal(0, u.BoxBefore ?? 0);
        Assert.Equal(1, u.BoxAfter);
        Assert.NotNull(state.Item(LetterA));
        Assert.Equal(1, state.Card(LetterA, CardKind.WriteSoundCursive)!.Box);
        Assert.Equal(Day0, state.Item(LetterA)!.FirstEncounterOn);
        Assert.NotNull(u.Support);
    }

    [Fact]
    public void WrongLetter_LapsesCard_AndStatusDoesNotGrow()
    {
        var state = new InMemoryKnowledgeState();
        KnowledgeUpdater updater = Updater();
        updater.ApplyFacts(state, [Fact(LetterA, Day0)], [], Now, 0);
        MasteryStatus before = state.Item(LetterA)!.Status;

        KnowledgeUpdate result = updater.ApplyFacts(state, [Fact(LetterA, Day0.AddDays(1), AttemptOutcome.Wrong)], [], Now, 0);

        FactUpdate u = Assert.Single(result.Facts);
        Assert.True(u.BoxAfter <= u.BoxBefore);
        CardState card = state.Card(LetterA, CardKind.WriteSoundCursive)!;
        Assert.Equal(1, card.Lapses);
        Assert.Equal(AttemptOutcome.Wrong, card.LastOutcome);
        Assert.True(state.Item(LetterA)!.Status <= before);
    }

    [Fact]
    public void MeasurementOnly_WritesAttemptOnly()
    {
        var state = new InMemoryKnowledgeState();
        KnowledgeUpdate result = Updater().ApplyFacts(state, [Fact(LetterA, Day0, measurement: true)], [], Now, 0);

        Assert.Single(state.Attempts);
        Assert.Empty(state.Items);
        Assert.Empty(state.Cards);
        Assert.Null(result.Facts[0].ItemAfter);
        Assert.Null(result.Facts[0].CardAfter);
    }

    [Fact]
    public void MeasurementOnly_OnKnownItem_LeavesItemAndCardUntouched()
    {
        var state = new InMemoryKnowledgeState();
        KnowledgeUpdater updater = Updater();
        updater.ApplyFacts(state, [Fact(LetterA, Day0)], [], Now, 0);
        ItemProgress item = state.Item(LetterA)!;
        CardState card = state.Card(LetterA, CardKind.WriteSoundCursive)!;

        updater.ApplyFacts(state, [Fact(LetterA, Day0.AddDays(1), AttemptOutcome.Wrong, measurement: true)], [], Now, 0);

        Assert.Equal(2, state.Attempts.Count);
        Assert.Equal(item, state.Item(LetterA));
        Assert.Equal(card, state.Card(LetterA, CardKind.WriteSoundCursive));
    }

    [Fact]
    public void LowConfidence_DoesNotAdvance()
    {
        var state = new InMemoryKnowledgeState();
        Updater().ApplyFacts(state, [Fact(LetterA, Day0, confidence: Confidence.Low)], [], Now, 0);

        Assert.Equal(0, state.Card(LetterA, CardKind.WriteSoundCursive)!.Box);
    }

    [Fact]
    public void ImplicitCredit_SeveralFactsInOneCall_AreAllRecorded()
    {
        var state = new InMemoryKnowledgeState();
        ItemId b = new("letter/zaner-bloser/b");
        AttemptFacts[] facts =
        [
            Fact(LetterA, Day0, isImplicit: true),
            Fact(b, Day0, isImplicit: true),
            Fact(Cat, Day0, code: "E14", card: CardKind.WriteWord),
        ];

        KnowledgeUpdate result = Updater().ApplyFacts(state, facts, [], Now, 0);

        Assert.Equal(3, result.Facts.Count);
        Assert.Equal(3, state.Attempts.Count);
        Assert.Equal([1L, 2L, 3L], result.Facts.Select(f => f.AttemptId));
        Assert.NotNull(state.Item(LetterA));
        Assert.NotNull(state.Item(b));
        Assert.NotNull(state.Item(Cat));
    }

    [Fact]
    public void WordCopy_E37_CreatesWriteWordCard_AndLearningStatus()
    {
        var state = new InMemoryKnowledgeState();
        Updater().ApplyFacts(state, [Fact(Cat, Day0, code: "E37", card: CardKind.WriteWord)], [], Now, 0);

        Assert.NotNull(state.Card(Cat, CardKind.WriteWord));
        ItemProgress item = state.Item(Cat)!;
        Assert.True(item.CopyDone);
        Assert.Equal(MasteryStatus.Learning, item.Status);
        Assert.Equal(Now, item.StatusChangedAt);
    }

    [Fact]
    public void Demo_E01_SetsDemoShown_AndCopyOfWrongDoesNotSetCopyDone()
    {
        var state = new InMemoryKnowledgeState();
        KnowledgeUpdater updater = Updater();
        updater.ApplyFacts(state, [Fact(LetterA, Day0, code: "E01")], [], Now, 0);
        Assert.True(state.Item(LetterA)!.DemoShown);
        Assert.False(state.Item(LetterA)!.CopyDone);

        updater.ApplyFacts(state, [Fact(LetterA, Day0, AttemptOutcome.Wrong, "E02")], [], Now, 0);
        Assert.False(state.Item(LetterA)!.CopyDone);
        updater.ApplyFacts(state, [Fact(LetterA, Day0, code: "E02")], [], Now, 0);
        Assert.True(state.Item(LetterA)!.CopyDone);
    }

    [Fact]
    public void PassiveCard_IsOnlyRecorded()
    {
        var state = new InMemoryKnowledgeState();
        Updater().ApplyFacts(state, [Fact(LetterA, Day0, card: CardKind.ReadCursive)], [], Now, 0);

        Assert.Single(state.Attempts);
        Assert.Empty(state.Items);
        Assert.Empty(state.Cards);
    }

    [Fact]
    public void ExtrasAreStoredWithAttempt_ByIndex()
    {
        var state = new InMemoryKnowledgeState();
        var extras = new AttemptStatusExtras { Mode = AttemptMode.Dictation, Form = 0.8, ExtraLifts = 2 };
        Updater().ApplyFacts(state, [Fact(LetterA, Day0)], [extras], Now, 0);

        Assert.Equal(extras, state.Attempts[0].Record.Extras);
    }
}
