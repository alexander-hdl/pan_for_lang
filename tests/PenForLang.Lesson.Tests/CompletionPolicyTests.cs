using System.Collections.Immutable;
using PenForLang.Ink;
using PenForLang.Lesson.Exercises;
using PenForLang.Testing;
using PenForLang.Testing.Exercises;

namespace PenForLang.Lesson.Tests;

/// <summary>Политика завершения FR-4: чистая функция, автомат и воспроизведение логов пера с длинными паузами. Числа заданы здесь явно.</summary>
public class CompletionPolicyTests
{
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(50);

    // Числа теста (в продукте приходят из thresholds.json).
    internal static readonly CompletionConfig Config = new(
        Word: new KindCompletionConfig(
            TimeSpan.FromMilliseconds(2500), 3.0, TimeSpan.FromMilliseconds(6000), 0.90, RequireRightOfEnd: true,
            TimeSpan.FromMilliseconds(6000), 0.90),
        Letter: new KindCompletionConfig(
            TimeSpan.FromMilliseconds(1200), 3.0, TimeSpan.FromMilliseconds(6000), 0.95, RequireRightOfEnd: false,
            TimeSpan.FromMilliseconds(6000), 0.95),
        PauseStatsMinSamples: 10);

    private static PauseStats Stats(double medianSeconds, int samples = 10) => new(samples, TimeSpan.FromSeconds(medianSeconds));

    private static InkStroke Stroke(int index, double fromSeconds, double toSeconds)
    {
        static PenSample Sample(double t, PenPhase phase) =>
            new((long)(t * 1_000_000), 0, 0, 0.5f, 0, 0, phase, PenButtons.None, SampleFlags.None, 1);
        return new InkStroke(index, [Sample(fromSeconds, PenPhase.Down), Sample(toSeconds, PenPhase.Up)]);
    }

    private static ImmutableArray<InkStroke> Strokes(params (double From, double To)[] spans) =>
        [.. spans.Select((s, i) => Stroke(i, s.From, s.To))];

    private static Func<long, LiveProgress> Progress(params (double FromSeconds, double Fraction, bool Right)[] steps) =>
        us =>
        {
            LiveProgress current = new(0, false);
            foreach ((double from, double fraction, bool right) in steps)
            {
                if (us >= (long)(from * 1_000_000))
                {
                    current = new LiveProgress(fraction, right);
                }
            }

            return current;
        };

    // ---- ForWord / ForLetter: T_end = clamp(max(min, k * median), <= max)

    [Theory]
    [InlineData(0.2, 10, 2500)]   // 3 * 0.2 = 0.6 с < нижней границы
    [InlineData(1.0, 10, 3000)]   // 3 * 1.0 = 3 с
    [InlineData(5.0, 10, 6000)]   // 15 с, ограничено сверху
    [InlineData(1.0, 3, 2500)]    // мало наблюдений — нижняя граница
    public void ForWord_TEnd_follows_median_within_bounds(double medianSeconds, int samples, int expectedMs)
    {
        CompletionPolicy policy = CompletionPolicy.ForWord(Stats(medianSeconds, samples), Config);

        Assert.Equal(TimeSpan.FromMilliseconds(expectedMs), policy.TEnd);
        Assert.Equal(CompletionKind.Word, policy.Kind);
        Assert.True(policy.DoneButton);
        Assert.True(policy.RestartButton);
        Assert.Null(policy.Timer);
        Assert.False(policy.AllowGiveUp);
    }

    [Fact]
    public void ForWord_without_median_uses_lower_bound()
    {
        Assert.Equal(Config.Word.TEndMin, CompletionPolicy.ForWord(PauseStats.Empty, Config).TEnd);
    }

    [Fact]
    public void ForLetter_uses_letter_numbers()
    {
        CompletionPolicy policy = CompletionPolicy.ForLetter(Stats(0.1), Config);

        Assert.Equal(CompletionKind.Letter, policy.Kind);
        Assert.Equal(Config.Letter.TEndMin, policy.TEnd);
        Assert.Equal(0.95, policy.MinProgress);
        Assert.False(policy.RequireRightOfEnd);
    }

    // ---- Decide: чистая функция

    [Fact]
    public void Decide_completes_only_when_all_three_conditions_hold_after_T_end()
    {
        CompletionPolicy policy = CompletionPolicy.ForWord(PauseStats.Empty, Config);
        var done = new LiveProgress(0.95, RightOfEnd: true);
        TimeSpan justOver = policy.TEnd + TimeSpan.FromMilliseconds(1);

        Assert.Equal(CompletionDecision.Continue, policy.Decide(policy.TEnd, done));                 // «дольше», а не «не меньше»
        Assert.Equal(CompletionDecision.Complete, policy.Decide(justOver, done));
        Assert.Equal(CompletionDecision.Continue, policy.Decide(justOver, new LiveProgress(0.89, true)));
        Assert.Equal(CompletionDecision.Continue, policy.Decide(justOver, new LiveProgress(0.95, false)));
    }

