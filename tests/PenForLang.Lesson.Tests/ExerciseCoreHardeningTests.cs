using System.Collections.Immutable;
using PenForLang.Core;
using PenForLang.Ink;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;
using PenForLang.Lesson.Exercises.Scenarios;
using PenForLang.Testing;
using PenForLang.Testing.Exercises;

namespace PenForLang.Lesson.Tests;

/// <summary>Правки повторного ревью T1.25: флаг «Покажи ещё раз», штрих из одного отсчёта, проверка чисел, отмена, границы параметров.</summary>
public class ExerciseCoreHardeningTests
{
    private const string Params = """{ "schema": "pfl.exercises.params/1", "E04": { "flashMs": 2000, "attempts": { "min": 2, "max": 3 } } }""";
    private static readonly ItemRef LetterA = new(ItemKind.Letter, "a", new StyleId("zaner-bloser"));

    private static ExerciseSteps NewSteps()
    {
        var clock = new FakeClock();
        return new ExerciseSteps(clock, new ImmediateExerciseDelay(clock));
    }

    // ---- 1. «Покажи ещё раз» во время письма не теряется после обратной связи

    [Fact]
    public async Task Show_again_pressed_while_writing_is_recorded_even_though_feedback_follows()
    {
        ExerciseSteps steps = NewSteps();
        TaskSpec task = ScenarioTestSupport.Task("E04", LetterA);
        ExerciseContext ctx = ScenarioTestSupport.Context(new ScriptedEvaluationSeam(
            [ScenarioTestSupport.Assessment(AttemptOutcome.Correct, ScenarioTestSupport.Praise())]));
        ScriptedExerciseHost host = new ScriptedExerciseHost().ExpectInk(ScriptedExerciseHost.Ink()).ShowAgainDuringLast().ExpectFeedback();

        AttemptRecord record = await steps.WriteEvaluateFeedbackAsync(
            task, ctx, host, steps.InkSpec(task, ctx, startDot: false, CompletionKind.Letter), AttemptEvaluationMode.Memory, 1, CancellationToken.None);

        host.AssertCompleted();
        Assert.True(record.ShowAgainUsed);
    }

    [Fact]
    public async Task Show_again_not_pressed_is_false()
    {
        ExerciseSteps steps = NewSteps();
        TaskSpec task = ScenarioTestSupport.Task("E04", LetterA);
        ExerciseContext ctx = ScenarioTestSupport.Context(new ScriptedEvaluationSeam(
            [ScenarioTestSupport.Assessment(AttemptOutcome.Correct, ScenarioTestSupport.Praise())]));
        ScriptedExerciseHost host = new ScriptedExerciseHost().ExpectInk(ScriptedExerciseHost.Ink()).ExpectFeedback();

        AttemptRecord record = await steps.WriteEvaluateFeedbackAsync(
            task, ctx, host, steps.InkSpec(task, ctx, startDot: false, CompletionKind.Letter), AttemptEvaluationMode.Memory, 1, CancellationToken.None);

        Assert.False(record.ShowAgainUsed);
    }

    // ---- 2. Штрих из одного отсчёта (точка над i/j) не вешает воспроизведение

    [Fact]
    public void A_single_sample_stroke_does_not_leave_the_pen_down_forever()
    {
        var config = CompletionPolicyTests.Config;
        CompletionPolicy policy = CompletionPolicy.ForWord(PauseStats.Empty, config);
        PenSample Sample(double t, PenPhase phase) =>
            new((long)(t * 1_000_000), 0, 0, 0.5f, 0, 0, phase, PenButtons.None, SampleFlags.None, 1);
        ImmutableArray<InkStroke> strokes = [new InkStroke(0, [Sample(1.0, PenPhase.Down)])];

        CompletionReplay.Outcome outcome = CompletionReplay.Run(
            policy, strokes, _ => new LiveProgress(1.0, true), TimeSpan.FromMilliseconds(50), TimeSpan.FromSeconds(30));

        Assert.NotNull(outcome.CompletedAt);
        Assert.Equal(InkCompletion.Pause, outcome.Reason);
        Assert.True(outcome.CompletedAt > TimeSpan.FromSeconds(1) + policy.TEnd);
    }

    // ---- 3. Числа завершения проверяются при создании

