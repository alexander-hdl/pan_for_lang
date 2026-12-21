using PenForLang.Core;
using PenForLang.Ink;
using PenForLang.Lesson.Exercises;
using PenForLang.Lesson.Feedback;

namespace PenForLang.Application.Assets;

/// <summary>Журнал, который хранит каждый отсутствующий ресурс один раз и пересылает новые записи дальше.</summary>
public sealed class CollectingAssetLog : IAssetLog
{
    private readonly List<MissingAsset> _items = [];
    private readonly HashSet<MissingAsset> _seen = [];
    private readonly IAssetLog? _next;
    private readonly object _gate = new();

    /// <summary>Создаёт журнал.</summary>
    /// <param name="next">Куда пересылать записи; <c>null</c> — никуда.</param>
    public CollectingAssetLog(IAssetLog? next = null) => _next = next;

    /// <summary>Отсутствующие ресурсы без повторов по порядку первого обнаружения.</summary>
    public IReadOnlyList<MissingAsset> Items
    {
        get
        {
            lock (_gate)
            {
                return [.. _items];
            }
        }
    }

    /// <inheritdoc />
    public void Missing(MissingAsset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);
        bool isNew;
        lock (_gate)
        {
            isNew = _seen.Add(asset);
            if (isNew)
            {
                _items.Add(asset);
            }
        }

        if (isNew)
        {
            _next?.Missing(asset);
        }
    }
}

/// <summary>
/// Хост-обёртка: перед каждым показом проверяет, есть ли у стимула звук и картинка, и пишет недостающие в журнал.
/// Воспроизведения и показа не делает — это работа адаптера интерфейса (<see cref="AudioPlayback"/>, <see cref="ImagePresenter"/>).
/// Так сводка занятия знает о пробелах контента, даже когда интерфейса нет.
/// </summary>
internal sealed class AssetAuditHost(IExerciseHost inner, AssetResolver resolver, IAssetLog log, ulong seed) : IExerciseHost
{
    public bool ShowAgainRequested => inner.ShowAgainRequested;

    public Task PresentAsync(StimulusSpec stimulus, ScaffoldSpec scaffold, CancellationToken ct)
    {
        Audit(stimulus);
        return inner.PresentAsync(stimulus, scaffold, ct);
    }

    public Task WaitContinueAsync(ContinueSpec spec, CancellationToken ct) => inner.WaitContinueAsync(spec, ct);

    public Task<InkAttempt> CaptureInkAsync(InkCaptureSpec spec, CancellationToken ct) => inner.CaptureInkAsync(spec, ct);

    public Task<ChoiceResponse> CaptureChoiceAsync(ChoiceSpec spec, CancellationToken ct) => inner.CaptureChoiceAsync(spec, ct);

    public Task<TileResponse> CaptureTilesAsync(TileSpec spec, CancellationToken ct) => inner.CaptureTilesAsync(spec, ct);

    public Task<SelfAssessResponse> CaptureSelfAssessAsync(SelfAssessSpec spec, CancellationToken ct) => inner.CaptureSelfAssessAsync(spec, ct);

    public Task<SelfMarkResponse> CaptureSelfMarkAsync(SelfMarkSpec spec, CancellationToken ct) => inner.CaptureSelfMarkAsync(spec, ct);

    public Task<ConfirmResponse> CaptureConfirmAsync(ConfirmSpec spec, CancellationToken ct) => inner.CaptureConfirmAsync(spec, ct);

    public Task ShowFeedbackAsync(FeedbackPlan plan, CancellationToken ct) => inner.ShowFeedbackAsync(plan, ct);

    public Task ShowLiveCueAsync(LiveCue cue, CancellationToken ct) => inner.ShowLiveCueAsync(cue, ct);

    private void Audit(StimulusSpec stimulus)
    {
        switch (stimulus)
        {
            case StimulusSet set:
                foreach (StimulusSpec part in set.Parts)
                {
                    Audit(part);
                }

                break;
            case PlayAudio audio:
                var random = new Pcg32(seed);
                foreach (AudioKey key in audio.Keys)
                {
                    if (resolver.ResolveAudio(key, audio.Voice, random) is null)
                    {
                        log.Missing(new MissingAsset(MissingAssetKinds.Audio, key.Value));
                    }
                }

                break;
            case ShowImage image:
                if (resolver.ResolveImage(image.Word, new Pcg32(seed)) is null)
                {
                    log.Missing(new MissingAsset(MissingAssetKinds.Image, image.Word.Value));
                }

                break;
        }
    }
}
