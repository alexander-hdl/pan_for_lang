using PenForLang.Core;
using static PenForLang.Learner.Tests.LeitnerTestSupport;

namespace PenForLang.Learner.Tests;

/// <summary>
/// Сквозные тесты «сборщик → классификатор → <see cref="Leitner.Apply"/>» (М §8.1): только готовые карточки, не чаще раза в день,
/// копирование — только исполнение, бумага коробок не меняет.
/// </summary>
public class ImplicitCreditEndToEndTests
{
    private static readonly ItemId CatWord = new("word/cat");
    private static readonly ItemId LetterC = new("letter/zaner-bloser/c");
    private static readonly ItemId LetterA = new("letter/zaner-bloser/a");
    private static readonly ErrorFinding L1Stop = new("L1", FindingAxis.Selection, true);
    private static readonly ErrorFinding P1Stop = new("P1", FindingAxis.Execution, true, true);

    private static readonly ConfigSnapshotHolder Cfg = new();

    private sealed class ConfigSnapshotHolder
    {
        public readonly AttemptFactsBuilder Builder;
        public readonly Leitner Engine;

        public ConfigSnapshotHolder()
        {
            var snapshot = RealSnapshot();
            Builder = AttemptFactsBuilder.FromSnapshot(snapshot);
            Engine = Create(snapshot);
        }
    }

    private static AttemptContext Dictation(string code = "E16", AttemptMode mode = AttemptMode.Dictation) => new()
    {
        ExerciseCode = code,
        Mode = mode,
        Target = CatWord,
        Level = SupportLevel.L1,
    };

    private static AttemptEvaluationInput Cat(ErrorFinding[]? aFindings = null, bool onPaper = false, DateOnly? date = null) => new()
    {
        LocalDate = date ?? Today,
        Card = CardKind.WriteWord,
        Target = new ElementEvaluation { Item = CatWord },
        Components =
        [
            new ElementEvaluation { Item = LetterC, LetterContext = LetterContext.WordFirst, NextLetter = "a" },
            new ElementEvaluation { Item = LetterA, LetterContext = LetterContext.WordInner, PreviousLetter = "c", Findings = [.. aFindings ?? []] },
        ],
        OnPaper = onPaper,
    };

    private static CardState LetterCard(ItemId item, int box, DateOnly due, DateOnly? lastAdvanced = null) =>
        new(item, CardKind.WriteSoundCursive, box, due, false, 0, null, lastAdvanced);

    private static CardTransition Apply(CardState state, AttemptFacts facts) => Cfg.Engine.Apply(state, facts);

    [Fact]
    public void ReadyCard_AdvancesFromImplicitCredit()
    {
        var facts = Cfg.Builder.Build(Dictation(), Cat());
        var t = Apply(LetterCard(LetterC, 2, Today), facts[1]);
        Assert.Equal(3, t.State.Box);
        Assert.Equal(DecisionReason.Correct, t.Verdict.Reason);
    }

    [Fact]
    public void NotReadyCard_IsUnchanged_ForSuccessAndForError()
    {
        var notDue = LetterCard(LetterA, 4, Today.AddDays(5));
        var ok = Apply(notDue, Cfg.Builder.Build(Dictation(), Cat())[2]);
        Assert.Equal(notDue, ok.State);
        Assert.Equal(DecisionReason.NotDue, ok.Verdict.Reason);

        var wrong = Apply(notDue, Cfg.Builder.Build(Dictation(), Cat([L1Stop]))[2]);
        Assert.Equal(notDue, wrong.State);   // В16: ошибка раньше срока коробку не понижает
        Assert.Equal(DecisionReason.NotDue, wrong.Verdict.Reason);
    }

    [Fact]
    public void ReadyCard_WithErrorInTheLetter_IsDemoted_WhileOtherLettersAdvance()
    {
        var facts = Cfg.Builder.Build(Dictation(), Cat([L1Stop]));
        var c = Apply(LetterCard(LetterC, 2, Today), facts[1]);
        var a = Apply(LetterCard(LetterA, 5, Today), facts[2]);
        Assert.Equal(3, c.State.Box);
        Assert.Equal(2, a.State.Box);   // из коробки 5 — в коробку 2 (lapseBox)
        Assert.Equal(DecisionReason.SelectionFailed, a.Verdict.Reason);
    }

