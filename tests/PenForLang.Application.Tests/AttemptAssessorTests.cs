using System.Collections.Immutable;
using PenForLang.Application.Lesson;
using PenForLang.Core;
using PenForLang.Ink;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;
using PenForLang.Lesson.Feedback;
using PenForLang.Testing.Exercises;

namespace PenForLang.Application.Tests;

public class AttemptAssessorTests
{
    private static readonly DateOnly Day = new(2026, 3, 10);
    private static readonly StyleId Style = new("zaner-bloser");
    private static readonly ItemId LetterA = new("letter/zaner-bloser/a");

    private sealed class ScriptedEvaluator(Func<TaskSpec, EvaluatedAttempt?> respond) : IAttemptEvaluator
    {
        public int Calls { get; private set; }

        public Task<EvaluatedAttempt?> EvaluateAsync(TaskSpec task, InkAttempt ink, AttemptEvaluationMode mode, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(respond(task));
        }
    }

    private sealed class ThrowingEvaluator(Exception ex) : IAttemptEvaluator
    {
        public Task<EvaluatedAttempt?> EvaluateAsync(TaskSpec task, InkAttempt ink, AttemptEvaluationMode mode, CancellationToken ct) => throw ex;
    }

    private static TaskSpec Task_(string code = "E03", ItemKind kind = ItemKind.Letter, string value = "a", FeedbackPolicyKind policy = FeedbackPolicyKind.ByStatus) => new()
    {
        Id = new TaskId(1),
        ExerciseCode = code,
        Target = new ItemRef(kind, value, Style),
        Level = SupportLevel.L3,
        Scenario = ScenarioMode.Adaptive,
        FeedbackPolicy = policy,
        Handedness = Handedness.Right,
        Seed = 1,
        Origin = TaskOrigin.Plan,
    };

    private static EvaluatedAttempt Ok(double form = 0.9, IReadOnlyList<EvaluatedFinding>? findings = null, ImmutableArray<ErrorFinding>? errors = null) => new(
        new AttemptEvaluationInput
        {
            LocalDate = default,
            Card = CardKind.WriteSoundCursive,
            Target = new ElementEvaluation { Item = LetterA, Form = form, FormBand = FormBand.Learning, ProcessAssessed = true, Findings = errors ?? [] },
        },
        new AttemptStatusExtras { Mode = AttemptMode.Dictation, Form = form },
        findings ?? []);

    private static AttemptAssessor Assessor(IAttemptEvaluator evaluator, ILessonLog? log = null) =>
        new(evaluator, AttemptFactsBuilder.FromSnapshot(LessonTestSupport.Config()), Day, log);

    private static Task<AttemptAssessment> Assess(AttemptAssessor a, TaskSpec task, AttemptEvaluationMode mode = AttemptEvaluationMode.Copy) =>
        a.AssessAsync(task, ScriptedExerciseHost.Ink(), mode, CancellationToken.None);

    [Fact]
    public async Task Good_copy_builds_one_correct_fact_with_execution_axis_only_and_praise()
    {
        AttemptAssessment r = await Assess(Assessor(new ScriptedEvaluator(_ => Ok())), Task_());

        AttemptFacts fact = Assert.Single(r.Facts);
        Assert.Equal(LetterA, fact.Item);
        Assert.Equal(CardKind.WriteSoundCursive, fact.Card);
        Assert.Equal(AttemptOutcome.Correct, fact.Outcome);
        Assert.Equal(AxisOutcome.NotCredited, fact.Selection);
        Assert.Equal(AxisOutcome.Ok, fact.Execution);
        Assert.Equal(Day, fact.LocalDate);
        Assert.Equal(AttemptMode.Copy, Assert.Single(r.Extras).Mode);   // режим выставляет шов, а не оценщик
        Assert.Equal(FeedbackKeys.Praise, r.Feedback!.PraiseKey);
    }

    [Fact]
    public async Task Memory_mode_credits_both_axes()
    {
        AttemptAssessment r = await Assess(Assessor(new ScriptedEvaluator(_ => Ok())), Task_("E04"), AttemptEvaluationMode.Memory);
        Assert.Equal(AxisOutcome.Ok, r.Facts[0].Selection);
        Assert.Equal(AxisOutcome.Ok, r.Facts[0].Execution);
        Assert.Equal(AttemptMode.Memory, r.Extras[0].Mode);
    }

    [Fact]
    public async Task Stop_error_makes_the_attempt_wrong_and_the_most_important_hint_is_chosen()
    {
        EvaluatedFinding[] findings =
        [
            new("P2", FindingAxis.Execution, false, true, 5, "fb.p2"),
            new("J1", FindingAxis.Execution, true, false, 2, "fb.j1"),
            new("L1", FindingAxis.Execution, true, false, 9, "fb.l1"),
        ];
        var errors = ImmutableArray.Create(new ErrorFinding("J1", FindingAxis.Execution, true));

        AttemptAssessment r = await Assess(Assessor(new ScriptedEvaluator(_ => Ok(0.9, findings, errors))), Task_());

        Assert.Equal(AttemptOutcome.Wrong, r.Facts[0].Outcome);
        Assert.Equal(new FeedbackHint("fb.j1", "J1"), r.Feedback!.Hint);
        Assert.Null(r.Feedback.PraiseKey);
    }

