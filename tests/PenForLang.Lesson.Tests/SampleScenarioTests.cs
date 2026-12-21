using PenForLang.Core;
using PenForLang.Ink;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;
using PenForLang.Lesson.Exercises.Scenarios;
using PenForLang.Testing;
using PenForLang.Testing.Exercises;

namespace PenForLang.Lesson.Tests;

/// <summary>Образцы сценариев (§5.4) на фейк-хосте: ядро работает от примитива до итога.</summary>
public class SampleScenarioTests
{
    private const string Params = """{ "schema": "pfl.exercises.params/1", "E04": { "flashMs": 2000, "attempts": { "min": 2, "max": 3 } } }""";
    private static readonly ItemRef LetterA = new(ItemKind.Letter, "a", new StyleId("zaner-bloser"));

    private static (ExerciseSteps Steps, ImmediateExerciseDelay Delay) Steps()
    {
        var clock = new FakeClock();
        var delay = new ImmediateExerciseDelay(clock);
        return (new ExerciseSteps(clock, delay), delay);
    }

    /// <summary>Скрипт одной попытки E04: показ-вспышка, письмо, (обратная связь), показ эталона для сравнения.</summary>
    private static ScriptedExerciseHost OneAttempt(ScriptedExerciseHost host, bool withFeedback)
    {
        host.ExpectPresent(p =>
        {
            ShowModel model = Assert.IsType<ShowModel>(p.Stimulus);
            Assert.Equal(ModelPosition.Flash, model.Position);
            Assert.Equal(2000, model.DurationMs);   // число — из params.json, не из кода
        });
        host.ExpectInk(ScriptedExerciseHost.Ink(), spec =>
        {
            Assert.Equal(CompletionKind.Letter, spec.Completion.Kind);
            Assert.True(spec.Scaffold.Kinds.HasFlag(ScaffoldKind.Guides));
        });
        if (withFeedback)
        {
            host.ExpectFeedback();
        }

        return host.ExpectPresent(p => Assert.True(Assert.IsType<ShowModel>(p.Stimulus).CompareWithLast));
    }