    private static KindCompletionConfig Kind(
        double minMs = 1000, double factor = 3.0, double maxMs = 6000, double progress = 0.9, double askMs = 6000) =>
        new(TimeSpan.FromMilliseconds(minMs), factor, TimeSpan.FromMilliseconds(maxMs), progress, true, TimeSpan.FromMilliseconds(askMs));

    [Fact]
    public void A_consistent_kind_config_is_accepted_including_the_boundaries()
    {
        _ = Kind();
        _ = Kind(minMs: 6000, maxMs: 6000, progress: 1.0, askMs: 6000);   // TEndMin = TEndMax, MinProgress = 1, AskAfter = TEndMax
    }

    [Theory]
    [InlineData(0, 3.0, 6000, 0.9, 6000)]       // TEndMin = 0
    [InlineData(-1, 3.0, 6000, 0.9, 6000)]      // TEndMin < 0
    [InlineData(7000, 3.0, 6000, 0.9, 8000)]    // TEndMin > TEndMax
    [InlineData(1000, 3.0, 6000, 0.9, 5999)]    // AskAfter < TEndMax
    [InlineData(1000, 3.0, 6000, 0.0, 6000)]    // MinProgress = 0
    [InlineData(1000, 3.0, 6000, 1.01, 6000)]   // MinProgress > 1
    [InlineData(1000, 3.0, 6000, double.NaN, 6000)]
    [InlineData(1000, 0.0, 6000, 0.9, 6000)]    // factor = 0
    [InlineData(1000, -2.0, 6000, 0.9, 6000)]
    [InlineData(1000, double.NaN, 6000, 0.9, 6000)]
    public void Inconsistent_kind_config_is_rejected_at_creation(double minMs, double factor, double maxMs, double progress, double askMs)
    {
        Assert.Throws<ArgumentException>(() => Kind(minMs, factor, maxMs, progress, askMs));
    }

