using System.Collections.Immutable;
using PenForLang.Core;
using PenForLang.Ink;
using PenForLang.Lesson.Exercises;
using PenForLang.Lesson.Feedback;

namespace PenForLang.Testing.Exercises;

/// <summary>Вид вызова примитива хоста.</summary>
public enum HostCallKind
{
    /// <summary><see cref="IExerciseHost.PresentAsync"/>.</summary>
    Present,

    /// <summary><see cref="IExerciseHost.WaitContinueAsync"/>.</summary>
    WaitContinue,

    /// <summary><see cref="IExerciseHost.CaptureInkAsync"/>.</summary>
    CaptureInk,

    /// <summary><see cref="IExerciseHost.CaptureChoiceAsync"/>.</summary>
    CaptureChoice,

    /// <summary><see cref="IExerciseHost.CaptureTilesAsync"/>.</summary>
    CaptureTiles,

    /// <summary><see cref="IExerciseHost.CaptureSelfAssessAsync"/>.</summary>
    CaptureSelfAssess,

    /// <summary><see cref="IExerciseHost.CaptureSelfMarkAsync"/>.</summary>
    CaptureSelfMark,

    /// <summary><see cref="IExerciseHost.CaptureConfirmAsync"/>.</summary>
    CaptureConfirm,

    /// <summary><see cref="IExerciseHost.ShowFeedbackAsync"/>.</summary>
    ShowFeedback,

    /// <summary><see cref="IExerciseHost.ShowLiveCueAsync"/>.</summary>
    ShowLiveCue,
}

/// <summary>Записанный вызов примитива: порядковый номер, вид, аргумент и выданный ответ (если был).</summary>
/// <param name="Index">Порядковый номер вызова с нуля.</param>
/// <param name="Kind">Вид.</param>
/// <param name="Spec">Аргумент (спецификация, план или подсказка); для <see cref="HostCallKind.Present"/> — <see cref="PresentedStimulus"/>.</param>
/// <param name="Response">Ответ скрипта; <c>null</c>, если примитив ответа не возвращает.</param>
public sealed record HostCall(int Index, HostCallKind Kind, object Spec, object? Response);

/// <summary>Аргументы <see cref="IExerciseHost.PresentAsync"/>.</summary>
/// <param name="Stimulus">Стимул.</param>
/// <param name="Scaffold">Опоры.</param>
public sealed record PresentedStimulus(StimulusSpec Stimulus, ScaffoldSpec Scaffold);

/// <summary>Сценарий вызвал примитив не тот, что ждал скрипт, вызвал сверх скрипта или не дошёл до конца скрипта.</summary>
public sealed class ScriptMismatchException : Exception
{
    /// <summary>Создаёт исключение.</summary>
    public ScriptMismatchException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// Фейк-хост по сценарию-скрипту (ARCHITECTURE.md §5.6, §10.1): скрипт — упорядоченный список ожидаемых вызовов примитивов с заранее заданными ответами.
/// Хост записывает каждый вызов (<see cref="Calls"/>), отдаёт ответ и бросает <see cref="ScriptMismatchException"/>, если сценарий вызвал примитив
/// не в том порядке, сверх скрипта или (в <see cref="AssertCompleted"/>) не выполнил весь скрипт. Моделирует семантику
/// «<c>PresentAsync</c> заменяет всю область стимула»: <see cref="CurrentStimulus"/> — последний показанный стимул.
/// </summary>
public sealed class ScriptedExerciseHost : IExerciseHost
{
    private sealed record Step(HostCallKind Kind, Func<object, object?> Run);

    private readonly List<Step> _script = [];
    private readonly List<HostCall> _calls = [];
    private readonly List<PresentedStimulus> _presented = [];
    private int _next;

    /// <summary>Все вызовы по порядку.</summary>
    public IReadOnlyList<HostCall> Calls => _calls;

    /// <summary>Все показы по порядку (каждый заменил предыдущий).</summary>
    public IReadOnlyList<PresentedStimulus> Presented => _presented;

    /// <summary>Стимул, видимый сейчас: последний <see cref="IExerciseHost.PresentAsync"/> целиком заменяет область стимула; <c>null</c> — ничего не показано.</summary>
    public PresentedStimulus? CurrentStimulus => _presented.Count == 0 ? null : _presented[^1];

