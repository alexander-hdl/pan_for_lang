using System.Collections.Immutable;
using PenForLang.Application.Lesson;
using PenForLang.Core;
using PenForLang.Evaluation;
using PenForLang.Glyphs;
using PenForLang.Ink;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;
using EvalConfidence = PenForLang.Evaluation.Confidence;
using EvalContext = PenForLang.Evaluation.LetterContext;
using LearnerContext = PenForLang.Learner.LetterContext;

namespace PenForLang.Testing.Evaluation;

/// <summary>
/// Шлюз оценки: настоящий оценщик (<see cref="ILetterEvaluator"/>, <see cref="IWordEvaluator"/>) за портом <see cref="IAttemptEvaluator"/>.
/// Нужен сквозным тестам занятия и <c>pfl simulate</c>; в продукте тот же класс перенесёт корень композиции <c>App.Wpf</c>
/// (он вправе ссылаться на <c>Evaluation</c>, а <c>Application</c> — нет, граф R5).
/// </summary>
/// <remarks>
/// <para>Что берётся из результата оценщика (<see cref="EvaluationSummary"/>):</para>
/// <list type="bullet">
/// <item><b>Буква и заглавная</b> — <see cref="LetterEvaluationRequest"/> с профилем допусков <see cref="ToleranceProfile.Learning"/> (для заглавной — <see cref="ToleranceProfile.Capital"/>) и
/// контекстом <see cref="EvalContext.Isolated"/>; форма цели — <c>Summary.Form</c>, порог формы — <see cref="FormBand.Learning"/> (для заглавной <see cref="FormBand.Capital"/>);
/// <c>ProcessAssessed</c> — если у буквы есть <c>ProcessOk</c>.</item>
/// <item><b>Слово</b> — эталон <see cref="WordTemplateBuilder.Build(StylePack, string)"/> и <see cref="WordEvaluationRequest"/>. Цель — слово целиком (все находки, форма — средняя по буквам,
/// <c>ProcessAssessed = false</c>). Составляющие: буквы на позициях (<c>letter/&lt;стиль&gt;/&lt;буква&gt;</c>, контекст и соседи по позиции, их находки и форма; процесс оценён, только если сегментация уверена)
/// и соединения (<c>join/&lt;стиль&gt;/&lt;семейство&gt;</c>, находки <c>J*</c> по левой букве, форма — <c>Score</c> соединения; разрыв без семейства пропускается). Диграфы не строятся.</item>
/// <item><b>Фраза</b> — оценка фразы вне релиза: результат «распознана, форма не оценивается, находок нет, уверенность высокая».</item>
/// <item><b>Остальные виды цели</b> (пара, текст, последовательность, звук…) — <c>null</c>, то есть «не оценено» (<c>U0</c>).</item>
/// <item><c>Decision.Unrecognized</c> (<c>U0</c>) — возвращается <c>null</c>: так порт сообщает «не распознано», и сценарий просит один повтор.</item>
/// <item><c>Confidence</c> — из <c>Summary.Confidence</c>; <c>LatencyMs</c> — от конца показа стимула (или от нуля) до первой точки касания; <c>DurationMs</c> — от первой до последней точки касания.</item>
/// <item><c>Extras</c>: <c>Form</c> — форма цели; <c>Stop</c> — <see cref="StopErrorKind.Other"/>, если есть стоп-находка не процессная, иначе <see cref="StopErrorKind.Process"/> при процессной стоп-находке;
/// <c>CrossAlphabetSubstitution</c> — есть находка <c>L1</c>; <c>PhraseStart</c> — всегда <c>false</c>; <c>AllGraphemesCorrect</c> — решение «цель» и нет находок оси выбора;
/// <c>ExtraLifts</c> — для слова <c>Detail.Word.LiftsInsideLetter</c>, иначе 0.</item>
/// <item><c>Input.CorrectGraphemeShare</c> (для E39, М §14.4) — только у слова: доля букв слова, у которых написанная буква совпала с целевой и нет стоп-находок оси выбора.
/// Графемой считается буква (диграфы пакета слов шлюзу недоступны: он знает только стиль-пакет); для слова с диграфом это приближение.</item>
/// <item>Стоповость, ось, процессность, приоритет и фраза находки — из <see cref="ErrorCatalog"/> по режиму оценки и контексту буквы. Информационные находки (<see cref="FindingKind.Info"/>) остаются в списке, но не стоп.</item>
/// <item>Карточка <c>Input.Card</c> — <see cref="ExerciseCards.CardOf"/>; если таблица молчит, для слова — <see cref="CardKind.WriteWord"/>, иначе <see cref="CardKind.WriteSoundCursive"/>.</item>
/// </list>
/// </remarks>
public sealed class EvaluatorGateway : IAttemptEvaluator
{
    private readonly StylePack _pack;
    private readonly ILetterEvaluator _letters;
    private readonly IWordEvaluator _words;
    private readonly ErrorCatalog _catalog;
    private readonly Dictionary<string, WordTemplate> _templates = new(StringComparer.Ordinal);

