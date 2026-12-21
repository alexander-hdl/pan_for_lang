using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using PenForLang.Application.Lesson;
using PenForLang.Core;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;

namespace PenForLang.Assessment;

/// <summary>Запись каталога ошибок (<c>content/config/errors.json → codes[]</c>).</summary>
/// <param name="Code">Код (<c>L1</c>, <c>P2</c>…).</param>
/// <param name="Priority">Приоритет: меньше — важнее.</param>
/// <param name="Axis">Ось.</param>
/// <param name="IsProcess">Процессная ошибка (<c>process: true</c>).</param>
/// <param name="Phrase">Ключ фразы подсказки; <c>null</c> — подсказки нет.</param>
/// <param name="StopAlways">Постоянная стоповость, если поле <c>stop</c> — булево; иначе <c>null</c>.</param>
/// <param name="StopBy">Стоповость по ключу режима (<c>dictation</c>, <c>copy</c>) или контекста (<c>isolated</c>, <c>wordFirst</c>, <c>wordInner</c>); пусто, если <c>stop</c> булево.</param>
public sealed record ErrorCatalogEntry(
    string Code,
    int Priority,
    FindingAxis Axis,
    bool IsProcess,
    string? Phrase,
    bool? StopAlways,
    ImmutableDictionary<string, bool> StopBy);

/// <summary>
/// Каталог ошибок из <c>errors.json</c> (М §7.3): приоритет, ось, процессность, ключ фразы и стоповость по режиму и контексту.
/// Оценщик <c>Evaluation</c> коды выдаёт, а стоповость в данном режиме решает каталог (так сказано в <see cref="ErrorFinding"/>).
/// </summary>
/// <remarks>
/// Правила <c>stop</c>: булево — постоянно; объект с ключами режима — <c>dictation</c> для диктовки и памяти, <c>copy</c> для копии и обводки;
/// объект с ключами контекста (<c>isolated</c>, <c>wordFirst</c>, <c>wordInner</c>) — по контексту буквы. Значение-строка вида
/// <c>strokeExtraAtLeast:2</c> (P4, открытый вопрос В22) считается «не стоп», как требует документ <see cref="ErrorFinding"/>.
/// Код, которого нет в каталоге (F*, D1–D3, J2–J4…), — не стоп, приоритет 20, без фразы, ось исполнения.
/// </remarks>
public sealed class ErrorCatalog
{
    private const int UnknownPriority = 20;

    private readonly ImmutableDictionary<string, ErrorCatalogEntry> _entries;

    private ErrorCatalog(ImmutableDictionary<string, ErrorCatalogEntry> entries) => _entries = entries;

    /// <summary>Записи каталога по коду.</summary>
    public IReadOnlyDictionary<string, ErrorCatalogEntry> Entries => _entries;

    /// <summary>Разбирает JSON каталога (комментарии и висячие запятые допустимы).</summary>
    /// <param name="json">Содержимое <c>errors.json</c>.</param>
    /// <exception cref="JsonException">Файл не разбирается или нет поля <c>codes</c>.</exception>
    public static ErrorCatalog Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        using JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (!doc.RootElement.TryGetProperty("codes", out JsonElement codes) || codes.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("errors.json: no 'codes' array.");
        }