    /// <summary>Части видимого стимула: у <see cref="StimulusSet"/> — его части, у простого стимула — он сам, иначе пусто.</summary>
    public IReadOnlyList<StimulusSpec> VisibleParts => CurrentStimulus?.Stimulus switch
    {
        null => [],
        StimulusSet set => set.Parts,
        StimulusSpec single => [single],
    };

    /// <summary>Сколько шагов скрипта ещё не выполнено.</summary>
    public int Remaining => _script.Count - _next;

    /// <inheritdoc cref="IExerciseHost.ShowAgainRequested" />
    public bool ShowAgainRequested { get; set; }

    /// <summary>Ждёт показа стимула; <paramref name="check"/> проверяет аргументы.</summary>
    public ScriptedExerciseHost ExpectPresent(Action<PresentedStimulus>? check = null) =>
        Add(HostCallKind.Present, arg =>
        {
            check?.Invoke((PresentedStimulus)arg);
            return null;
        });

    /// <summary>Ждёт <c>WaitContinueAsync</c>.</summary>
    public ScriptedExerciseHost ExpectWaitContinue(Action<ContinueSpec>? check = null) =>
        Add(HostCallKind.WaitContinue, arg =>
        {
            check?.Invoke((ContinueSpec)arg);
            return null;
        });

    /// <summary>Ждёт ввод пером и отдаёт <paramref name="response"/>.</summary>
    public ScriptedExerciseHost ExpectInk(InkAttempt response, Action<InkCaptureSpec>? check = null) =>
        Add(HostCallKind.CaptureInk, arg =>
        {
            check?.Invoke((InkCaptureSpec)arg);
            return response;
        });

    /// <summary>Ждёт выбор и отдаёт <paramref name="response"/>.</summary>
    public ScriptedExerciseHost ExpectChoice(ChoiceResponse response, Action<ChoiceSpec>? check = null) =>
        Add(HostCallKind.CaptureChoice, arg =>
        {
            check?.Invoke((ChoiceSpec)arg);
            return response;
        });

    /// <summary>Ждёт сборку из фишек и отдаёт <paramref name="response"/>.</summary>
    public ScriptedExerciseHost ExpectTiles(TileResponse response, Action<TileSpec>? check = null) =>
        Add(HostCallKind.CaptureTiles, arg =>
        {
            check?.Invoke((TileSpec)arg);
            return response;
        });

    /// <summary>Ждёт самооценку и отдаёт <paramref name="response"/>.</summary>
    public ScriptedExerciseHost ExpectSelfAssess(SelfAssessResponse response, Action<SelfAssessSpec>? check = null) =>
        Add(HostCallKind.CaptureSelfAssess, arg =>
        {
            check?.Invoke((SelfAssessSpec)arg);
            return response;
        });

    /// <summary>Ждёт самоотметку и отдаёт <paramref name="response"/>.</summary>
    public ScriptedExerciseHost ExpectSelfMark(SelfMarkResponse response, Action<SelfMarkSpec>? check = null) =>
        Add(HostCallKind.CaptureSelfMark, arg =>
        {
            check?.Invoke((SelfMarkSpec)arg);
            return response;
        });

    /// <summary>Ждёт подтверждение взрослого и отдаёт <paramref name="response"/>.</summary>
    public ScriptedExerciseHost ExpectConfirm(ConfirmResponse response, Action<ConfirmSpec>? check = null) =>
        Add(HostCallKind.CaptureConfirm, arg =>
        {
            check?.Invoke((ConfirmSpec)arg);
            return response;
        });

    /// <summary>Ждёт показа обратной связи.</summary>
    public ScriptedExerciseHost ExpectFeedback(Action<FeedbackPlan>? check = null) =>
        Add(HostCallKind.ShowFeedback, arg =>
        {
            check?.Invoke((FeedbackPlan)arg);
            return null;
        });

    /// <summary>Ждёт живой подсказки.</summary>
    public ScriptedExerciseHost ExpectLiveCue(Action<LiveCue>? check = null) =>
        Add(HostCallKind.ShowLiveCue, arg =>
        {
            check?.Invoke((LiveCue)arg);
            return null;
        });

