using System.Collections.Immutable;
using PenForLang.Core;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;
using PenForLang.Lesson.Feedback;

namespace PenForLang.Lesson.Tests;

internal static class ScenarioTestSupport
{
    public static TaskSpec Task(string code, ItemRef target, SupportLevel level = SupportLevel.L3) => new()
    {
        Id = new TaskId(1),
        ExerciseCode = code,
        Target = target,
        Level = level,
        Scenario = ScenarioMode.Adaptive,
        FeedbackPolicy = FeedbackPolicyKind.ByStatus,
        Handedness = Handedness.Right,
        Seed = 7,
        Origin = TaskOrigin.Plan,
    };

    public static ExerciseContext Context(IAttemptEvaluationSeam? evaluation = null, string? paramsJson = null)
    {
        ExerciseParams p = paramsJson is null
            ? ExerciseParams.Empty
            : ExerciseParamsLoader.Load(new InMemoryContentSource().Add(ExerciseParamsLoader.DefaultPath, paramsJson));
        return new ExerciseContext
        {
            Knowledge = new KnowledgeView { DefaultMemoryDelay = TimeSpan.FromSeconds(3) },
            Params = p,
            SessionInk = new SessionInkMemory(),
            Hints = new HintHistory(),
            Pauses = PauseStats.Empty,
            Curriculum = new CurriculumView(),
            Completion = CompletionPolicyTests.Config,
            Evaluation = evaluation ?? NoEvaluationSeam.Instance,
        };
    }

    public static AttemptAssessment Assessment(AttemptOutcome outcome, FeedbackPlan? feedback = null) =>
        new(
            [
                new AttemptFacts
                {
                    Item = new ItemId("letter/zaner-bloser/a"),
                    Card = CardKind.WriteSoundCursive,
                    ExerciseCode = "E04",
                    Level = SupportLevel.L3,
                    LocalDate = new DateOnly(2026, 1, 1),
                    Outcome = outcome,
                    Selection = AxisOutcome.NotCredited,
                    Execution = outcome == AttemptOutcome.Wrong ? AxisOutcome.Failed : AxisOutcome.Ok,
                    Confidence = Confidence.High,
                },
            ],
            feedback);

    public static FeedbackPlan Praise() =>
        new(FeedbackPolicyKind.ByStatus, null, ImmutableArray<FeedbackHighlight>.Empty, "praise.ok", null, ImmutableArray<FollowUpAction>.Empty);
}
