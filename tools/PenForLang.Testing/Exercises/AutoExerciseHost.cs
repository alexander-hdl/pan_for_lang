using PenForLang.Ink;
using PenForLang.Lesson.Exercises;
using PenForLang.Lesson.Feedback;

namespace PenForLang.Testing.Exercises;

/// <summary>
/// Хост-автомат для сквозных тестов занятия: отвечает на любой вызов сразу и нейтрально, ничего не скриптуя заранее.
/// Показы и «Дальше» — без действий (показы записываются), письмо — <see cref="InkFactory"/> (по умолчанию пустая попытка
/// <see cref="ScriptedExerciseHost.Ink"/>), выбор — верный вариант. Остальные захваты (фишки, самооценка, самоотметка, подтверждение) блока 1 не нужны:
/// вызов — <see cref="NotSupportedException"/>. Для проверки порядка вызовов служит <see cref="ScriptedExerciseHost"/>.
/// </summary>
public sealed class AutoExerciseHost : IExerciseHost
{
    private readonly List<PresentedStimulus> _presented = [];
    private readonly List<FeedbackPlan> _feedback = [];

    /// <summary>Строит ответ на запрос письма; по умолчанию — <see cref="ScriptedExerciseHost.Ink"/>.</summary>
    public Func<InkCaptureSpec, InkAttempt> InkFactory { get; set; } = _ => ScriptedExerciseHost.Ink();

    /// <summary>Латентность ответа на выбор, мс.</summary>
    public int ChoiceLatencyMs { get; set; } = 1500;

    /// <summary>Все показы по порядку.</summary>
    public IReadOnlyList<PresentedStimulus> Presented => _presented;

    /// <summary>Показанная обратная связь по порядку.</summary>
    public IReadOnlyList<FeedbackPlan> Feedback => _feedback;

    /// <inheritdoc />
    public bool ShowAgainRequested => false;

    /// <inheritdoc />
    public Task PresentAsync(StimulusSpec stimulus, ScaffoldSpec scaffold, CancellationToken ct)
    {
        _presented.Add(new PresentedStimulus(stimulus, scaffold));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task WaitContinueAsync(ContinueSpec spec, CancellationToken ct) => Task.CompletedTask;

    /// <inheritdoc />
    public Task<InkAttempt> CaptureInkAsync(InkCaptureSpec spec, CancellationToken ct) => Task.FromResult(InkFactory(spec));

    /// <inheritdoc />
    public Task<ChoiceResponse> CaptureChoiceAsync(ChoiceSpec spec, CancellationToken ct) =>
        Task.FromResult(new ChoiceResponse(spec.CorrectIndex, ChoiceLatencyMs));

    /// <inheritdoc />
    public Task<TileResponse> CaptureTilesAsync(TileSpec spec, CancellationToken ct) => throw new NotSupportedException(nameof(CaptureTilesAsync));

    /// <inheritdoc />
    public Task<SelfAssessResponse> CaptureSelfAssessAsync(SelfAssessSpec spec, CancellationToken ct) => throw new NotSupportedException(nameof(CaptureSelfAssessAsync));

    /// <inheritdoc />
    public Task<SelfMarkResponse> CaptureSelfMarkAsync(SelfMarkSpec spec, CancellationToken ct) => throw new NotSupportedException(nameof(CaptureSelfMarkAsync));

    /// <inheritdoc />
    public Task<ConfirmResponse> CaptureConfirmAsync(ConfirmSpec spec, CancellationToken ct) => throw new NotSupportedException(nameof(CaptureConfirmAsync));

    /// <inheritdoc />
    public Task ShowFeedbackAsync(FeedbackPlan plan, CancellationToken ct)
    {
        _feedback.Add(plan);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task ShowLiveCueAsync(LiveCue cue, CancellationToken ct) => Task.CompletedTask;
}
