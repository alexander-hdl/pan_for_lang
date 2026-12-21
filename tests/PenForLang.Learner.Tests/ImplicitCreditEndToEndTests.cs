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
    private static readonly ErrorFinding P1Stop = new("P1", FindingAxis.Execution, true);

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
    public void Copy_AdvancesOnExecution_EvenWithASelectionError_ButDictationDemotes()
    {
        var copyFacts = Cfg.Builder.Build(Dictation("E15", AttemptMode.Copy), Cat([L1Stop]));
        var copied = Apply(LetterCard(LetterA, 3, Today), copyFacts[2]);
        Assert.Equal(4, copied.State.Box);   // ось выбора при копировании не зачисляется

        var dictFacts = Cfg.Builder.Build(Dictation(), Cat([L1Stop]));
        var dictated = Apply(LetterCard(LetterA, 3, Today), dictFacts[2]);
        Assert.Equal(1, dictated.State.Box);
    }

    [Fact]
    public void Paper_DoesNotChangeBoxes_OnScreenDoesNot_Differ_Only_ByTheFlag()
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
        var facts = Cfg.Builder.Build(Dictation("E34", AttemptMode.Copy), Cat([new ErrorFinding("J1", FindingAxis.Execution, true)], onPaper: true));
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
        Assert.Equal(1, engine.Apply(LetterCard(LetterA, 3, Today), facts[2]).State.Box);
    }

    [Fact]
    public void LowConfidence_ChangesNoCard()
    {
        var facts = Cfg.Builder.Build(Dictation(), Cat() with { Confidence = Confidence.Low });
        var state = new CardState(CatWord, CardKind.WriteWord, 2, Today, false, 0, null, null);
        var t = Apply(state, Assert.Single(facts));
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
        var meaning = Assert.Single(Cfg.Builder.Build(Dictation("E39"), input));
        var meaningCard = new CardState(CatWord, CardKind.RecallMeaningWord, 5, Today, false, 0, null, null);
        Assert.Equal(2, Apply(meaningCard, meaning).State.Box);

        var other = Assert.Single(Cfg.Builder.Build(Dictation(), input));
        var wordCard = new CardState(CatWord, CardKind.WriteWord, 5, Today, false, 0, null, null);
        Assert.Equal(wordCard, Apply(wordCard, other).State);
    }
}
