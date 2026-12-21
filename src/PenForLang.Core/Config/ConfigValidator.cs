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
/// схема, неизвестные ключи и типы (кроме файлов V0, см. <see cref="ConfigSchema.IsLegacy"/>), каждый ключ — ровно в одном файле,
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
        CheckUniqueness(leavesByFile, issues);
        CheckOwners(leavesByFile, issues);

        var merged = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string _, Dictionary<string, string> leaves) in leavesByFile)
        {
            foreach ((string key, string raw) in leaves)
            {
                merged.TryAdd(key, raw);
            }
        }

        CheckExperiments(merged, issues);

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

    internal static ConfigValueType? FindSchemaType(string key)
    {
        foreach ((string _, string path, ConfigValueType type) in ConfigSchema.Entries)
        {
            if (path == key)
            {
                return type;
            }
        }

        return null;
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

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                Error(null, "the root must be an object");
                return null;
            }

            string expected = $"pfl.config.{file}/";
            if (!doc.RootElement.TryGetProperty("schema", out JsonElement schema)
                || schema.ValueKind != JsonValueKind.String
                || schema.GetString() is not { } schemaName
                || !schemaName.StartsWith(expected, StringComparison.Ordinal))
            {
                Error("schema", $"expected a string starting with '{expected}'");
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

    private static void CheckUniqueness(Dictionary<string, Dictionary<string, string>> leavesByFile, List<ConfigIssue> issues)
    {
        var filesByKey = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach ((string file, Dictionary<string, string> leaves) in leavesByFile)
        {
            foreach (string key in leaves.Keys)
            {
                if (!filesByKey.TryGetValue(key, out List<string>? files))
                {
                    filesByKey[key] = files = [];
                }

                files.Add(file);
            }
        }

        foreach ((string key, List<string> files) in filesByKey)
        {
            if (files.Count > 1)
            {
                issues.Add(new(ConfigIssueSeverity.Error, null, key, "defined in more than one file: " + string.Join(", ", files.Order(StringComparer.Ordinal).Select(f => f + ".json")) + " (each key has exactly one owner file, A25)"));
            }

            // Лист в одном месте и раздел в другом: «a.b» — значение, а «a.b.c» — тоже ключ.
            for (int cut = key.IndexOf('.', StringComparison.Ordinal); cut > 0; cut = key.IndexOf('.', cut + 1))
            {
                if (filesByKey.TryGetValue(key[..cut], out List<string>? parentFiles))
                {
                    issues.Add(new(ConfigIssueSeverity.Error, null, key[..cut], $"is a value in {string.Join(", ", parentFiles)} but a section in {string.Join(", ", files)}"));
                }
            }
        }
    }

    private static void CheckOwners(Dictionary<string, Dictionary<string, string>> leavesByFile, List<ConfigIssue> issues)
    {
        foreach (ConfigOwner owner in ConfigKeys.Owners)
        {
            var holders = leavesByFile
                .Where(kv => kv.Value.Keys.Any(k => k == owner.Key || k.StartsWith(owner.Key + ".", StringComparison.Ordinal)))
                .Select(kv => kv.Key)
                .Order(StringComparer.Ordinal)
                .ToList();
            foreach (string other in holders.Where(h => h != owner.File))
            {
                issues.Add(new(ConfigIssueSeverity.Error, other, owner.Key, $"the owner of this key is {owner.File}.json"));
            }

            if (!holders.Contains(owner.File))
            {
                issues.Add(owner.PendingInV0
                    ? new(ConfigIssueSeverity.Info, owner.File, owner.Key, "owner key is not defined yet (the consumer task adds it)")
                    : new(ConfigIssueSeverity.Error, owner.File, owner.Key, "owner key is missing"));
            }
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

            foreach (JsonProperty o in overrides.EnumerateObject())
            {
                string where = string.Create(CultureInfo.InvariantCulture, $"condition '{id}' overrides '{o.Name}'");
                if (!merged.ContainsKey(o.Name))
                {
                    issues.Add(new(ConfigIssueSeverity.Error, "experiments", o.Name, where + ": no such configuration key"));
                }
                else if (FindSchemaType(o.Name) is { } type && !Matches(o.Value, type))
                {
                    issues.Add(new(ConfigIssueSeverity.Error, "experiments", o.Name, where + $": value {o.Value.GetRawText()} does not match type {type}"));
                }
            }
        }
    }
}
