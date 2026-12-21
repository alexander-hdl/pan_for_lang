using System.Collections.Immutable;
using PenForLang.Core;
using PenForLang.Ink;
using PenForLang.Lesson.Exercises;
using PenForLang.Testing.Exercises;

namespace PenForLang.Testing.Tests;

public class ScriptedExerciseHostTests
{
    private static readonly ItemRef Cat = new(ItemKind.Word, "cat", null);
    private static readonly ShowImage Image = new(Cat, ImageTiming.AsPrompt);
    private static readonly PlayAudio Audio = new([new AudioKey("word/cat")]);

    private static InkCaptureSpec InkSpec() =>
        new(Cat, ScaffoldSpec.Guides, CompletionPolicy.ForSequence(TimeSpan.FromSeconds(1)), false, false);

    [Fact]
    public async Task Records_every_call_in_order_and_returns_scripted_answers()
    {
        InkAttempt ink = ScriptedExerciseHost.Ink(InkCompletion.Pause, restarts: 2);
        var choice = new ChoiceResponse(1, 800);
        ScriptedExerciseHost host = new ScriptedExerciseHost().ExpectPresent().ExpectInk(ink).ExpectChoice(choice).ExpectWaitContinue();
        InkCaptureSpec spec = InkSpec();

        await host.PresentAsync(Image, ScaffoldSpec.Guides, CancellationToken.None);
        InkAttempt gotInk = await host.CaptureInkAsync(spec, CancellationToken.None);
        ChoiceResponse gotChoice = await host.CaptureChoiceAsync(new ChoiceSpec([], 0, false), CancellationToken.None);
        await host.WaitContinueAsync(new ContinueSpec(), CancellationToken.None);

        Assert.Same(ink, gotInk);
        Assert.Same(choice, gotChoice);
        Assert.Equal(
            [HostCallKind.Present, HostCallKind.CaptureInk, HostCallKind.CaptureChoice, HostCallKind.WaitContinue],
            host.Calls.Select(c => c.Kind));
        Assert.Same(spec, host.Calls[1].Spec);
        host.AssertCompleted();
    }

    [Fact]
    public async Task A_primitive_called_out_of_order_is_caught_with_a_readable_message()
    {
        ScriptedExerciseHost host = new ScriptedExerciseHost().ExpectPresent().ExpectInk(ScriptedExerciseHost.Ink());

        // Сценарий просит письмо раньше показа стимула.
        ScriptMismatchException ex = await Assert.ThrowsAsync<ScriptMismatchException>(
            () => host.CaptureInkAsync(InkSpec(), CancellationToken.None));

        Assert.Contains("expected Present", ex.Message, StringComparison.Ordinal);
        Assert.Contains("called CaptureInk", ex.Message, StringComparison.Ordinal);
        Assert.Empty(host.Calls); // неверный вызов не записан как выполненный
    }

    [Fact]
    public async Task A_call_beyond_the_script_is_caught()
    {
        ScriptedExerciseHost host = new ScriptedExerciseHost().ExpectPresent();
        await host.PresentAsync(Image, ScaffoldSpec.Guides, CancellationToken.None);

        await Assert.ThrowsAsync<ScriptMismatchException>(() => host.PresentAsync(Image, ScaffoldSpec.Guides, CancellationToken.None));
    }

    [Fact]
    public async Task A_scenario_that_stops_early_is_caught_by_AssertCompleted()
    {
        ScriptedExerciseHost host = new ScriptedExerciseHost().ExpectPresent().ExpectWaitContinue();
        await host.PresentAsync(Image, ScaffoldSpec.Guides, CancellationToken.None);

        ScriptMismatchException ex = Assert.Throws<ScriptMismatchException>(host.AssertCompleted);
        Assert.Contains("WaitContinue", ex.Message, StringComparison.Ordinal);
        Assert.Equal(1, host.Remaining);
    }

    [Fact]
    public async Task A_failing_argument_check_surfaces_from_the_call()
    {
        ScriptedExerciseHost host = new ScriptedExerciseHost().ExpectPresent(p => Assert.IsType<ShowImage>(p.Stimulus));

        await Assert.ThrowsAnyAsync<Exception>(() => host.PresentAsync(Audio, ScaffoldSpec.Guides, CancellationToken.None));
    }

    [Fact]
    public async Task PresentAsync_replaces_the_whole_stimulus_area()
    {
        ScriptedExerciseHost host = new ScriptedExerciseHost().ExpectPresent().ExpectPresent();

        await host.PresentAsync(Image, ScaffoldSpec.Guides, CancellationToken.None);
        Assert.Equal<StimulusSpec>([Image], host.VisibleParts);

        await host.PresentAsync(Audio, ScaffoldSpec.Guides, CancellationToken.None);

        // Картинка исчезла: показ не накапливается, стимулы одновременно — только через StimulusSet.
        Assert.Equal<StimulusSpec>([Audio], host.VisibleParts);
        Assert.Equal(2, host.Presented.Count);
    }

