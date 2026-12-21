using System.Collections.Immutable;
using PenForLang.Core;
using PenForLang.Glyphs;
using PenForLang.Ink;
using PenForLang.Lesson.Exercises;
using PenForLang.Testing.SynthInk;

namespace PenForLang.Testing.Exercises;

/// <summary>
/// Хост «синтетическое перо» для сквозных тестов: на запрос письма пишет цель «аккуратно» через <see cref="SynthInkGenerator"/>
/// (<c>Clean</c> буквы или слова) и превращает <see cref="RulerInk"/> обратно в <see cref="InkAttempt"/> через <see cref="GuideFrame"/>,
/// так что <see cref="RulerProjection.Project"/> возвращает почти те же чернила. Остальные вызовы — как у <see cref="AutoExerciseHost"/>.
/// </summary>
/// <remarks>
/// Зерно детерминировано: хеш (FNV-1a) от вида цели, значения и номера вызова письма; <see cref="Random"/> не используется.
/// Фраза и остальные виды цели без глифа получают попытку с одним коротким штрихом (оценка фразы вне релиза).
/// Линейка: x-height 8 мм, 4 px на мм, baseline 60 мм, левый край 10 мм. Завершение — <see cref="InkCompletion.DoneButton"/>.
/// </remarks>
public sealed class SyntheticPenHost : IExerciseHost
{
    private const double XHeightMm = 8.0;
    private const double PxPerMm = 4.0;
    private const double BaselineMm = 60.0;
    private const double OriginMm = 10.0;

    private readonly AutoExerciseHost _inner = new();
    private readonly StylePack _pack;
    private readonly SynthInkGenerator _generator;
    private readonly GuideFrame _guides;
    private int _calls;

    /// <summary>Создаёт хост.</summary>
    /// <param name="pack">Стиль-пакет: глифы и манифест.</param>
    /// <param name="options">Пределы вариаций письма; <c>null</c> — по умолчанию.</param>
    public SyntheticPenHost(StylePack pack, SynthOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(pack);
        _pack = pack;
        _generator = new SynthInkGenerator(pack.Manifest, options);
        double xHeightPx = XHeightMm * PxPerMm;
        _guides = new GuideFrame(OriginMm * PxPerMm, BaselineMm * PxPerMm, xHeightPx, PxPerMm, 3.0, null, pack.Manifest.Id);
    }

    /// <summary>Сколько раз просили письмо.</summary>
    public int InkCalls => _calls;

    /// <summary>
    /// Следующие попытки письма — «Не помню» (<see cref="InkCompletion.GiveUp"/>, без штрихов). По умолчанию <c>false</c>: на E39 перо пишет слово, исход
    /// значения строится по доле верных графем (М §14.4). Тест включает «Не помню» для проверки этого пути.
    /// </summary>
    public bool GiveUp { get; set; }

    /// <summary>Показы по порядку.</summary>
    public IReadOnlyList<PresentedStimulus> Presented => _inner.Presented;

    /// <summary>Обратная связь по порядку.</summary>
    public IReadOnlyList<PenForLang.Lesson.Feedback.FeedbackPlan> Feedback => _inner.Feedback;

    /// <inheritdoc />
    public bool ShowAgainRequested => false;

    /// <inheritdoc />
    public Task PresentAsync(StimulusSpec stimulus, ScaffoldSpec scaffold, CancellationToken ct) => _inner.PresentAsync(stimulus, scaffold, ct);

    /// <inheritdoc />
    public Task WaitContinueAsync(ContinueSpec spec, CancellationToken ct) => _inner.WaitContinueAsync(spec, ct);

