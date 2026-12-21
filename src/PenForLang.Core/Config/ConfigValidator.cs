using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;

namespace PenForLang.Core.Config;

/// <summary>Серьёзность замечания проверки конфигурации.</summary>
public enum ConfigIssueSeverity
{
    /// <summary>Сведения (например, заготовка файла без ключей).</summary>
    Info,

    /// <summary>Предупреждение: не мешает загрузке.</summary>
    Warning,

    /// <summary>Ошибка: конфигурация не загружается.</summary>
    Error,
}

/// <summary>Замечание проверки конфигурации.</summary>
/// <param name="Severity">Серьёзность.</param>
/// <param name="File">Файл без расширения или <c>null</c>, если замечание не про один файл.</param>
/// <param name="Key">Точечный путь ключа или <c>null</c>.</param>
/// <param name="Message">Текст (английский: для разработчика, не для ребёнка).</param>
public sealed record ConfigIssue(ConfigIssueSeverity Severity, string? File, string? Key, string Message)
{
    /// <inheritdoc />
    public override string ToString() =>
        $"{Severity.ToString().ToUpperInvariant()} {(File is null ? string.Empty : File + ".json")}{(Key is null ? string.Empty : " " + Key)}: {Message}";
}

/// <summary>Итог проверки каталога конфигурации.</summary>
/// <param name="Issues">Все замечания.</param>
/// <param name="KeyCounts">Число ключей-листьев по файлам (без служебных <c>schema</c>, <c>version</c>, <c>meta</c>).</param>
/// <param name="Snapshot">Снимок, если ошибок нет; иначе <c>null</c>.</param>
public sealed record ConfigValidationReport(
    ImmutableArray<ConfigIssue> Issues,
    ImmutableSortedDictionary<string, int> KeyCounts,
    ConfigSnapshot? Snapshot)
{
    /// <summary>Нет замечаний уровня <see cref="ConfigIssueSeverity.Error"/>.</summary>
    public bool IsValid => Issues.All(i => i.Severity != ConfigIssueSeverity.Error);
}