    [Fact]
    public async Task StimulusSet_shows_all_its_parts_at_once_and_is_replaced_as_a_whole()
    {
        ScriptedExerciseHost host = new ScriptedExerciseHost().ExpectPresent().ExpectPresent();
        ImmutableArray<StimulusSpec> parts = [Image, Audio];

        await host.PresentAsync(new StimulusSet(parts), ScaffoldSpec.Guides, CancellationToken.None);
        Assert.Equal<StimulusSpec>(parts, host.VisibleParts);

        await host.PresentAsync(Image, ScaffoldSpec.Guides, CancellationToken.None);
        Assert.Equal<StimulusSpec>([Image], host.VisibleParts);
    }

    [Fact]
    public void Nothing_is_visible_before_the_first_present()
    {
        var host = new ScriptedExerciseHost();

        Assert.Null(host.CurrentStimulus);
        Assert.Empty(host.VisibleParts);
    }

    [Fact]
    public async Task ShowAgainRequested_applies_to_one_step_only()
    {
        ScriptedExerciseHost host = new ScriptedExerciseHost()
            .ExpectWaitContinue().ShowAgainDuringLast()
            .ExpectWaitContinue();

        Assert.False(host.ShowAgainRequested);
        await host.WaitContinueAsync(new ContinueSpec(), CancellationToken.None);
        Assert.True(host.ShowAgainRequested);
        await host.WaitContinueAsync(new ContinueSpec(), CancellationToken.None);
        Assert.False(host.ShowAgainRequested);
    }

    [Fact]
    public async Task Response_can_be_a_function_of_the_spec()
    {
        ScriptedExerciseHost host = new ScriptedExerciseHost().ExpectChoice(spec => new ChoiceResponse(spec.CorrectIndex, 500));

        ChoiceResponse answer = await host.CaptureChoiceAsync(new ChoiceSpec([], 2, true), CancellationToken.None);

        Assert.Equal(2, answer.SelectedIndex);
        Assert.Same(answer, host.Calls[0].Response);
    }

    [Fact]
    public async Task ExpectThrows_injects_cancellation_and_records_the_call()
    {
        ScriptedExerciseHost host = new ScriptedExerciseHost().ExpectThrows(HostCallKind.CaptureInk, new OperationCanceledException());

        await Assert.ThrowsAsync<OperationCanceledException>(() => host.CaptureInkAsync(InkSpec(), CancellationToken.None));

        Assert.Equal(HostCallKind.CaptureInk, Assert.Single(host.Calls).Kind);
        host.AssertCompleted();
    }

    [Fact]
    public async Task Lenient_mode_tolerates_extra_and_missing_presents_but_strict_does_not()
    {
        // Скрипт: Present, Ink. Сценарий: Present, Present (лишний), Ink.
        ScriptedExerciseHost strict = new ScriptedExerciseHost().ExpectPresent().ExpectInk(ScriptedExerciseHost.Ink());
        await strict.PresentAsync(Image, ScaffoldSpec.Guides, CancellationToken.None);
        await Assert.ThrowsAsync<ScriptMismatchException>(() => strict.PresentAsync(Audio, ScaffoldSpec.Guides, CancellationToken.None));

        var lenient = new ScriptedExerciseHost { PresentMode = PresentMode.Lenient };
        lenient.ExpectPresent().ExpectInk(ScriptedExerciseHost.Ink());
        await lenient.PresentAsync(Image, ScaffoldSpec.Guides, CancellationToken.None);
        await lenient.PresentAsync(Audio, ScaffoldSpec.Guides, CancellationToken.None);   // лишний
        await lenient.CaptureInkAsync(InkSpec(), CancellationToken.None);
        lenient.AssertCompleted();
        Assert.Equal<StimulusSpec>([Audio], lenient.VisibleParts);

        // Пропущенный показ: сценарий сразу просит письмо.
        var missing = new ScriptedExerciseHost { PresentMode = PresentMode.Lenient };
        missing.ExpectPresent().ExpectInk(ScriptedExerciseHost.Ink());
        await missing.CaptureInkAsync(InkSpec(), CancellationToken.None);
        missing.AssertCompleted();

        // Но порядок остальных примитивов в мягком режиме по-прежнему строгий.
        var order = new ScriptedExerciseHost { PresentMode = PresentMode.Lenient };
        order.ExpectInk(ScriptedExerciseHost.Ink()).ExpectWaitContinue();
        await Assert.ThrowsAsync<ScriptMismatchException>(() => order.WaitContinueAsync(new ContinueSpec(), CancellationToken.None));
    }

    [Fact]
    public async Task Immediate_delay_records_pauses_and_moves_the_fake_clock()
    {
        var clock = new FakeClock();
        var delay = new ImmediateExerciseDelay(clock);

        await delay.DelayAsync(TimeSpan.FromSeconds(3), CancellationToken.None);

        Assert.Equal([TimeSpan.FromSeconds(3)], delay.Requested);
        Assert.Equal(FakeClock.DefaultStart + TimeSpan.FromSeconds(3), clock.UtcNow);
    }
}
