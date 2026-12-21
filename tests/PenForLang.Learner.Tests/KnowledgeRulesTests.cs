using PenForLang.Core;
using static PenForLang.Learner.Tests.LeitnerTestSupport;

namespace PenForLang.Learner.Tests;

/// <summary>Чистые доменные правила обновления знаний, вынесенные из <c>Application.KnowledgeUpdater</c> (какие правила для какого вида элемента).</summary>
public class KnowledgeRulesTests
{
    private static readonly KnowledgeRules Rules = KnowledgeRules.FromSnapshot(RealSnapshot());
    private static readonly DateTimeOffset Now = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);

    private static AttemptFacts For(string item, CardKind kind, string code = "E07") =>
        Facts(kind: kind) with { Item = new ItemId(item), ExerciseCode = code };

    private static ItemRulesResult Run(AttemptFacts fact, Func<int?>? meaningBox = null, ItemProgress? before = null)
    {
        ItemProgress progress = KnowledgeRules.Begin(before, fact);
        CardTransition transition = Rules.ApplyCard(null, fact);
        return Rules.Update(progress, fact, KnowledgeRules.DefaultExtras(fact), transition.State, [], meaningBox ?? (() => null), Now, 0);
    }

    [Theory]
    [InlineData("E02", AttemptMode.Copy)]
    [InlineData("E03", AttemptMode.Copy)]
    [InlineData("E37", AttemptMode.Copy)]
    [InlineData("E04", AttemptMode.Memory)]
    [InlineData("E16", AttemptMode.Memory)]
    public void DefaultMode_FollowsTheCopyOnlyCodes(string code, AttemptMode expected) => Assert.Equal(expected, KnowledgeRules.DefaultMode(code));

    [Fact]
    public void ExerciseCodes_AreTheSingleSource_ForCopyOnlyAndDemo()
    {
        Assert.Equal(["E02", "E03", "E37"], ExerciseCodes.CopyOnly);
        Assert.All(ExerciseCodes.CopyOnly, c => Assert.True(ExerciseCodes.IsCopyOnly(c)));
        Assert.False(ExerciseCodes.IsCopyOnly("E01"));
        Assert.True(ExerciseCodes.IsDemo("E01"));
        Assert.False(ExerciseCodes.IsDemo("E02"));
    }

    [Fact]
    public void Begin_NewItem_IsLockedWithSupportL4_AndDemoAndCopyFlagsFollowCodes()
    {
        ItemProgress fresh = KnowledgeRules.Begin(null, For("letter/zb/a", CardKind.WriteSoundCursive));
        Assert.Equal(MasteryStatus.Locked, fresh.Status);
        Assert.Equal(SupportLevel.L4, fresh.Support.Level);
        Assert.False(fresh.DemoShown);
        Assert.False(fresh.CopyDone);

        Assert.True(KnowledgeRules.Begin(null, For("letter/zb/a", CardKind.WriteSoundCursive, "E01")).DemoShown);
        Assert.True(KnowledgeRules.Begin(null, For("letter/zb/a", CardKind.WriteSoundCursive, "E03")).CopyDone);
        Assert.True(KnowledgeRules.Begin(null, For("word/cat", CardKind.WriteWord, "E37")).CopyDone);

        // Копия с исходом «неверно» не считается выполненной; ранее поставленные флаги не снимаются.
        AttemptFacts wrongCopy = For("letter/zb/a", CardKind.WriteSoundCursive, "E03") with { Outcome = AttemptOutcome.Wrong };
        Assert.False(KnowledgeRules.Begin(null, wrongCopy).CopyDone);
        Assert.True(KnowledgeRules.Begin(fresh with { DemoShown = true, CopyDone = true }, For("letter/zb/a", CardKind.WriteSoundCursive, "E07")) is { DemoShown: true, CopyDone: true });
    }

    [Fact]
    public void Affects_IsFalseForMeasurementOnlyAndPassiveCards()
    {
        Assert.True(KnowledgeRules.Affects(Facts()));
        Assert.False(KnowledgeRules.Affects(Facts(measurementOnly: true)));
        Assert.False(KnowledgeRules.Affects(Facts(kind: CardKind.ListenWordPicture)));
    }

    [Fact]
    public void Letter_GetsStatusAndSupport_AndFirstEncounterAndLastSeen()
    {
        ItemRulesResult r = Run(For("letter/zb/a", CardKind.WriteSoundCursive));
        Assert.NotNull(r.Support);
        Assert.Equal(Today, r.After.FirstEncounterOn);
        Assert.Equal(Today, r.After.LastSeen);
        Assert.Equal(r.Support.Value.State, r.After.Support);
    }

    [Theory]
    [InlineData("capital/zb/A", CardKind.WriteCapital)]
    [InlineData("digraph/zb/sh", CardKind.WriteSoundDigraph)]
    [InlineData("join/zb/JF1", CardKind.WriteJoin)]
    public void OtherKinds_KeepOnlyTheCard_NoStatusNoSupport(string item, CardKind card)
    {
        ItemRulesResult r = Run(For(item, card));
        Assert.Null(r.Support);
        Assert.Equal(MasteryStatus.Locked, r.After.Status);
        Assert.Equal(Today, r.After.LastSeen);
    }

    [Fact]
    public void Word_ReadsTheMeaningBoxLazily_OnlyForWords()
    {
        int calls = 0;
        Run(For("word/cat", CardKind.WriteWord), () =>
        {
            calls++;
            return 2;
        });
        Assert.Equal(1, calls);

        Run(For("letter/zb/a", CardKind.WriteSoundCursive), () =>
        {
            calls++;
            return 2;
        });
        Assert.Equal(1, calls);   // у буквы коробка значения не читается
    }

    [Fact]
    public void Word_HasNoSupportDecision()
    {
        Assert.Null(Run(For("word/cat", CardKind.WriteWord)).Support);
    }

    [Theory]
    [InlineData(MasteryStatus.Locked, "learning")]
    [InlineData(MasteryStatus.Learning, "learning")]
    [InlineData(MasteryStatus.Mastered, "mastered")]
    [InlineData(MasteryStatus.Stable, "stable")]
    public void StatusKey_CollapsesStatusesBelowLearning(MasteryStatus status, string expected) => Assert.Equal(expected, KnowledgeRules.StatusKey(status));
}
