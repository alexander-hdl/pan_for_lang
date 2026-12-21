using PenForLang.Core;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;
using PenForLang.Lesson.Session;
using static PenForLang.Lesson.Tests.SessionTestSupport;

namespace PenForLang.Lesson.Tests;

public sealed class SessionRuntimeTests
{
    private static TaskSpec Task(long id, string value, ItemKind kind = ItemKind.Letter) => new()
    {
        Id = new TaskId(id),
        ExerciseCode = "E04",
        Target = new ItemRef(kind, value, kind == ItemKind.Letter ? Style : null),
        Level = SupportLevel.L2,
        Scenario = ScenarioMode.Adaptive,
        FeedbackPolicy = FeedbackPolicyKind.ByStatus,
        Handedness = Handedness.Right,
        Seed = (ulong)id,
        Origin = TaskOrigin.Plan,
    };

    private static SessionPlan PlanOf(params string[] letters) =>
        new([.. letters.Select((l, i) => Task(i + 1, l))], []);

    private static ExerciseResult Result(TaskSpec spec, AttemptOutcome? outcome, ExerciseEndReason end = ExerciseEndReason.Completed, params FollowUpAction[] followUps)
    {
        var facts = outcome is null
            ? []
            : new List<AttemptFacts>
            {
                new()
                {
                    Item = spec.Target.Kind == ItemKind.Letter ? new ItemId(LetterId(spec.Target.Value)) : new ItemId("word/" + spec.Target.Value),
                    Card = CardKind.WriteSoundCursive,
                    ExerciseCode = spec.ExerciseCode,
                    Level = spec.Level,
                    LocalDate = Today,
                    Outcome = outcome.Value,
                    Selection = AxisOutcome.NotCredited,
                    Execution = outcome == AttemptOutcome.Wrong ? AxisOutcome.Failed : AxisOutcome.Ok,
                    Confidence = Confidence.High,
                },
            };
        var attempt = new AttemptRecord
        {
            Task = spec.Id,
            AttemptNo = 1,
            ExerciseCode = spec.ExerciseCode,
            Target = spec.Target,
            Level = spec.Level,
            StartedAt = DateTimeOffset.UnixEpoch,
            Facts = facts,
        };
        return new ExerciseResult(spec.Id, [attempt], end, followUps);
    }