    [Fact]
    public void Decide_asks_after_AskAfter_when_progress_is_low_and_never_before()
    {
        CompletionPolicy policy = CompletionPolicy.ForWord(PauseStats.Empty, Config);
        var low = new LiveProgress(0.5, RightOfEnd: false);

        Assert.Equal(CompletionDecision.Continue, policy.Decide(policy.AskAfter, low));
        Assert.Equal(CompletionDecision.Ask, policy.Decide(policy.AskAfter + TimeSpan.FromMilliseconds(1), low));
    }

    [Fact]
    public void Decide_asks_when_progress_is_enough_but_pen_is_not_right_of_end()
    {
        // Расширение FR-4: иначе такая попытка не завершалась бы и не спрашивала — «висела» до «Готово».
        CompletionPolicy policy = CompletionPolicy.ForWord(PauseStats.Empty, Config);

        Assert.Equal(CompletionDecision.Ask, policy.Decide(TimeSpan.FromSeconds(30), new LiveProgress(0.97, RightOfEnd: false)));
    }

    [Fact]
    public void Decide_for_sequence_never_completes_or_asks_by_pause()
    {
        CompletionPolicy policy = CompletionPolicy.ForSequence(TimeSpan.FromSeconds(30));

        Assert.Equal(CompletionDecision.Continue, policy.Decide(TimeSpan.FromHours(1), new LiveProgress(1, true)));
        Assert.False(policy.RestartButton);
        Assert.Equal(TimeSpan.FromSeconds(30), policy.Timer);
    }

    // ---- Логи пера с длинными паузами: не завершается преждевременно и не висит вечно

    [Fact]
    public void Long_pause_inside_the_word_does_not_finish_the_attempt_early()
    {
        // Ребёнок с медленным темпом: медиана 2 с → T_end = 6 с (верхняя граница). Пауза 5 с посреди слова при прогрессе 50% — не конец.
        CompletionPolicy policy = CompletionPolicy.ForWord(Stats(2.0), Config);
        ImmutableArray<InkStroke> strokes = Strokes((0.0, 2.0), (7.0, 9.0));
        Func<long, LiveProgress> progress = Progress((0, 0.2, false), (2.0, 0.5, false), (7.0, 0.7, false), (9.0, 0.97, true));

        CompletionReplay.Outcome outcome = CompletionReplay.Run(policy, strokes, progress, Tick, TimeSpan.FromSeconds(30));

        // Завершение — только после последнего штриха (9 с) и T_end (6 с), не в паузе 2…7 с.
        Assert.NotNull(outcome.CompletedAt);
        Assert.True(outcome.CompletedAt > TimeSpan.FromSeconds(9) + policy.TEnd);
        Assert.True(outcome.CompletedAt <= TimeSpan.FromSeconds(9) + policy.TEnd + (2 * Tick));
        Assert.Equal(InkCompletion.Pause, outcome.Reason);
        Assert.Empty(outcome.AskTimes);
    }

    [Fact]
    public void Mid_word_pause_with_high_progress_but_not_right_of_end_never_auto_completes()
    {
        CompletionPolicy policy = CompletionPolicy.ForWord(PauseStats.Empty, Config);
        ImmutableArray<InkStroke> strokes = Strokes((0.0, 3.0));
        Func<long, LiveProgress> progress = Progress((0, 0.97, false)); // 97%, но перо не правее конца

        CompletionReplay.Outcome outcome = CompletionReplay.Run(policy, strokes, progress, Tick, TimeSpan.FromMinutes(2));

        Assert.Null(outcome.CompletedAt);
        Assert.Single(outcome.AskTimes); // вопрос задан один раз и не мигает на каждом тике
    }

    [Fact]
    public void Stalled_attempt_is_asked_once_after_AskAfter_and_is_never_cut_off()
    {
        CompletionPolicy policy = CompletionPolicy.ForWord(PauseStats.Empty, Config);
        ImmutableArray<InkStroke> strokes = Strokes((0.0, 1.0));
        Func<long, LiveProgress> progress = Progress((0, 0.4, false));

        CompletionReplay.Outcome outcome = CompletionReplay.Run(policy, strokes, progress, Tick, TimeSpan.FromMinutes(5));

        Assert.Null(outcome.CompletedAt);
        TimeSpan ask = Assert.Single(outcome.AskTimes);
        Assert.True(ask > TimeSpan.FromSeconds(1) + policy.AskAfter);
        Assert.True(ask <= TimeSpan.FromSeconds(1) + policy.AskAfter + (2 * Tick));
    }

    [Fact]
    public void Writing_again_hides_the_question_and_a_later_pause_asks_again()
    {
        var clock = new FakeClock();
        var tracker = new CompletionTracker(CompletionPolicy.ForWord(PauseStats.Empty, Config), clock);
        var low = new LiveProgress(0.4, false);
        tracker.Start();
        tracker.PenDown();
        tracker.PenUp();

        clock.Advance(TimeSpan.FromSeconds(7));
        Assert.Equal(CompletionDecision.Ask, tracker.Poll(low));
        Assert.True(tracker.AskVisible);

        tracker.PenDown();
        Assert.False(tracker.AskVisible);
        Assert.Equal(CompletionDecision.Continue, tracker.Poll(low));

        tracker.PenUp();
        clock.Advance(TimeSpan.FromSeconds(7));
        Assert.Equal(CompletionDecision.Ask, tracker.Poll(low));
    }