    [Fact]
    public async Task E04_stops_after_the_minimum_when_attempts_are_good()
    {
        (ExerciseSteps steps, ImmediateExerciseDelay delay) = Steps();
        var evaluation = new ScriptedEvaluationSeam(
        [
            ScenarioTestSupport.Assessment(AttemptOutcome.Correct, ScenarioTestSupport.Praise()),
            ScenarioTestSupport.Assessment(AttemptOutcome.Correct, ScenarioTestSupport.Praise()),
        ]);
        var host = new ScriptedExerciseHost();
        OneAttempt(OneAttempt(host, withFeedback: true), withFeedback: true);

        ExerciseResult result = await new MemoryWriteScenario(steps).RunAsync(
            ScenarioTestSupport.Task("E04", LetterA), ScenarioTestSupport.Context(evaluation, Params), host, CancellationToken.None);

        host.AssertCompleted();
        Assert.Equal(2, result.Attempts.Count);
        Assert.Equal([1, 2], result.Attempts.Select(a => a.AttemptNo));
        Assert.Equal(ExerciseEndReason.Completed, result.End);
        Assert.All(result.Attempts, a => Assert.Equal(InkCompletion.DoneButton, a.Completion));
        Assert.Equal([TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3)], delay.Requested);
        Assert.Equal([AttemptEvaluationMode.Memory, AttemptEvaluationMode.Memory], evaluation.Modes);
    }

    [Fact]
    public async Task E04_makes_a_third_attempt_when_the_second_one_is_wrong()
    {
        (ExerciseSteps steps, _) = Steps();
        var evaluation = new ScriptedEvaluationSeam(
        [
            ScenarioTestSupport.Assessment(AttemptOutcome.Correct),
            ScenarioTestSupport.Assessment(AttemptOutcome.Wrong),
            ScenarioTestSupport.Assessment(AttemptOutcome.Correct),
        ]);
        var host = new ScriptedExerciseHost();
        OneAttempt(OneAttempt(OneAttempt(host, withFeedback: false), withFeedback: false), withFeedback: false);

        ExerciseResult result = await new MemoryWriteScenario(steps).RunAsync(
            ScenarioTestSupport.Task("E04", LetterA), ScenarioTestSupport.Context(evaluation, Params), host, CancellationToken.None);

        host.AssertCompleted();
        Assert.Equal(3, result.Attempts.Count);
    }

    [Fact]
    public async Task E04_cancelled_attempt_is_recorded_without_evaluation_and_the_maximum_still_holds()
    {
        (ExerciseSteps steps, _) = Steps();
        var host = new ScriptedExerciseHost();
        // Первая попытка отменена: оценки и обратной связи нет, зачётных пока 0; всего не больше max = 3.
        host.ExpectPresent();
        host.ExpectInk(ScriptedExerciseHost.Ink(InkCompletion.Cancelled, restarts: 1));
        host.ExpectPresent();
        OneAttempt(OneAttempt(host, withFeedback: false), withFeedback: false);

        ExerciseResult result = await new MemoryWriteScenario(steps).RunAsync(
            ScenarioTestSupport.Task("E04", LetterA), ScenarioTestSupport.Context(paramsJson: Params), host, CancellationToken.None);

        host.AssertCompleted();
        Assert.Equal(3, result.Attempts.Count);
        Assert.Equal(InkCompletion.Cancelled, result.Attempts[0].Completion);
        Assert.Equal(1, result.Attempts[0].Restarts);
        Assert.Empty(result.Attempts[0].Facts);
    }

    [Theory]
    [InlineData(SupportLevel.L2, true)]
    [InlineData(SupportLevel.L1, false)]
    public async Task E04_shows_the_start_dot_only_on_L2(SupportLevel level, bool expectDot)
    {
        (ExerciseSteps steps, _) = Steps();
        var host = new ScriptedExerciseHost();
        host.ExpectPresent();
        host.ExpectInk(ScriptedExerciseHost.Ink(), spec => Assert.Equal(expectDot, spec.Scaffold.Kinds.HasFlag(ScaffoldKind.StartDot)));
        host.ExpectPresent();
        host.ExpectPresent();
        host.ExpectInk(ScriptedExerciseHost.Ink());
        host.ExpectPresent();

        await new MemoryWriteScenario(steps).RunAsync(
            ScenarioTestSupport.Task("E04", LetterA, level), ScenarioTestSupport.Context(paramsJson: Params), host, CancellationToken.None);

        host.AssertCompleted();
    }

    [Fact]
    public async Task E04_without_params_for_its_code_fails_loudly()
    {
        (ExerciseSteps steps, _) = Steps();

        await Assert.ThrowsAsync<ExerciseParamsException>(() => new MemoryWriteScenario(steps).RunAsync(
            ScenarioTestSupport.Task("E04", LetterA), ScenarioTestSupport.Context(), new ScriptedExerciseHost(), CancellationToken.None));
    }

    [Fact]
    public async Task E01_shows_animation_and_printed_form_together_then_waits_for_continue()
    {
        (ExerciseSteps steps, _) = Steps();
        ScriptedExerciseHost host = new ScriptedExerciseHost()
            .ExpectPresent()
            .ExpectWaitContinue(spec => Assert.True(spec.ShowAgainButton));

        ExerciseResult result = await new DemonstrateScenario(steps).RunAsync(
            ScenarioTestSupport.Task("E01", LetterA), ScenarioTestSupport.Context(), host, CancellationToken.None);

        host.AssertCompleted();
        Assert.Empty(result.Attempts);
        Assert.Equal(2, host.VisibleParts.Count);   // одним показом: StimulusSet из двух частей
        Assert.IsType<AnimateModel>(host.VisibleParts[0]);
        Assert.IsType<ShowPrinted>(host.VisibleParts[1]);
        Assert.Equal(HostCallKind.Present, host.Calls[0].Kind);
        Assert.Equal(HostCallKind.WaitContinue, host.Calls[1].Kind);
    }

    [Fact]
    public void Registry_resolves_the_samples_by_code()
    {
        (ExerciseSteps steps, _) = Steps();
        var registry = new ScenarioRegistry([new DemonstrateScenario(steps), new MemoryWriteScenario(steps)]);

        Assert.IsType<MemoryWriteScenario>(registry.Resolve(ScenarioTestSupport.Task("E04", LetterA)));
        Assert.IsType<DemonstrateScenario>(registry.Get("E01"));
    }
}