        var entries = ImmutableDictionary.CreateBuilder<string, ErrorCatalogEntry>(StringComparer.Ordinal);
        foreach (JsonElement c in codes.EnumerateArray())
        {
            string code = c.GetProperty("code").GetString() ?? throw new JsonException("errors.json: empty code.");
            int priority = c.GetProperty("priority").GetInt32();
            FindingAxis axis = c.GetProperty("axis").GetString() switch
            {
                "selection" => FindingAxis.Selection,
                "execution" => FindingAxis.Execution,
                _ => FindingAxis.None,
            };
            bool process = c.TryGetProperty("process", out JsonElement p) && p.ValueKind == JsonValueKind.True;
            string? phrase = c.TryGetProperty("phrase", out JsonElement ph) && ph.ValueKind == JsonValueKind.String ? ph.GetString() : null;

            bool? always = null;
            ImmutableDictionary<string, bool> by = ImmutableDictionary<string, bool>.Empty;
            if (c.TryGetProperty("stop", out JsonElement stop))
            {
                if (stop.ValueKind is JsonValueKind.True or JsonValueKind.False)
                {
                    always = stop.GetBoolean();
                }
                else if (stop.ValueKind == JsonValueKind.Object)
                {
                    by = stop.EnumerateObject().ToImmutableDictionary(o => o.Name, o => o.Value.ValueKind == JsonValueKind.True, StringComparer.Ordinal);
                }
            }

            entries[code] = new ErrorCatalogEntry(code, priority, axis, process, phrase, always, by);
        }

        return new ErrorCatalog(entries.ToImmutable());
    }

    /// <summary>Читает каталог из источника контента.</summary>
    /// <param name="source">Источник контента.</param>
    /// <param name="path">Относительный путь к <c>errors.json</c> (обычно <c>config/errors.json</c>).</param>
    public static ErrorCatalog Load(IContentSource source, string path)
    {
        ArgumentNullException.ThrowIfNull(source);
        using Stream stream = source.Open(path);
        using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>Запись по коду или <c>null</c>.</summary>
    /// <param name="code">Код.</param>
    public ErrorCatalogEntry? Find(string code) => _entries.GetValueOrDefault(code);

    /// <summary>Приоритет кода (меньше — важнее); неизвестный код — 20.</summary>
    /// <param name="code">Код.</param>
    public int PriorityOf(string code) => Find(code)?.Priority ?? UnknownPriority;

    /// <summary>Стоп-ошибка ли код в данном режиме и контексте буквы.</summary>
    /// <param name="code">Код.</param>
    /// <param name="mode">Режим оценки.</param>
    /// <param name="context">Контекст буквы.</param>
    public bool IsStop(string code, AttemptEvaluationMode mode, LetterContext context)
    {
        if (Find(code) is not { } e)
        {
            return false;
        }

        if (e.StopAlways is { } always)
        {
            return always;
        }

        string modeKey = mode is AttemptEvaluationMode.Copy or AttemptEvaluationMode.Trace ? "copy" : "dictation";
        string contextKey = context switch
        {
            LetterContext.WordFirst => "wordFirst",
            LetterContext.WordInner => "wordInner",
            _ => "isolated",
        };
        return (e.StopBy.TryGetValue(modeKey, out bool byMode) && byMode) || (e.StopBy.TryGetValue(contextKey, out bool byContext) && byContext);
    }

    /// <summary>Находка в виде для сборщика фактов.</summary>
    /// <param name="code">Код.</param>
    /// <param name="mode">Режим оценки.</param>
    /// <param name="context">Контекст буквы.</param>
    public ErrorFinding ToErrorFinding(string code, AttemptEvaluationMode mode, LetterContext context)
    {
        ErrorCatalogEntry? e = Find(code);
        return new ErrorFinding(code, e?.Axis ?? FindingAxis.Execution, IsStop(code, mode, context), e?.IsProcess ?? false);
    }

    /// <summary>Находка в виде для обратной связи.</summary>
    /// <param name="code">Код.</param>
    /// <param name="mode">Режим оценки.</param>
    /// <param name="context">Контекст буквы.</param>
    public EvaluatedFinding ToEvaluatedFinding(string code, AttemptEvaluationMode mode, LetterContext context)
    {
        ErrorCatalogEntry? e = Find(code);
        return new EvaluatedFinding(code, e?.Axis ?? FindingAxis.Execution, IsStop(code, mode, context), e?.IsProcess ?? false, e?.Priority ?? UnknownPriority, e?.Phrase);
    }

    /// <inheritdoc />
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"ErrorCatalog({_entries.Count} codes)");
}