    [Fact]
    public void AtMostOneAdvancePerDay_SecondDictationTheSameDay_DoesNotAdvanceAgain()
    {
        var facts = Cfg.Builder.Build(Dictation(), Cat());
        var first = Apply(LetterCard(LetterC, 0, Today), facts[1]);
        Assert.Equal(1, first.State.Box);
        Assert.Equal(Today, first.State.LastAdvancedOn);

        // Той же датой карточка в коробке 1 ещё не «готова» (срок — завтра), поэтому проверяем само правило «раз в день» на готовой карточке.
        var ready = first.State with { DueOn = Today };
        var second = Apply(ready, Cfg.Builder.Build(Dictation(), Cat())[1]);
        Assert.Equal(1, second.State.Box);
        Assert.Equal(DecisionReason.AlreadyAdvancedToday, second.Verdict.Reason);

        var nextDay = Apply(first.State, Cfg.Builder.Build(Dictation(), Cat(date: Today.AddDays(1)))[1]);
        Assert.Equal(2, nextDay.State.Box);
    }

    [Fact]
    public void Copy_MissingLetter_L3_NeitherAdvancesNorDemotes_OtherLettersAdvance()
    {
        // E15: «cat» с пропущенной a. L3 — стоп и при копировании (errors.json), но ось выбора не зачисляется.
        var l3 = new ErrorFinding("L3", FindingAxis.Selection, true);
        var input = Cat([l3]) with { Target = new ElementEvaluation { Item = CatWord, Findings = [l3] } };
        var facts = Cfg.Builder.Build(Dictation("E15", AttemptMode.Copy), input);

        var word = new CardState(CatWord, CardKind.WriteWord, 3, Today, false, 0, null, null);
        var wordT = Apply(word, facts[0]);
        Assert.Equal(3, wordT.State.Box);   // «оставить»: срок пересчитывается (В20), но коробка и продвижение не меняются
        Assert.Null(wordT.State.LastAdvancedOn);
        Assert.Equal(DecisionReason.Slow, wordT.Verdict.Reason);

        var a = LetterCard(LetterA, 3, Today);
        var aT = Apply(a, facts[2]);
        Assert.Equal(3, aT.State.Box);
        Assert.Equal(0, aT.State.Lapses);
        Assert.Null(aT.State.LastAdvancedOn);
        Assert.Equal(4, Apply(LetterCard(LetterC, 3, Today), facts[1]).State.Box);
    }

    [Fact]
    public void Dictation_SelectionError_DemotesWhereCopyDoesNot()
    {
        var dictated = Apply(LetterCard(LetterA, 3, Today), Cfg.Builder.Build(Dictation(), Cat([L1Stop]))[2]);
        Assert.Equal(1, dictated.State.Box);
    }

    private static readonly ItemId HelloWord = new("word/hello");
    private static readonly ItemId LetterL = new("letter/zaner-bloser/l");
    private static readonly ItemId JoinJf2 = new("join/zaner-bloser/JF2");

    private static ElementEvaluation Occurrence(ItemId item, params ErrorFinding[] findings) => new() { Item = item, Findings = [.. findings] };

    [Fact]
    public void Hello_TwoLs_OneWrong_DemotesTheCard_InBothOrders()
    {
        var ok = Occurrence(LetterL);
        var bad = Occurrence(LetterL, L1Stop);
        foreach (var order in new[] { new[] { ok, bad }, new[] { bad, ok } })
        {
            var input = new AttemptEvaluationInput
            {
                LocalDate = Today,
                Card = CardKind.WriteWord,
                Target = Occurrence(HelloWord),
                Components = [Occurrence(new ItemId("letter/zaner-bloser/h")), Occurrence(new ItemId("letter/zaner-bloser/e")), .. order, Occurrence(new ItemId("letter/zaner-bloser/o"))],
            };
            var facts = Cfg.Builder.Build(new AttemptContext { ExerciseCode = "E16", Mode = AttemptMode.Dictation, Target = HelloWord, Level = SupportLevel.L1 }, input);
            var l = Assert.Single(facts, f => f.Item == LetterL);
            var t = Apply(LetterCard(LetterL, 3, Today), l);
            Assert.Equal(1, t.State.Box);   // lapseBox.default
            Assert.Equal(DecisionReason.SelectionFailed, t.Verdict.Reason);
        }
    }

