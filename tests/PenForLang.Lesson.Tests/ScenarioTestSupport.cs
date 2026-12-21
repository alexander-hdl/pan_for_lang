using System.Collections.Immutable;
using PenForLang.Core;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;
using PenForLang.Lesson.Feedback;
using PenForLang.Testing.Exercises;

namespace PenForLang.Lesson.Tests;

internal static class ScenarioTestSupport
{
    public static readonly IReadOnlySet<string> Catalog = new HashSet<string> { "E01", "E02", "E03", "E04", "E07", "E14", "E14a", "E15", "E16", "E21", "E37", "E39" };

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

    public static ExerciseContext Context(IAttemptEvaluationSeam? evaluation = null, string? paramsJson = null, CurriculumView? curriculum = null)
    {
        ExerciseParams p = paramsJson is null
            ? ExerciseParams.Empty
            : ExerciseParamsLoader.Load(new InMemoryContentSource().Add(ExerciseParamsLoader.DefaultPath, paramsJson), Catalog);
        return new ExerciseContext
        {
            Knowledge = new KnowledgeView { DefaultMemoryDelay = TimeSpan.FromSeconds(3) },
            Params = p,
            SessionInk = new SessionInkMemory(),
            Hints = new HintHistory(),
            Pauses = PauseStats.Empty,
            Curriculum = curriculum ?? new CurriculumView(),
            Completion = CompletionPolicyTests.Config,
            Evaluation = evaluation ?? new ScriptedEvaluationSeam([]),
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

    /// <summary>Шов, отвечающий «оценки нет» ровно <paramref name="count"/> раз (очередь шва строгая: лишний вызов — ошибка теста).</summary>
    public static ScriptedEvaluationSeam NoAssessments(int count) =>
        new(Enumerable.Repeat(AttemptAssessment.None, count));

    public static FeedbackPlan Praise() =>
        new(FeedbackPolicyKind.ByStatus, null, ImmutableArray<FeedbackHighlight>.Empty, "praise.ok", null, ImmutableArray<FollowUpAction>.Empty);
}