    [Fact]
    public void KeepWriting_restarts_the_pause_countdown()
    {
        var clock = new FakeClock();
        var tracker = new CompletionTracker(CompletionPolicy.ForWord(PauseStats.Empty, Config), clock);
        var low = new LiveProgress(0.4, false);
        tracker.PenDown();
        tracker.PenUp();
        clock.Advance(TimeSpan.FromSeconds(7));
        Assert.Equal(CompletionDecision.Ask, tracker.Poll(low));

        tracker.KeepWriting();
        Assert.False(tracker.AskVisible);
        clock.Advance(TimeSpan.FromSeconds(3));
        Assert.Equal(CompletionDecision.Continue, tracker.Poll(low));
        clock.Advance(TimeSpan.FromSeconds(4));
        Assert.Equal(CompletionDecision.Ask, tracker.Poll(low));
    }

    [Fact]
    public void Long_wait_before_the_first_stroke_is_not_a_completion_or_a_question()
    {
        var clock = new FakeClock();
        var tracker = new CompletionTracker(CompletionPolicy.ForWord(PauseStats.Empty, Config), clock);
        tracker.Start();

        clock.Advance(TimeSpan.FromMinutes(10));

        Assert.Equal(CompletionDecision.Continue, tracker.Poll(new LiveProgress(1, true)));
        Assert.Null(tracker.Reason);
    }

    [Fact]
    public void Sprint_ends_only_by_timer_even_while_the_pen_is_down()
    {
        var clock = new FakeClock();
        var tracker = new CompletionTracker(CompletionPolicy.ForSequence(TimeSpan.FromSeconds(30)), clock);
        tracker.Start();
        tracker.PenDown();

        clock.Advance(TimeSpan.FromSeconds(29));
        Assert.Equal(CompletionDecision.Continue, tracker.Poll(new LiveProgress(1, true)));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(CompletionDecision.Complete, tracker.Poll(new LiveProgress(1, true)));
        Assert.Equal(InkCompletion.Timer, tracker.Reason);
    }

    // ---- Кнопки

    [Fact]
    public void Done_button_works_any_time_and_latches_the_reason()
    {
        var clock = new FakeClock();
        var tracker = new CompletionTracker(CompletionPolicy.ForWord(PauseStats.Empty, Config), clock);
        tracker.PenDown();

        tracker.Done();
        clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(InkCompletion.DoneButton, tracker.Reason);
        Assert.Equal(CompletionDecision.Complete, tracker.Poll(new LiveProgress(0, false)));
        Assert.Equal(InkCompletion.DoneButton, tracker.Reason); // повторный опрос не подменяет причину
    }

    [Fact]
    public void Confirming_the_question_gives_AskedConfirmed()
    {
        var tracker = new CompletionTracker(CompletionPolicy.ForWord(PauseStats.Empty, Config), new FakeClock());

        tracker.ConfirmAsk();

        Assert.Equal(InkCompletion.AskedConfirmed, tracker.Reason);
    }

    [Fact]
    public void GiveUp_requires_AllowGiveUp()
    {
        CompletionPolicy forbidden = CompletionPolicy.ForWord(PauseStats.Empty, Config);
        Assert.Throws<InvalidOperationException>(() => new CompletionTracker(forbidden, new FakeClock()).GiveUp());

        var tracker = new CompletionTracker(forbidden with { AllowGiveUp = true }, new FakeClock());
        tracker.GiveUp();
        Assert.Equal(InkCompletion.GiveUp, tracker.Reason);
    }

    [Fact]
    public void Restart_is_inactive_while_the_pen_is_down_and_counts_otherwise()
    {
        var clock = new FakeClock();
        var tracker = new CompletionTracker(CompletionPolicy.ForWord(PauseStats.Empty, Config), clock);
        tracker.PenDown();

        Assert.False(tracker.CanRestart);
        Assert.False(tracker.Restart());

        tracker.PenUp();
        Assert.True(tracker.Restart());
        Assert.True(tracker.Restart());
        Assert.Equal(2, tracker.Restarts);

        // После «Заново» холст пуст: пауза сброшена, автозавершение невозможно, пока ребёнок не напишет заново.
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(CompletionDecision.Continue, tracker.Poll(new LiveProgress(1, true)));
    }

    [Fact]
    public void Restart_button_can_be_disabled_by_the_policy()
    {
        var tracker = new CompletionTracker(
            CompletionPolicy.ForWord(PauseStats.Empty, Config) with { RestartButton = false }, new FakeClock());
        tracker.PenDown();
        tracker.PenUp();

        Assert.False(tracker.Restart());
    }
}