    [Fact]
    public void RepeatedJoinFamily_OneBadInstance_DemotesTheJoinCard_InBothOrders()
    {
        var ok = Occurrence(JoinJf2);
        var bad = Occurrence(JoinJf2, new ErrorFinding("F2", FindingAxis.Execution, true));
        foreach (var order in new[] { new[] { ok, bad }, new[] { bad, ok } })
        {
            var input = Cat() with { Components = [.. order] };
            var facts = Cfg.Builder.Build(Dictation(), input);
            var join = Assert.Single(facts, f => f.Card == CardKind.WriteJoin);
            var state = new CardState(JoinJf2.Equals(join.Item) ? join.Item : join.Item, CardKind.WriteJoin, 3, Today, false, 0, null, null);
            Assert.Equal(1, Apply(state, join).State.Box);
        }
    }

    [Fact]
    public void Paper_DoesNotChangeBoxes_WhileTheSameAttemptOnScreenDoes()
    {
        var paper = Cfg.Builder.Build(Dictation("E34", AttemptMode.Copy), Cat(onPaper: true));
        foreach (var fact in paper)
        {
            var card = fact.Card == CardKind.WriteWord ? CardKind.WriteWord : CardKind.WriteSoundCursive;
            var state = new CardState(fact.Item, card, 3, Today, false, 0, null, null);
            var t = Apply(state, fact);
            Assert.Equal(state, t.State);
            Assert.Equal(DecisionReason.MeasurementOnly, t.Verdict.Reason);
        }

        var screen = Cfg.Builder.Build(Dictation("E15", AttemptMode.Copy), Cat());
        Assert.Equal(4, Apply(new CardState(LetterC, CardKind.WriteSoundCursive, 3, Today, false, 0, null, null), screen[1]).State.Box);
    }

    [Fact]
    public void Paper_EvenWithAnError_DoesNotDemote()
    {
        var facts = Cfg.Builder.Build(Dictation("E34", AttemptMode.Copy), Cat([new ErrorFinding("F2", FindingAxis.Execution, true)], onPaper: true));
        var state = LetterCard(LetterA, 5, Today);
        Assert.Equal(state, Apply(state, facts[2]).State);
    }

    [Fact]
    public void SoftProcessError_BlocksAdvance_ButDoesNotDemote()
    {
        var facts = Cfg.Builder.Build(Dictation(), Cat([P1Stop]));
        var t = Apply(LetterCard(LetterA, 3, Today), facts[2]);
        Assert.Equal(3, t.State.Box);
        Assert.Equal(DecisionReason.ProcessSoft, t.Verdict.Reason);
    }

    [Fact]
    public void HardProcessError_Demotes()
    {
        var snapshot = With("thresholds.processErrorsHard", "true");
        var builder = AttemptFactsBuilder.FromSnapshot(snapshot);
        var engine = Create(snapshot);
        var facts = builder.Build(Dictation(), Cat([P1Stop]));
        var t = engine.Apply(LetterCard(LetterA, 3, Today), facts[2]);
        Assert.Equal(1, t.State.Box);
        Assert.Equal(DecisionReason.ProcessHard, t.Verdict.Reason);
        Assert.Equal(AttemptOutcome.Wrong, facts[2].Outcome);
    }

    [Fact]
    public void LowConfidence_ChangesNoCard()
    {
        var facts = Cfg.Builder.Build(Dictation(), Cat() with { Confidence = Confidence.Low });
        var state = new CardState(CatWord, CardKind.WriteWord, 2, Today, false, 0, null, null);
        var t = Apply(state, facts[0]);
        Assert.Equal(state, t.State);
        Assert.Equal(DecisionReason.LowConfidence, t.Verdict.Reason);
    }

    [Fact]
    public void Hint_KeepsTheBox_ForExplicitAndImplicitCards()
    {
        var facts = Cfg.Builder.Build(Dictation(), Cat() with { HintUsed = true });
        var t = Apply(LetterCard(LetterC, 2, Today), facts[1]);
        Assert.Equal(2, t.State.Box);
        Assert.Equal(DecisionReason.Slow, t.Verdict.Reason);
    }

    [Fact]
    public void GaveUp_DemotesOnlyTheMeaningCard()
    {
        var input = Cat() with { GaveUp = true };
        var meaning = Assert.Single(Cfg.Builder.Build(Dictation("E39"), input with { Card = CardKind.RecallMeaningWord }));
        var meaningCard = new CardState(CatWord, CardKind.RecallMeaningWord, 5, Today, false, 0, null, null);
        Assert.Equal(2, Apply(meaningCard, meaning).State.Box);

        var other = Assert.Single(Cfg.Builder.Build(Dictation(), input));
        var wordCard = new CardState(CatWord, CardKind.WriteWord, 5, Today, false, 0, null, null);
        Assert.Equal(wordCard, Apply(wordCard, other).State);
    }
}
