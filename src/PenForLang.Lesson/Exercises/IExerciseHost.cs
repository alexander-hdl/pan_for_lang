using PenForLang.Ink;
using PenForLang.Lesson.Feedback;

namespace PenForLang.Lesson.Exercises;

/// <summary>
/// Порт, через который сценарий управляет экраном (ARCHITECTURE.md §5.3). Реализации: <c>ExerciseHostAdapter</c> в <c>App.Wpf</c>
/// и <c>ScriptedExerciseHost</c> в <c>Testing</c> (T1.25).
/// </summary>
/// <remarks>
/// TODO(T0.9a): архитектурный <c>ShowFeedbackAsync(FeedbackPlan, EvaluationDetail?, ct)</c> здесь без параметра <c>EvaluationDetail</c>:
/// тип выделяется в <c>Evaluation.Abstractions</c> в T0.9b, и <c>Lesson</c> до тех пор не может на него ссылаться (граф R5).
/// После T0.9b параметр добавляется.
/// </remarks>
public interface IExerciseHost
{
    /// <summary>
    /// Показывает стимул и опоры. Каждый вызов <b>заменяет всю область стимула</b>: предыдущий стимул исчезает.
    /// Одновременный показ нескольких частей — один вызов с <see cref="StimulusSet"/>.
    /// </summary>
    Task PresentAsync(StimulusSpec stimulus, ScaffoldSpec scaffold, CancellationToken ct);

    /// <summary>Ждёт ответа «Дальше» (ответ <c>None</c>, §5.2): сценарий продолжается после нажатия.</summary>
    Task WaitContinueAsync(ContinueSpec spec, CancellationToken ct);

    /// <summary>Ловит письмо пером.</summary>
    Task<InkAttempt> CaptureInkAsync(InkCaptureSpec spec, CancellationToken ct);

    /// <summary>Ловит выбор.</summary>
    Task<ChoiceResponse> CaptureChoiceAsync(ChoiceSpec spec, CancellationToken ct);

    /// <summary>Ловит сборку из фишек.</summary>
    Task<TileResponse> CaptureTilesAsync(TileSpec spec, CancellationToken ct);

    /// <summary>Ловит самооценку (выбор лучшей попытки).</summary>
    Task<SelfAssessResponse> CaptureSelfAssessAsync(SelfAssessSpec spec, CancellationToken ct);

    /// <summary>Ловит самоотметку слов листа.</summary>
    Task<SelfMarkResponse> CaptureSelfMarkAsync(SelfMarkSpec spec, CancellationToken ct);

    /// <summary>Ловит подтверждение взрослого.</summary>
    Task<ConfirmResponse> CaptureConfirmAsync(ConfirmSpec spec, CancellationToken ct);

    /// <summary>Показывает обратную связь.</summary>
    Task ShowFeedbackAsync(FeedbackPlan plan, CancellationToken ct);

    /// <summary>Показывает живую подсказку во время письма.</summary>
    Task ShowLiveCueAsync(LiveCue cue, CancellationToken ct);

    /// <summary>Ребёнок нажал «Покажи ещё раз».</summary>
    bool ShowAgainRequested { get; }
}