    [Fact]
    public async Task Exception_in_the_port_gives_a_not_applicable_fact_and_a_log_entry_without_throwing()
    {
        var log = new ListLessonLog();
        AttemptAssessment r = await Assess(Assessor(new ThrowingEvaluator(new InvalidOperationException("boom")), log), Task_());

        AttemptFacts fact = Assert.Single(r.Facts);
        Assert.Equal(AttemptOutcome.NotApplicable, fact.Outcome);
        Assert.Equal(Confidence.Low, fact.Confidence);
        Assert.Equal(("lesson.evaluator.failed", "boom"), Assert.Single(log.Entries));
        Assert.Equal(FeedbackKeys.Neutral, r.Feedback!.PraiseKey);
        Assert.Null(r.Feedback.Hint);
    }

    [Fact]
    public async Task Null_from_the_port_means_unrecognized_no_facts_no_feedback()
    {
        AttemptAssessment r = await Assess(Assessor(new ScriptedEvaluator(_ => null)), Task_());
        Assert.Empty(r.Facts);
        Assert.Null(r.Feedback);
    }

    [Fact]
    public async Task Cancellation_is_not_swallowed()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        AttemptAssessor a = Assessor(new ThrowingEvaluator(new OperationCanceledException(cts.Token)));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => a.AssessAsync(Task_(), ScriptedExerciseHost.Ink(), AttemptEvaluationMode.Copy, cts.Token));
    }

    [Fact]
    public async Task Word_target_uses_the_word_card_and_phrase_target_uses_a_phrase_item_id()
    {
        var wordEval = new EvaluatedAttempt(
            new AttemptEvaluationInput { LocalDate = default, Card = CardKind.WriteSoundCursive, Target = new ElementEvaluation { Item = new ItemId("word/cat") } },
            new AttemptStatusExtras { Mode = AttemptMode.Copy }, []);
        AttemptAssessment w = await Assess(Assessor(new ScriptedEvaluator(_ => wordEval)), Task_("E15", ItemKind.Word, "cat"));
        Assert.Equal(CardKind.WriteWord, w.Facts[0].Card);

        var phraseEval = new EvaluatedAttempt(
            new AttemptEvaluationInput { LocalDate = default, Card = CardKind.WritePhrase, Target = new ElementEvaluation { Item = new ItemId("phrase/a-sad-dad") } },
            new AttemptStatusExtras { Mode = AttemptMode.Copy }, []);
        AttemptAssessment p = await Assess(Assessor(new ScriptedEvaluator(_ => phraseEval)), Task_("E21", ItemKind.Phrase, "a-sad-dad"));
        Assert.Equal(new ItemId("phrase/a-sad-dad"), p.Facts[0].Item);
    }

    [Fact]
    public async Task Target_mismatch_between_evaluator_and_task_is_logged_and_gives_no_facts()
    {
        var log = new ListLessonLog();
        EvaluatedAttempt wrong = Ok() with
        {
            Input = Ok().Input with { Target = new ElementEvaluation { Item = new ItemId("letter/zaner-bloser/b") } },
        };
        AttemptAssessment r = await Assess(Assessor(new ScriptedEvaluator(_ => wrong), log), Task_());
        Assert.Empty(r.Facts);
        Assert.Equal("lesson.facts.failed", Assert.Single(log.Entries).Key);
        Assert.True(r.FactsFailed);   // сбой отличим от «не распознано» (U0)
    }

    [Fact]
    public async Task Unrecognized_attempt_is_none_without_facts_failed_flag()
    {
        AttemptAssessment r = await Assess(Assessor(new ScriptedEvaluator(_ => null)), Task_());
        Assert.Empty(r.Facts);
        Assert.False(r.FactsFailed);
    }

    private static EvaluatedAttempt MeaningEval(double? share) => new(
        new AttemptEvaluationInput
        {
            LocalDate = default,
            Card = CardKind.RecallMeaningWord,
            Target = new ElementEvaluation { Item = new ItemId("word/cat") },
            Components = [new ElementEvaluation { Item = LetterA }],
            CorrectGraphemeShare = share,
        },
        new AttemptStatusExtras { Mode = AttemptMode.Dictation }, []);

    [Fact]
    public async Task E39_written_word_is_recorded_as_meaning_outcome_with_implicit_write_word()
    {
        AttemptAssessment r = await Assess(Assessor(new ScriptedEvaluator(_ => MeaningEval(1.0))), Task_("E39", ItemKind.Word, "cat"), AttemptEvaluationMode.Dictation);

        Assert.False(r.FactsFailed);
        Assert.Equal([CardKind.RecallMeaningWord, CardKind.WriteWord, CardKind.WriteSoundCursive], r.Facts.Select(f => f.Card));
        Assert.Equal(AttemptOutcome.Correct, r.Facts[0].Outcome);
        Assert.True(r.Facts[1].Implicit);
        Assert.Equal(r.Facts.Count, r.Extras.Count);
    }

    [Fact]
    public async Task E39_below_the_grapheme_threshold_is_wrong_and_without_implicit_facts()
    {
        AttemptAssessment r = await Assess(Assessor(new ScriptedEvaluator(_ => MeaningEval(0.2))), Task_("E39", ItemKind.Word, "cat"), AttemptEvaluationMode.Dictation);

        AttemptFacts fact = Assert.Single(r.Facts);
        Assert.Equal(CardKind.RecallMeaningWord, fact.Card);
        Assert.Equal(AttemptOutcome.Wrong, fact.Outcome);
    }

    [Fact]
    public async Task E39_without_a_grapheme_share_is_a_logged_facts_failure_not_a_silent_none()
    {
        var log = new ListLessonLog();
        AttemptAssessment r = await Assess(Assessor(new ScriptedEvaluator(_ => MeaningEval(null)), log), Task_("E39", ItemKind.Word, "cat"), AttemptEvaluationMode.Dictation);

        Assert.True(r.FactsFailed);
        Assert.Empty(r.Facts);
        Assert.Equal("lesson.facts.failed", Assert.Single(log.Entries).Key);
    }
}