    private static List<TaskSpec> Drain(SessionRuntime rt)
    {
        var all = new List<TaskSpec>();
        for (TaskSpec? t = rt.Next(); t is not null; t = rt.Next())
        {
            all.Add(t);
        }

        return all;
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Wrong_task_returns_after_two_to_four_other_tasks(ulong seed)
    {
        var rt = new SessionRuntime(PlanOf("a", "b", "c", "d", "e", "f", "g", "h", "i", "j"), Config(), new Pcg32(seed));
        TaskSpec first = rt.Next()!;
        rt.Report(Result(first, AttemptOutcome.Wrong), null);
        var issued = new List<TaskSpec> { first };
        issued.AddRange(Drain(rt));
        int again = issued.FindIndex(1, t => t.Target.Value == "a");
        Assert.InRange(again, 3, 5);
        Assert.Equal(TaskOrigin.Requeue, issued[again].Origin);
        Assert.NotEqual(first.Id, issued[again].Id);
        Assert.Equal(11, issued.Count);
    }

    public static TheoryData<ulong> Seeds()
    {
        var data = new TheoryData<ulong>();
        for (ulong s = 1; s <= 50; s++)
        {
            data.Add(s);
        }

        return data;
    }

    [Fact]
    public void Requeue_goes_to_the_end_when_the_tail_is_short()
    {
        var rt = new SessionRuntime(PlanOf("a", "b"), Config(), new Pcg32(3));
        TaskSpec first = rt.Next()!;
        rt.Report(Result(first, AttemptOutcome.Wrong), null);
        Assert.Equal(["b", "a"], Drain(rt).Select(t => t.Target.Value));
    }

    [Fact]
    public void Correct_result_adds_nothing()
    {
        var rt = new SessionRuntime(PlanOf("a", "b"), Config(), new Pcg32(3));
        rt.Report(Result(rt.Next()!, AttemptOutcome.Correct), null);
        Assert.Equal(1, rt.PendingCount);
        Assert.Equal(1, rt.IssuedCount);
        Assert.False(rt.IsFinished);
        _ = rt.Next();
        Assert.True(rt.IsFinished);
        Assert.Null(rt.Next());
    }

    [Fact]
    public void Scenario_requeue_and_card_window_are_honoured_and_scenario_wins()
    {
        var rt = new SessionRuntime(PlanOf("a", "b", "c", "d", "e", "f"), Config(), new Pcg32(9));
        TaskSpec a = rt.Next()!;
        rt.Report(Result(a, AttemptOutcome.Correct, ExerciseEndReason.Completed, new Requeue(1, 1)), new RequeueWindow(4, 4));
        Assert.Equal(["b", "a"], Drain(rt).Take(2).Select(t => t.Target.Value));

        var rt2 = new SessionRuntime(PlanOf("a", "b", "c", "d", "e", "f"), Config(), new Pcg32(9));
        rt2.Report(Result(rt2.Next()!, AttemptOutcome.Correct), new RequeueWindow(4, 4));
        Assert.Equal(["b", "c", "d", "e", "a"], Drain(rt2).Take(5).Select(t => t.Target.Value));
    }

    [Fact]
    public void Wrong_word_uses_the_vocabulary_window()
    {
        SessionPlanConfig c = Config() with { WordRequeue = new RequeueWindow(1, 1) };
        var rt = new SessionRuntime(new SessionPlan([Task(1, "cat", ItemKind.Word), Task(2, "b"), Task(3, "c")], []), c, new Pcg32(1));
        rt.Report(Result(rt.Next()!, AttemptOutcome.Wrong), null);
        Assert.Equal(["b", "cat", "c"], Drain(rt).Select(t => t.Target.Value));
    }

    [Fact]
    public void RetryNowOnce_is_inserted_first_and_only_once_per_task()
    {
        var rt = new SessionRuntime(PlanOf("a", "b", "c"), Config(), new Pcg32(2));
        TaskSpec a = rt.Next()!;
        rt.Report(Result(a, null, ExerciseEndReason.Completed, new RetryNowOnce()), null);
        TaskSpec retry = rt.Next()!;
        Assert.Equal("a", retry.Target.Value);
        Assert.Equal(TaskOrigin.RetryU0, retry.Origin);
        Assert.NotEqual(a.Id, retry.Id);

        rt.Report(Result(retry, null, ExerciseEndReason.Completed, new RetryNowOnce()), null);
        Assert.Equal(["b", "c"], Drain(rt).Select(t => t.Target.Value));
    }

    [Fact]
    public void Requeues_of_one_item_are_capped()
    {
        SessionPlanConfig c = Config();
        var rt = new SessionRuntime(PlanOf("a", "b", "c", "d", "e", "f", "g", "h"), c, new Pcg32(4));
        int appearances = 0;
        for (TaskSpec? t = rt.Next(); t is not null; t = rt.Next())
        {
            if (t.Target.Value == "a")
            {
                appearances++;
                rt.Report(Result(t, AttemptOutcome.Wrong), null);
            }
        }

        Assert.Equal(1 + c.MaxRequeuesPerItem, appearances);
    }

    [Fact]
    public void Interrupted_task_returns_to_the_head_once_with_the_same_id()
    {
        var rt = new SessionRuntime(PlanOf("a", "b"), Config(), new Pcg32(5));
        TaskSpec a = rt.Next()!;
        rt.Report(Result(a, null, ExerciseEndReason.Interrupted), null);
        Assert.Equal(2, rt.PendingCount);
        TaskSpec back = rt.Next()!;
        Assert.Equal(a, back);
        Assert.Equal(1, rt.IssuedCount);

        rt.Report(Result(back, null, ExerciseEndReason.Interrupted), null);
        Assert.Equal(["b"], Drain(rt).Select(t => t.Target.Value));
    }

    [Fact]
    public void Unknown_task_is_rejected()
    {
        var rt = new SessionRuntime(PlanOf("a"), Config(), new Pcg32(1));
        Assert.Throws<InvalidOperationException>(() => rt.Report(Result(Task(99, "z"), AttemptOutcome.Wrong), null));
    }

    [Fact]
    public void Same_random_gives_same_sequence()
    {
        static string Run()
        {
            var rt = new SessionRuntime(PlanOf("a", "b", "c", "d", "e", "f"), Config(), new Pcg32(11));
            var seen = new List<string>();
            for (TaskSpec? t = rt.Next(); t is not null; t = rt.Next())
            {
                seen.Add($"{t.Id.Value}:{t.Target.Value}:{t.Seed}");
                if (t.Target.Value is "a" or "c" && t.Origin == TaskOrigin.Plan)
                {
                    rt.Report(Result(t, AttemptOutcome.Wrong), null);
                }
            }

            return string.Join('|', seen);
        }

        Assert.Equal(Run(), Run());
    }
}