    [Fact]
    public void A_kind_config_copied_with_bad_numbers_is_caught_by_Validate()
    {
        KindCompletionConfig bad = Kind() with { MinProgress = 2.0 };   // with не вызывает конструктор

        Assert.Throws<ArgumentException>(bad.Validate);
        CompletionConfig config = new CompletionConfig(Kind(), Kind(), 10) with { Word = bad };
        Assert.Throws<ArgumentException>(config.Validate);   // и вложенный вид проверяется
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Pause_stats_min_samples_must_be_at_least_one(int samples)
    {
        Assert.Throws<ArgumentException>(() => new CompletionConfig(Kind(), Kind(), samples));
        _ = new CompletionConfig(Kind(), Kind(), 1);
    }

    // ---- 4. Отмена урока = прерывание; прочие исключения — ошибка

    [Fact]
    public async Task E04_cancellation_through_the_token_yields_an_interrupted_result_with_the_attempts_already_made()
    {
        ExerciseSteps steps = NewSteps();
        using var cts = new CancellationTokenSource();
        var evaluation = new ScriptedEvaluationSeam([ScenarioTestSupport.Assessment(AttemptOutcome.Wrong, ScenarioTestSupport.Praise())]);
        ScriptedExerciseHost host = new ScriptedExerciseHost();
        host.ExpectPresent().ExpectInk(ScriptedExerciseHost.Ink()).ExpectFeedback().ExpectPresent();   // попытка 1
        host.ExpectPresent().ExpectInk(_ =>
        {
            cts.Cancel();                                   // ребёнок закрыл урок во время письма
            throw new OperationCanceledException(cts.Token);
        });

        ExerciseResult result = await new MemoryWriteScenario(steps).RunAsync(
            ScenarioTestSupport.Task("E04", LetterA), ScenarioTestSupport.Context(evaluation, Params), host, cts.Token);

        Assert.Equal(ExerciseEndReason.Interrupted, result.End);
        Assert.Equal(AttemptOutcome.Wrong, Assert.Single(result.Attempts).Facts[0].Outcome);
    }

    [Fact]
    public async Task E01_cancellation_through_the_token_yields_an_interrupted_result()
    {
        ExerciseSteps steps = NewSteps();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        ScriptedExerciseHost host = new ScriptedExerciseHost().ExpectThrows(HostCallKind.Present, new OperationCanceledException(cts.Token));

        ExerciseResult result = await new DemonstrateScenario(steps).RunAsync(
            ScenarioTestSupport.Task("E01", LetterA), ScenarioTestSupport.Context(), host, cts.Token);

        Assert.Equal(ExerciseEndReason.Interrupted, result.End);
        Assert.Empty(result.Attempts);
    }

    [Fact]
    public async Task An_OperationCanceledException_without_a_cancelled_token_is_an_error_not_an_interruption()
    {
        ExerciseSteps steps = NewSteps();
        ScriptedExerciseHost host = new ScriptedExerciseHost().ExpectPresent().ExpectThrows(HostCallKind.CaptureInk, new OperationCanceledException());

        await Assert.ThrowsAsync<OperationCanceledException>(() => new MemoryWriteScenario(steps).RunAsync(
            ScenarioTestSupport.Task("E04", LetterA), ScenarioTestSupport.Context(paramsJson: Params), host, CancellationToken.None));
    }

    [Fact]
    public async Task An_evaluator_exception_propagates_out_of_the_scenario()
    {
        ExerciseSteps steps = NewSteps();
        ScriptedExerciseHost host = new ScriptedExerciseHost().ExpectPresent().ExpectInk(ScriptedExerciseHost.Ink());

        await Assert.ThrowsAsync<InvalidOperationException>(() => new MemoryWriteScenario(steps).RunAsync(
            ScenarioTestSupport.Task("E04", LetterA), ScenarioTestSupport.Context(new ThrowingSeam(), Params), host, CancellationToken.None));
    }

    private sealed class ThrowingSeam : IAttemptEvaluationSeam
    {
        public Task<AttemptAssessment> AssessAsync(TaskSpec task, InkAttempt ink, AttemptEvaluationMode mode, CancellationToken ct) =>
            throw new InvalidOperationException("evaluator failure");
    }

    // ---- 5. Скрытые умолчания и границы

    [Theory]
    [InlineData("""{ "schema": "pfl.exercises.params/1", "E04": { "flashMs": 0, "attempts": { "min": 1, "max": 2 } } }""")]
    [InlineData("""{ "schema": "pfl.exercises.params/1", "E04": { "flashMs": -5, "attempts": { "min": 1, "max": 2 } } }""")]
    [InlineData("""{ "schema": "pfl.exercises.params/1", "E04": { "flashMs": 2000, "attempts": { "min": 0, "max": 0 } } }""")]
    public void Memory_params_with_non_positive_flash_or_zero_max_attempts_are_a_parse_error(string json)
    {
        ExerciseParams p = ExerciseParamsLoader.Load(new InMemoryContentSource().Add(ExerciseParamsLoader.DefaultPath, json), ScenarioTestSupport.Catalog);

        Assert.Throws<ExerciseParamsException>(() => p.For<MemoryParams>("E04"));
    }

    [Fact]
    public void Memory_params_allow_a_zero_minimum_when_the_maximum_is_positive()
    {
        const string json = """{ "schema": "pfl.exercises.params/1", "E04": { "flashMs": 500, "attempts": { "min": 0, "max": 1 } } }""";
        ExerciseParams p = ExerciseParamsLoader.Load(new InMemoryContentSource().Add(ExerciseParamsLoader.DefaultPath, json), ScenarioTestSupport.Catalog);

        Assert.Equal(new AttemptRange(0, 1), p.For<MemoryParams>("E04").Attempts);
    }

    [Fact]
    public async Task The_scripted_evaluation_seam_throws_when_its_queue_is_exhausted()
    {
        var seam = new ScriptedEvaluationSeam([]);
        TaskSpec task = ScenarioTestSupport.Task("E04", LetterA);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            seam.AssessAsync(task, ScriptedExerciseHost.Ink(), AttemptEvaluationMode.Memory, CancellationToken.None));
    }

    [Fact]
    public void The_sprint_timer_fires_at_exactly_the_configured_time()
    {
        CompletionPolicy policy = CompletionPolicy.ForSequence(TimeSpan.FromSeconds(30));

        Assert.False(policy.IsTimerExpired(TimeSpan.FromSeconds(30) - TimeSpan.FromTicks(1)));
        Assert.True(policy.IsTimerExpired(TimeSpan.FromSeconds(30)));   // >=: зафиксированное поведение
    }
}