public class SimpleFeedbackChooserTests
{
    private static AttemptFacts Fact(AttemptOutcome outcome) => new()
    {
        Item = new ItemId("letter/zaner-bloser/a"),
        Card = CardKind.WriteSoundCursive,
        ExerciseCode = "E03",
        Level = SupportLevel.L3,
        LocalDate = new DateOnly(2026, 3, 10),
        Outcome = outcome,
        Selection = AxisOutcome.NotCredited,
        Execution = AxisOutcome.Ok,
        Confidence = Confidence.High,
    };

    private static readonly EvaluatedFinding[] Findings =
    [
        new("P2", FindingAxis.Execution, false, true, 1, "fb.p2"),
        new("J1", FindingAxis.Execution, true, false, 3, "fb.j1"),
        new("J2", FindingAxis.Execution, true, false, 2, "fb.j2"),
        new("D4", FindingAxis.None, false, false, 0, null),
    ];

    [Fact]
    public void Lower_priority_number_wins_and_findings_without_a_phrase_are_skipped()
    {
        FeedbackPlan plan = SimpleFeedbackChooser.Choose(FeedbackPolicyKind.ByStatus, true, Confidence.High, [Fact(AttemptOutcome.Wrong)], Findings)!;
        Assert.Equal(new FeedbackHint("fb.p2", "P2"), plan.Hint);
    }

    [Fact]
    public void Stop_only_policy_hints_only_at_stop_errors()
    {
        FeedbackPlan plan = SimpleFeedbackChooser.Choose(FeedbackPolicyKind.StopOnly, true, Confidence.High, [Fact(AttemptOutcome.Wrong)], Findings)!;
        Assert.Equal(new FeedbackHint("fb.j2", "J2"), plan.Hint);

        FeedbackPlan none = SimpleFeedbackChooser.Choose(FeedbackPolicyKind.StopOnly, true, Confidence.High, [Fact(AttemptOutcome.Wrong)], [Findings[0]])!;
        Assert.Null(none.Hint);
    }

    [Fact]
    public void Low_confidence_and_unrecognized_get_only_the_neutral_key_never_a_hint()
    {
        foreach ((bool recognized, Confidence confidence) in new[] { (true, Confidence.Low), (false, Confidence.High) })
        {
            FeedbackPlan plan = SimpleFeedbackChooser.Choose(FeedbackPolicyKind.ByStatus, recognized, confidence, [Fact(AttemptOutcome.Wrong)], Findings)!;
            Assert.Null(plan.Hint);
            Assert.Equal(FeedbackKeys.Neutral, plan.PraiseKey);
        }
    }

    [Fact]
    public void Correct_attempt_gets_praise_even_if_findings_exist()
    {
        FeedbackPlan plan = SimpleFeedbackChooser.Choose(FeedbackPolicyKind.ByStatus, true, Confidence.High, [Fact(AttemptOutcome.Correct)], Findings)!;
        Assert.Equal(FeedbackKeys.Praise, plan.PraiseKey);
        Assert.Null(plan.Hint);
    }

    [Theory]
    [InlineData(FeedbackPolicyKind.None)]
    [InlineData(FeedbackPolicyKind.SummaryAfterSeries)]
    public void Policies_without_per_attempt_feedback_give_null(FeedbackPolicyKind policy) =>
        Assert.Null(SimpleFeedbackChooser.Choose(policy, true, Confidence.High, [Fact(AttemptOutcome.Wrong)], Findings));

    [Fact]
    public void Reveal_answer_after_a_mistake_shows_word_and_sound_not_a_hint()
    {
        FeedbackPlan plan = SimpleFeedbackChooser.Choose(FeedbackPolicyKind.RevealAnswer, true, Confidence.High, [Fact(AttemptOutcome.Wrong)], Findings)!;
        Assert.Equal(new RevealAnswerPlan(true, true, false, false), plan.Reveal);
        Assert.Null(plan.Hint);
    }
}