    /// <summary>Проверяет, что сценарий выполнил весь скрипт.</summary>
    /// <exception cref="ScriptMismatchException">Остались невыполненные шаги.</exception>
    public void AssertCompleted()
    {
        if (Remaining > 0)
        {
            string left = string.Join(", ", _script.Skip(_next).Select(s => s.Kind));
            throw new ScriptMismatchException($"The scenario finished after {_next} of {_script.Count} scripted calls; not called: {left}.");
        }
    }

    /// <summary>Простая попытка письма для скрипта: без штрихов, с заданным способом завершения.</summary>
    public static InkAttempt Ink(InkCompletion completion = InkCompletion.DoneButton, int restarts = 0)
    {
        var guides = new GuideFrame(0, 100, 30, 4, 60, null, new StyleId("zaner-bloser"));
        var device = new PenDeviceInfo("Scripted", PenSourceKind.Replay, null, null, null, false, PenTimestampKind.Qpc);
        return new InkAttempt([], guides, device, null, completion, restarts, []);
    }

    /// <inheritdoc />
    public Task PresentAsync(StimulusSpec stimulus, ScaffoldSpec scaffold, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(stimulus);
        ArgumentNullException.ThrowIfNull(scaffold);
        var presented = new PresentedStimulus(stimulus, scaffold);
        Take(HostCallKind.Present, presented);
        _presented.Add(presented);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task WaitContinueAsync(ContinueSpec spec, CancellationToken ct)
    {
        Take(HostCallKind.WaitContinue, spec);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<InkAttempt> CaptureInkAsync(InkCaptureSpec spec, CancellationToken ct) =>
        Task.FromResult((InkAttempt)Take(HostCallKind.CaptureInk, spec)!);

    /// <inheritdoc />
    public Task<ChoiceResponse> CaptureChoiceAsync(ChoiceSpec spec, CancellationToken ct) =>
        Task.FromResult((ChoiceResponse)Take(HostCallKind.CaptureChoice, spec)!);

    /// <inheritdoc />
    public Task<TileResponse> CaptureTilesAsync(TileSpec spec, CancellationToken ct) =>
        Task.FromResult((TileResponse)Take(HostCallKind.CaptureTiles, spec)!);

    /// <inheritdoc />
    public Task<SelfAssessResponse> CaptureSelfAssessAsync(SelfAssessSpec spec, CancellationToken ct) =>
        Task.FromResult((SelfAssessResponse)Take(HostCallKind.CaptureSelfAssess, spec)!);

    /// <inheritdoc />
    public Task<SelfMarkResponse> CaptureSelfMarkAsync(SelfMarkSpec spec, CancellationToken ct) =>
        Task.FromResult((SelfMarkResponse)Take(HostCallKind.CaptureSelfMark, spec)!);

    /// <inheritdoc />
    public Task<ConfirmResponse> CaptureConfirmAsync(ConfirmSpec spec, CancellationToken ct) =>
        Task.FromResult((ConfirmResponse)Take(HostCallKind.CaptureConfirm, spec)!);

    /// <inheritdoc />
    public Task ShowFeedbackAsync(FeedbackPlan plan, CancellationToken ct)
    {
        Take(HostCallKind.ShowFeedback, plan);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task ShowLiveCueAsync(LiveCue cue, CancellationToken ct)
    {
        Take(HostCallKind.ShowLiveCue, cue);
        return Task.CompletedTask;
    }

    private ScriptedExerciseHost Add(HostCallKind kind, Func<object, object?> run)
    {
        _script.Add(new Step(kind, run));
        return this;
    }

    private object? Take(HostCallKind actual, object arg)
    {
        ArgumentNullException.ThrowIfNull(arg);
        if (_next >= _script.Count)
        {
            throw new ScriptMismatchException(
                $"Call #{_calls.Count} {actual} is beyond the script ({_script.Count} calls).");
        }

        Step step = _script[_next];
        if (step.Kind != actual)
        {
            throw new ScriptMismatchException(
                $"Call #{_calls.Count}: the script expected {step.Kind}, the scenario called {actual}.");
        }

        object? response = step.Run(arg);
        _next++;
        _calls.Add(new HostCall(_calls.Count, actual, arg, response));
        return response;
    }
}

/// <summary>Мгновенное ожидание для тестов: запоминает запрошенные паузы и сдвигает <see cref="FakeClock"/>.</summary>
public sealed class ImmediateExerciseDelay : IExerciseDelay
{
    private readonly FakeClock? _clock;
    private readonly List<TimeSpan> _requested = [];

    /// <summary>Создаёт ожидание; если часы переданы, они идут вперёд на каждую паузу.</summary>
    public ImmediateExerciseDelay(FakeClock? clock = null) => _clock = clock;

    /// <summary>Запрошенные паузы по порядку.</summary>
    public IReadOnlyList<TimeSpan> Requested => _requested;

    /// <inheritdoc />
    public Task DelayAsync(TimeSpan duration, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _requested.Add(duration);
        _clock?.Advance(duration);
        return Task.CompletedTask;
    }
}

/// <summary>Шов оценки с готовыми ответами: по одному на попытку, затем <see cref="AttemptAssessment.None"/>.</summary>
public sealed class ScriptedEvaluationSeam : IAttemptEvaluationSeam
{
    private readonly Queue<AttemptAssessment> _answers;
    private readonly List<AttemptEvaluationMode> _modes = [];

    /// <summary>Создаёт шов.</summary>
    public ScriptedEvaluationSeam(IEnumerable<AttemptAssessment> answers) => _answers = new Queue<AttemptAssessment>(answers);

    /// <summary>Режимы, с которыми вызывали оценку.</summary>
    public IReadOnlyList<AttemptEvaluationMode> Modes => _modes;

    /// <inheritdoc />
    public Task<AttemptAssessment> AssessAsync(TaskSpec task, InkAttempt ink, AttemptEvaluationMode mode, CancellationToken ct)
    {
        _modes.Add(mode);
        return Task.FromResult(_answers.Count > 0 ? _answers.Dequeue() : AttemptAssessment.None);
    }
}

/// <summary>Воспроизведение лога пера через <see cref="CompletionTracker"/> на <see cref="FakeClock"/> (тесты FR-4).</summary>
public static class CompletionReplay
{
    /// <summary>Результат воспроизведения.</summary>
    /// <param name="CompletedAt">Время от начала, когда попытка завершилась; <c>null</c> — не завершилась до конца воспроизведения.</param>
    /// <param name="Reason">Причина завершения.</param>
    /// <param name="AskTimes">Моменты, в которые вопрос «Дописал?» появился (первый тик после того, как он не был виден).</param>
    public sealed record Outcome(TimeSpan? CompletedAt, InkCompletion? Reason, IReadOnlyList<TimeSpan> AskTimes);

    /// <summary>
    /// Воспроизводит штрихи: перо опускается на первом образце штриха и поднимается на последнем; на каждом тике (<paramref name="tick"/>) вызывается
    /// <see cref="CompletionTracker.Poll"/> с прогрессом <paramref name="progressAt"/>(время от начала, мкс).
    /// </summary>
    public static Outcome Run(
        CompletionPolicy policy, ImmutableArray<InkStroke> strokes, Func<long, LiveProgress> progressAt, TimeSpan tick, TimeSpan duration)
    {
        ArgumentNullException.ThrowIfNull(progressAt);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(tick, TimeSpan.Zero);
        var clock = new FakeClock();
        var tracker = new CompletionTracker(policy, clock);
        tracker.Start();
        var events = new List<(long TimeUs, bool Down)>();
        foreach (InkStroke stroke in strokes.Where(s => s.Samples.Length > 0))
        {
            events.Add((stroke.Samples[0].TimeUs, true));
            events.Add((stroke.Samples[^1].TimeUs, false));
        }

        events.Sort((a, b) => a.TimeUs.CompareTo(b.TimeUs));
        int next = 0;
        var asks = new List<TimeSpan>();
        bool askShown = false;
        for (TimeSpan t = TimeSpan.Zero; t <= duration; t += tick)
        {
            clock.Set(FakeClock.DefaultStart + t);
            long us = t.Ticks / (TimeSpan.TicksPerMillisecond / 1000);
            while (next < events.Count && events[next].TimeUs <= us)
            {
                if (events[next].Down)
                {
                    tracker.PenDown();
                }
                else
                {
                    tracker.PenUp();
                }

                next++;
            }

            CompletionDecision decision = tracker.Poll(progressAt(us));
            if (decision == CompletionDecision.Complete)
            {
                return new Outcome(t, tracker.Reason, asks);
            }

            if (decision == CompletionDecision.Ask && !askShown)
            {
                asks.Add(t);
            }

            askShown = tracker.AskVisible;
        }

        return new Outcome(null, null, asks);
    }
}