    /// <summary>Создаёт шлюз.</summary>
    /// <param name="pack">Стиль-пакет: глифы и манифест.</param>
    /// <param name="letters">Оценщик буквы.</param>
    /// <param name="words">Оценщик слова.</param>
    /// <param name="catalog">Каталог ошибок.</param>
    public EvaluatorGateway(StylePack pack, ILetterEvaluator letters, IWordEvaluator words, ErrorCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(letters);
        ArgumentNullException.ThrowIfNull(words);
        ArgumentNullException.ThrowIfNull(catalog);
        _pack = pack;
        _letters = letters;
        _words = words;
        _catalog = catalog;
    }

    /// <inheritdoc />
    public Task<EvaluatedAttempt?> EvaluateAsync(TaskSpec task, InkAttempt ink, AttemptEvaluationMode mode, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(ink);
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Evaluate(task, ink, mode));
    }

    private EvaluatedAttempt? Evaluate(TaskSpec task, InkAttempt ink, AttemptEvaluationMode mode)
    {
        string style = task.Target.Style?.Value ?? _pack.Manifest.Id.Value;
        (int? latency, int? duration) = Timing(ink);
        switch (task.Target.Kind)
        {
            case ItemKind.Phrase:
                return Phrase(task, latency, duration);
            case ItemKind.Letter or ItemKind.Capital:
                {
                    bool capital = task.Target.Kind == ItemKind.Capital;
                    ToleranceProfile profile = capital ? ToleranceProfile.Capital : ToleranceProfile.Learning;
                    RulerInk ruler = RulerProjection.Project(ink);
                    Glyph glyph = _pack.GetGlyph(task.Target.Value);
                    EvaluationResult result = _letters.Evaluate(new LetterEvaluationRequest(ruler, glyph, _pack.Manifest, profile));
                    return result.Summary.Decision == Decision.Unrecognized ? null : FromLetter(task, mode, result.Summary, capital, latency, duration);
                }

            case ItemKind.Word:
                {
                    RulerInk ruler = RulerProjection.Project(ink);
                    WordTemplate template = TemplateOf(task.Target.Value);
                    EvaluationResult result = _words.Evaluate(new WordEvaluationRequest(ruler, template, ToleranceProfile.Learning));
                    return result.Summary.Decision == Decision.Unrecognized ? null : FromWord(task, mode, result, style, latency, duration);
                }

            default:
                return null;
        }
    }

    private WordTemplate TemplateOf(string text)
    {
        if (!_templates.TryGetValue(text, out WordTemplate? template))
        {
            template = WordTemplateBuilder.Build(_pack, text);
            _templates[text] = template;
        }

        return template;
    }

    private static EvaluatedAttempt Phrase(TaskSpec task, int? latency, int? duration)
    {
        var target = new ElementEvaluation { Item = new ItemId("phrase/" + task.Target.Value) };
        var input = new AttemptEvaluationInput
        {
            LocalDate = default,
            Recognized = true,
            Confidence = PenForLang.Core.Confidence.High,
            Card = ExerciseCards.CardOf(task.ExerciseCode, task.Target.Kind) ?? CardKind.WritePhrase,
            Target = target,
            LatencyMs = latency,
            DurationMs = duration,
        };
        return new EvaluatedAttempt(input, new AttemptStatusExtras { Mode = AttemptMode.Dictation, AllGraphemesCorrect = true }, []);
    }

    private EvaluatedAttempt FromLetter(TaskSpec task, AttemptEvaluationMode mode, EvaluationSummary s, bool capital, int? latency, int? duration)
    {
        ItemId item = task.Target.ToItemId();
        ImmutableArray<ErrorFinding> errors = [.. s.Findings.Select(f => _catalog.ToErrorFinding(f.Code.ToString(), mode, LearnerContext.Isolated))];
        LetterSummary? letter = s.Letters.IsDefaultOrEmpty ? null : s.Letters[0];
        var target = new ElementEvaluation
        {
            Item = item,
            Findings = errors,
            ProcessAssessed = letter?.ProcessOk is not null,
            Form = s.Form,
            FormBand = capital ? FormBand.Capital : FormBand.Learning,
            LetterContext = LearnerContext.Isolated,
        };
        return Build(task, mode, s, target, [], latency, duration, 0);
    }

    private EvaluatedAttempt FromWord(TaskSpec task, AttemptEvaluationMode mode, EvaluationResult result, string style, int? latency, int? duration)
    {
        EvaluationSummary s = result.Summary;
        ImmutableArray<ErrorFinding> all = [.. s.Findings.Select(f => _catalog.ToErrorFinding(f.Code.ToString(), mode, ContextOf(s, f)))];
        var target = new ElementEvaluation
        {
            Item = task.Target.ToItemId(),
            Findings = all,
            Form = s.Form,
            FormBand = FormBand.Learning,
        };

        var components = ImmutableArray.CreateBuilder<ElementEvaluation>();
        int correctLetters = 0;
        for (int i = 0; i < s.Letters.Length; i++)
        {
            LetterSummary l = s.Letters[i];
            ImmutableArray<ErrorFinding> letterFindings = [.. s.Findings.Where(f => f.Where.Place != FindingPlace.Join && f.Where.LetterIndex == l.Index)
                .Select(f => _catalog.ToErrorFinding(f.Code.ToString(), mode, Map(l.Context)))];
            if (string.Equals(l.Written, l.Target, StringComparison.Ordinal) && !letterFindings.Any(f => f is { IsStop: true, Axis: FindingAxis.Selection }))
            {
                correctLetters++;
            }

            components.Add(new ElementEvaluation
            {
                Item = new ItemId($"letter/{style}/{l.Target}"),
                Findings = letterFindings,
                ProcessAssessed = l.ProcessOk is not null && l.SegmentationConfident,
                Form = l.Form,
                FormBand = FormBand.Learning,
                LetterContext = Map(l.Context),
                PreviousLetter = i > 0 ? s.Letters[i - 1].Target : null,
                NextLetter = i + 1 < s.Letters.Length ? s.Letters[i + 1].Target : null,
            });
        }

        foreach (JoinSummary j in s.Joins)
        {
            if (j.Family is not { } family)
            {
                continue;
            }

            components.Add(new ElementEvaluation
            {
                Item = new ItemId($"join/{style}/{family}"),
                Findings = [.. s.Findings.Where(f => f.Where.Place == FindingPlace.Join && f.Where.LetterIndex == j.Left)
                    .Select(f => _catalog.ToErrorFinding(f.Code.ToString(), mode, LearnerContext.WordInner))],
                Form = j.Score,
                FormBand = FormBand.Learning,
            });
        }

        double? graphemeShare = s.Letters.Length == 0 ? null : (double)correctLetters / s.Letters.Length;
        return Build(task, mode, s, target, components.ToImmutable(), latency, duration, result.Detail.Word?.LiftsInsideLetter ?? 0, graphemeShare);
    }

    private EvaluatedAttempt Build(
        TaskSpec task,
        AttemptEvaluationMode mode,
        EvaluationSummary s,
        ElementEvaluation target,
        ImmutableArray<ElementEvaluation> components,
        int? latency,
        int? duration,
        int extraLifts,
        double? graphemeShare = null)
    {
        var input = new AttemptEvaluationInput
        {
            LocalDate = default,
            Recognized = true,
            Confidence = Map(s.Confidence),
            Card = ExerciseCards.CardOf(task.ExerciseCode, task.Target.Kind) ?? (task.Target.Kind == ItemKind.Word ? CardKind.WriteWord : CardKind.WriteSoundCursive),
            Target = target,
            Components = components,
            LatencyMs = latency,
            DurationMs = duration,
            CorrectGraphemeShare = graphemeShare,
        };

        bool anyOther = target.Findings.Any(f => f is { IsStop: true, IsProcess: false });
        bool anyProcess = target.Findings.Any(f => f is { IsStop: true, IsProcess: true });
        var extras = new AttemptStatusExtras
        {
            Mode = ModeOf(mode),
            Form = target.Form,
            Stop = anyOther ? StopErrorKind.Other : anyProcess ? StopErrorKind.Process : StopErrorKind.None,
            CrossAlphabetSubstitution = target.Findings.Any(f => f.Code == "L1"),
            PhraseStart = false,
            AllGraphemesCorrect = s.Decision == Decision.Target && !target.Findings.Any(f => f is { IsStop: true, Axis: FindingAxis.Selection }),
            ExtraLifts = extraLifts,
        };

        EvaluatedFinding[] findings =
        [
            .. s.Findings.Select(f => _catalog.ToEvaluatedFinding(f.Code.ToString(), mode, ContextOf(s, f))).OrderBy(f => f.Priority),
        ];
        return new EvaluatedAttempt(input, extras, findings);
    }

    private static LearnerContext ContextOf(EvaluationSummary s, Finding f)
    {
        if (s.Kind != TargetKind.Word)
        {
            return LearnerContext.Isolated;
        }

        if (f.Where.Place != FindingPlace.Join && f.Where.LetterIndex >= 0 && f.Where.LetterIndex < s.Letters.Length)
        {
            return Map(s.Letters[f.Where.LetterIndex].Context);
        }

        return LearnerContext.WordInner;
    }

    private static LearnerContext Map(EvalContext c) => c switch
    {
        EvalContext.WordFirst => LearnerContext.WordFirst,
        EvalContext.WordInner => LearnerContext.WordInner,
        _ => LearnerContext.Isolated,
    };

    private static PenForLang.Core.Confidence Map(EvalConfidence c) => c switch
    {
        EvalConfidence.High => PenForLang.Core.Confidence.High,
        EvalConfidence.Medium => PenForLang.Core.Confidence.Medium,
        _ => PenForLang.Core.Confidence.Low,
    };

    private static AttemptMode ModeOf(AttemptEvaluationMode mode) => mode switch
    {
        AttemptEvaluationMode.Trace => AttemptMode.Trace,
        AttemptEvaluationMode.Copy => AttemptMode.Copy,
        AttemptEvaluationMode.Memory => AttemptMode.Memory,
        _ => AttemptMode.Dictation,
    };

    private static (int? Latency, int? Duration) Timing(InkAttempt ink)
    {
        long? first = null;
        long last = 0;
        foreach (InkStroke stroke in ink.Strokes)
        {
            foreach (PenSample sample in stroke.Samples)
            {
                if (!sample.IsContact)
                {
                    continue;
                }

                first ??= sample.TimeUs;
                last = sample.TimeUs;
            }
        }

        if (first is not { } f)
        {
            return (null, null);
        }

        long stimulusEnd = ink.StimulusEndUs ?? 0;
        return ((int)Math.Max(0, (f - stimulusEnd) / 1000), (int)Math.Max(0, (last - f) / 1000));
    }
}