    /// <inheritdoc />
    public Task<InkAttempt> CaptureInkAsync(InkCaptureSpec spec, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(spec);
        _calls++;
        if (GiveUp)
        {
            return Task.FromResult(ScriptedExerciseHost.Ink(InkCompletion.GiveUp));
        }

        ulong seed = SeedOf(spec.Target, _calls);
        RulerInk ruler;
        switch (spec.Target.Kind)
        {
            case ItemKind.Letter or ItemKind.Capital:
                ruler = _generator.Clean(_pack.GetGlyph(spec.Target.Value), seed);
                break;
            case ItemKind.Word:
                ruler = _generator.Clean(WordTemplateBuilder.Build(_pack, spec.Target.Value), seed);
                break;
            default:
                return Task.FromResult(FromRuler(OneStroke()));
        }

        return Task.FromResult(FromRuler(ruler));
    }

    /// <inheritdoc />
    public Task<ChoiceResponse> CaptureChoiceAsync(ChoiceSpec spec, CancellationToken ct) => _inner.CaptureChoiceAsync(spec, ct);

    /// <inheritdoc />
    public Task<TileResponse> CaptureTilesAsync(TileSpec spec, CancellationToken ct) => _inner.CaptureTilesAsync(spec, ct);

    /// <inheritdoc />
    public Task<SelfAssessResponse> CaptureSelfAssessAsync(SelfAssessSpec spec, CancellationToken ct) => _inner.CaptureSelfAssessAsync(spec, ct);

    /// <inheritdoc />
    public Task<SelfMarkResponse> CaptureSelfMarkAsync(SelfMarkSpec spec, CancellationToken ct) => _inner.CaptureSelfMarkAsync(spec, ct);

    /// <inheritdoc />
    public Task<ConfirmResponse> CaptureConfirmAsync(ConfirmSpec spec, CancellationToken ct) => _inner.CaptureConfirmAsync(spec, ct);

    /// <inheritdoc />
    public Task ShowFeedbackAsync(PenForLang.Lesson.Feedback.FeedbackPlan plan, CancellationToken ct) => _inner.ShowFeedbackAsync(plan, ct);

    /// <inheritdoc />
    public Task ShowLiveCueAsync(PenForLang.Lesson.Feedback.LiveCue cue, CancellationToken ct) => _inner.ShowLiveCueAsync(cue, ct);

    private static ulong SeedOf(ItemRef target, int call)
    {
        ulong h = 14695981039346656037UL;
        foreach (char c in $"{(int)target.Kind}:{target.Value}:{call}")
        {
            h = (h ^ c) * 1099511628211UL;
        }

        return h;
    }

    private static RulerInk OneStroke()
    {
        ImmutableArray<RulerPoint> pts = [new(0.2, 0.2, 0, 0.5f), new(0.8, 0.8, 100_000, 0.5f)];
        return new RulerInk([new RulerStroke(0, pts, false)], null, XHeightMm, false);
    }

    private InkAttempt FromRuler(RulerInk ink)
    {
        var strokes = ImmutableArray.CreateBuilder<InkStroke>(ink.Strokes.Length);
        int index = 0;
        foreach (RulerStroke stroke in ink.Strokes)
        {
            var samples = ImmutableArray.CreateBuilder<PenSample>(stroke.Points.Length);
            for (int i = 0; i < stroke.Points.Length; i++)
            {
                RulerPoint p = stroke.Points[i];
                (double x, double y) = RulerProjection.ToSurface(_guides, p.U, p.V);
                PenPhase phase = i == 0 ? PenPhase.Down : i == stroke.Points.Length - 1 ? PenPhase.Up : PenPhase.Move;
                samples.Add(new PenSample(p.TimeUs, x, y, p.Pressure, 0, 0, phase, PenButtons.None, SampleFlags.None, 1));
            }

            strokes.Add(new InkStroke(index++, samples.ToImmutable()));
        }

        var device = new PenDeviceInfo("Synthetic", PenSourceKind.Replay, null, null, null, false, PenTimestampKind.Qpc);
        return new InkAttempt(strokes.ToImmutable(), _guides, device, ink.StimulusEndUs, InkCompletion.DoneButton, 0, []);
    }
}