/// <summary>
/// Проверка каталога <c>content/config</c> (ARCHITECTURE.md §3.6, <c>pfl validate-config</c>): все файлы на месте и известны,
/// схема, неизвестные ключи и типы (кроме файлов V0, см. <see cref="ConfigSchema.IsLegacy"/>), ключи с владельцем (таблица §3.6) не повторяются в чужих файлах,
/// владельцы пересекающихся ключей (<see cref="ConfigKeys.Owners"/>), условия эксперимента. Читает только через <see cref="IContentSource"/>.
/// </summary>
public static class ConfigValidator
{
    /// <summary>Проверяет каталог и строит снимок, если ошибок нет.</summary>
    /// <param name="source">Источник контента.</param>
    /// <param name="directory">Каталог с файлами (по умолчанию <c>config</c>).</param>
    public static ConfigValidationReport Validate(IContentSource source, string directory = "config")
    {
        ArgumentNullException.ThrowIfNull(source);
        var issues = new List<ConfigIssue>();
        void Error(string? file, string? key, string message) => issues.Add(new(ConfigIssueSeverity.Error, file, key, message));

        string prefix = directory.Length == 0 ? string.Empty : directory + "/";
        foreach (string path in source.List(directory))
        {
            string rest = path[prefix.Length..];
            if (!rest.Contains('/', StringComparison.Ordinal) && rest.EndsWith(".json", StringComparison.Ordinal)
                && !ConfigSchema.Files.Contains(rest[..^5]))
            {
                Error(rest[..^5], null, "unknown config file (not listed in ARCHITECTURE.md §3.6)");
            }
        }

        var leavesByFile = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (string file in ConfigSchema.Files)
        {
            string path = prefix + file + ".json";
            if (!source.Exists(path))
            {
                Error(file, null, "file is missing");
                continue;
            }

            if (ReadFile(source, path, file, issues) is { } leaves)
            {
                leavesByFile[file] = leaves;
            }
        }

        CheckSchemaKeys(leavesByFile, issues);
        CheckOwners(leavesByFile, issues);

        var merged = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string file, Dictionary<string, string> leaves) in leavesByFile)
        {
            foreach ((string key, string raw) in leaves)
            {
                merged[file + "." + key] = raw;
            }
        }

        CheckExperiments(merged, issues);
        CheckConsistency(merged, issues);

        ImmutableSortedDictionary<string, int> counts = leavesByFile.ToImmutableSortedDictionary(kv => kv.Key, kv => kv.Value.Count, StringComparer.Ordinal);
        foreach ((string file, int count) in counts)
        {
            if (count == 0)
            {
                issues.Add(new(ConfigIssueSeverity.Info, file, null, "no keys yet (placeholder: the consumer task adds them)"));
            }
        }

        bool ok = issues.All(i => i.Severity != ConfigIssueSeverity.Error);
        ConfigSnapshot? snapshot = ok ? ConfigSnapshot.Create(merged.ToImmutableSortedDictionary(StringComparer.Ordinal)) : null;
        return new ConfigValidationReport([.. issues], counts, snapshot);
    }

    /// <summary>Тип ключа снимка (<c>файл.путь</c>) по схеме или <c>null</c>.</summary>
    internal static ConfigValueType? FindSchemaType(string fullKey)
    {
        int cut = fullKey.IndexOf('.', StringComparison.Ordinal);
        return cut <= 0 ? null : ConfigSchema.Find(fullKey[..cut], fullKey[(cut + 1)..]);
    }

    internal static bool Matches(JsonElement e, ConfigValueType type) => type switch
    {
        ConfigValueType.Number => e.ValueKind == JsonValueKind.Number,
        ConfigValueType.WholeNumber => IsInteger(e),
        ConfigValueType.Boolean => e.ValueKind is JsonValueKind.True or JsonValueKind.False,
        ConfigValueType.Text => e.ValueKind == JsonValueKind.String,
        ConfigValueType.NumberArray => e.ValueKind == JsonValueKind.Array && e.EnumerateArray().All(x => x.ValueKind == JsonValueKind.Number),
        ConfigValueType.IntegerArray => e.ValueKind == JsonValueKind.Array && e.EnumerateArray().All(IsInteger),
        ConfigValueType.StringArray => e.ValueKind == JsonValueKind.Array && e.EnumerateArray().All(x => x.ValueKind == JsonValueKind.String),
        ConfigValueType.ObjectArray => e.ValueKind == JsonValueKind.Array && e.EnumerateArray().All(x => x.ValueKind == JsonValueKind.Object),
        _ => false,
    };

    /// <summary>
    /// Общая проверка значения-переопределения (слои 3–5 §3.6, условия эксперимента); её вызывают и валидатор, и <see cref="ConfigSnapshot.Overlay(IReadOnlyDictionary{string, string})"/>,
    /// поэтому отказывают они одинаково. Значение — не объект и не null; тип — по схеме, а у ключей без схемы (файлы V0) —
    /// тот же вид JSON, что у текущего значения (true/false — один вид; у массива — тот же вид элементов).
    /// </summary>
    /// <param name="key">Ключ снимка.</param>
    /// <param name="currentRaw">Текущее каноническое значение ключа.</param>
    /// <param name="value">Новое значение.</param>
    /// <returns>Текст ошибки или <c>null</c>.</returns>
    internal static string? CheckOverrideValue(string key, string currentRaw, JsonElement value)
    {
        if (value.ValueKind is JsonValueKind.Object or JsonValueKind.Null)
        {
            return $"an override must be a value (number, string, boolean or array), not {value.ValueKind.ToString().ToLowerInvariant()}";
        }

        if (FindSchemaType(key) is { } type)
        {
            return Matches(value, type) ? null : $"value {value.GetRawText()} does not match type {type}";
        }

        using JsonDocument current = JsonDocument.Parse(currentRaw);
        return SameShape(current.RootElement, value) ? null : $"value {value.GetRawText()} does not match the kind of the current value {currentRaw}";
    }

    private static JsonValueKind Normalize(JsonValueKind kind) => kind == JsonValueKind.False ? JsonValueKind.True : kind;

    private static bool SameShape(JsonElement current, JsonElement value)
    {
        if (Normalize(current.ValueKind) != Normalize(value.ValueKind))
        {
            return false;
        }

        if (current.ValueKind != JsonValueKind.Array)
        {
            return true;
        }

        HashSet<JsonValueKind> kinds = [.. current.EnumerateArray().Select(x => Normalize(x.ValueKind))];
        return kinds.Count == 0 || value.EnumerateArray().All(x => kinds.Contains(Normalize(x.ValueKind)));
    }

    private static bool IsInteger(JsonElement e) =>
        e.ValueKind == JsonValueKind.Number && e.TryGetInt64(out _) && e.GetRawText().AsSpan().IndexOfAny(".eE") < 0;

    private static Dictionary<string, string>? ReadFile(IContentSource source, string path, string file, List<ConfigIssue> issues)
    {
        void Error(string? key, string message) => issues.Add(new(ConfigIssueSeverity.Error, file, key, message));

        JsonDocument doc;
        try
        {
            using Stream stream = source.Open(path);
            doc = JsonDocument.Parse(stream, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = false });
        }
        catch (JsonException ex)
        {
            Error(null, "not valid JSON: " + ex.Message);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Без стека: в отчёте нужна причина, а не трассировка.
            Error(null, "cannot read the file: " + ex.Message);
            return null;
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                Error(null, "the root must be an object");
                return null;
            }

            string expected = $"pfl.config.{file}/1";
            if (!doc.RootElement.TryGetProperty("schema", out JsonElement schema)
                || schema.ValueKind != JsonValueKind.String
                || schema.GetString() is not { } schemaName
                || schemaName != expected)
            {
                Error("schema", $"expected exactly '{expected}'");
            }

            var leaves = new Dictionary<string, string>(StringComparer.Ordinal);
            Flatten(doc.RootElement, string.Empty, leaves, Error);
            return leaves;
        }
    }

    private static void Flatten(JsonElement obj, string prefix, Dictionary<string, string> leaves, Action<string?, string> error)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty p in obj.EnumerateObject())
        {
            string path = prefix.Length == 0 ? p.Name : prefix + "." + p.Name;
            if (!seen.Add(p.Name))
            {
                error(path, "duplicate property name in the same object");
                continue;
            }

            if (prefix.Length == 0 && ConfigCanonical.IsReserved(p.Name))
            {
                continue;
            }

            if (p.Name.Length == 0 || p.Name.Contains('.', StringComparison.Ordinal))
            {
                error(path, "a key must be non-empty and must not contain '.'");
                continue;
            }

            if (p.Value.ValueKind == JsonValueKind.Object && p.Value.EnumerateObject().Any())
            {
                Flatten(p.Value, path, leaves, error);
            }
            else
            {
                leaves[path] = ConfigCanonical.Write(p.Value);
            }
        }
    }

    private static void CheckSchemaKeys(Dictionary<string, Dictionary<string, string>> leavesByFile, List<ConfigIssue> issues)
    {
        foreach ((string file, Dictionary<string, string> leaves) in leavesByFile)
        {
            if (ConfigSchema.IsLegacy(file))
            {
                continue;
            }

            foreach ((string key, string raw) in leaves.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                if (ConfigSchema.Find(file, key) is not { } type)
                {
                    issues.Add(new(ConfigIssueSeverity.Error, file, key, "unknown key"));
                    continue;
                }

                using JsonDocument doc = JsonDocument.Parse(raw);
                if (!Matches(doc.RootElement, type))
                {
                    issues.Add(new(ConfigIssueSeverity.Error, file, key, $"expected {type} but found {raw}"));
                }
            }

            foreach ((string schemaFile, string path, ConfigValueType _) in ConfigSchema.Entries)
            {
                if (schemaFile == file && !leaves.ContainsKey(path))
                {
                    issues.Add(new(ConfigIssueSeverity.Error, file, path, "required key is missing"));
                }
            }
        }
    }

    private static void CheckOwners(Dictionary<string, Dictionary<string, string>> leavesByFile, List<ConfigIssue> issues)
    {
        foreach (ConfigOwner owner in ConfigKeys.Owners)
        {
            var holders = leavesByFile
                .Where(kv => kv.Value.Keys.Any(k => k == owner.Path || k.StartsWith(owner.Path + ".", StringComparison.Ordinal)))
                .Select(kv => kv.Key)
                .Order(StringComparer.Ordinal)
                .ToList();
            foreach (string other in holders.Where(h => h != owner.File))
            {
                issues.Add(new(ConfigIssueSeverity.Error, other, owner.Path, $"the owner of this key is {owner.File}.json"));
            }

            if (!holders.Contains(owner.File))
            {
                issues.Add(owner.PendingInV0
                    ? new(ConfigIssueSeverity.Info, owner.File, owner.Path, "owner key is not defined yet (the consumer task adds it)")
                    : new(ConfigIssueSeverity.Error, owner.File, owner.Path, "owner key is missing"));
            }
        }
    }

    /// <summary>Согласованность чисел: «Дописал?» (<c>askAfterMs</c>) не раньше предела автозавершения (<c>tEndMaxMs</c>) у каждого вида. Проверяется на любом наборе значений: базовом, после Overlay, с условием эксперимента.</summary>
    /// <returns>Пары «путь внутри thresholds.json — сообщение».</returns>
    internal static IEnumerable<(string Path, string Message)> ConsistencyIssues(IReadOnlyDictionary<string, string> values)
    {
        foreach (string kind in new[] { "word", "letter" })
        {
            string ask = $"thresholds.completion.{kind}.askAfterMs";
            string max = $"thresholds.completion.{kind}.tEndMaxMs";
            if (values.TryGetValue(ask, out string? askRaw) && values.TryGetValue(max, out string? maxRaw)
                && double.TryParse(askRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out double askValue)
                && double.TryParse(maxRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out double maxValue)
                && askValue < maxValue)
            {
                yield return ($"completion.{kind}.askAfterMs", $"askAfterMs ({askRaw}) must not be less than tEndMaxMs ({maxRaw})");
            }
        }
    }

    private static void CheckConsistency(Dictionary<string, string> merged, List<ConfigIssue> issues)
    {
        foreach ((string path, string message) in ConsistencyIssues(merged))
        {
            issues.Add(new(ConfigIssueSeverity.Error, "thresholds", path, message));
        }
    }

    private static void CheckExperiments(Dictionary<string, string> merged, List<ConfigIssue> issues)
    {
        if (!merged.ContainsKey(ExperimentResolver.ConditionsKey) && !merged.ContainsKey(ExperimentResolver.AssignmentsKey))
        {
            return;
        }

        try
        {
            ExperimentResolver.Parse(merged.GetValueOrDefault(ExperimentResolver.ConditionsKey, "[]"), merged.GetValueOrDefault(ExperimentResolver.AssignmentsKey, "[]"));
        }
        catch (ConfigException ex)
        {
            foreach (string message in ex.Issues)
            {
                issues.Add(new(ConfigIssueSeverity.Error, "experiments", null, message));
            }

            return;
        }

        using JsonDocument doc = JsonDocument.Parse(merged.GetValueOrDefault(ExperimentResolver.ConditionsKey, "[]"));
        foreach (JsonElement condition in doc.RootElement.EnumerateArray())
        {
            string id = condition.GetProperty("id").GetString()!;
            if (!condition.TryGetProperty("overrides", out JsonElement overrides))
            {
                continue;
            }

            var effective = new Dictionary<string, string>(merged, StringComparer.Ordinal);
            foreach (JsonProperty o in overrides.EnumerateObject())
            {
                string where = string.Create(CultureInfo.InvariantCulture, $"condition '{id}' overrides '{o.Name}'");
                if (!merged.ContainsKey(o.Name))
                {
                    issues.Add(new(ConfigIssueSeverity.Error, "experiments", o.Name, where + ": no such configuration key"));
                }
                else if (CheckOverrideValue(o.Name, merged[o.Name], o.Value) is { } problem)
                {
                    issues.Add(new(ConfigIssueSeverity.Error, "experiments", o.Name, where + ": " + problem));
                }
                else
                {
                    effective[o.Name] = ConfigCanonical.Write(o.Value);
                }
            }

            foreach ((string path, string message) in ConsistencyIssues(effective))
            {
                issues.Add(new(ConfigIssueSeverity.Error, "experiments", "thresholds." + path, $"condition '{id}' applied to the base: {message}"));
            }
        }
    }
}
