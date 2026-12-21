using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;

namespace PenForLang.Core.Config;

/// <summary>
/// Разрешение условий эксперимента пилота (<c>experiments.json</c>, ARCHITECTURE.md §3.6, A21): по профилю, элементу и дате
/// даёт <see cref="ExperimentConditions"/> — список id и переопределения ключей. Правила:
/// назначение действует, если профиль совпал (<c>"*"</c> — любой, иначе число), элемент входит в <c>items</c> (точное совпадение
/// <see cref="ItemId"/>) и дата не раньше <c>from</c>. Подошедшие назначения применяются по порядку в файле; id не повторяются.
/// Два назначения, которые могут сработать вместе и задают один ключ разными значениями, — ошибка загрузки (неоднозначность).
/// </summary>
public sealed class ExperimentResolver
{
    /// <summary>Ключ снимка: список условий.</summary>
    public const string ConditionsKey = "experiments.conditions";

    /// <summary>Ключ снимка: список назначений.</summary>
    public const string AssignmentsKey = "experiments.assignments";

    private readonly ImmutableArray<Assignment> _assignments;
    private readonly ImmutableDictionary<string, Condition> _conditions;

    private ExperimentResolver(ImmutableDictionary<string, Condition> conditions, ImmutableArray<Assignment> assignments)
    {
        _conditions = conditions;
        _assignments = assignments;
    }

    /// <summary>Резолвер без условий: <see cref="Resolve"/> всегда даёт <see cref="ExperimentConditions.None"/>.</summary>
    public static ExperimentResolver Empty { get; } = new(ImmutableDictionary<string, Condition>.Empty, ImmutableArray<Assignment>.Empty);

    /// <summary>Id всех известных условий.</summary>
    public IReadOnlyCollection<string> ConditionIds => _conditions.Keys.Order(StringComparer.Ordinal).ToArray();

    /// <summary>Строит резолвер из снимка конфигурации (ключи <c>conditions</c> и <c>assignments</c>); нет ключей — пустой.</summary>
    /// <exception cref="ConfigException">Описание условий некорректно.</exception>
    public static ExperimentResolver FromSnapshot(ConfigSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return snapshot.Contains(ConditionsKey) || snapshot.Contains(AssignmentsKey)
            ? Parse(
                snapshot.Contains(ConditionsKey) ? snapshot.GetRaw(ConditionsKey) : "[]",
                snapshot.Contains(AssignmentsKey) ? snapshot.GetRaw(AssignmentsKey) : "[]")
            : Empty;
    }

    /// <summary>Разбирает массивы <c>conditions</c> и <c>assignments</c> (JSON-текст).</summary>
    /// <exception cref="ConfigException">Описание условий некорректно: все найденные замечания.</exception>
    public static ExperimentResolver Parse(string conditionsJson, string assignmentsJson)
    {
        ArgumentNullException.ThrowIfNull(conditionsJson);
        ArgumentNullException.ThrowIfNull(assignmentsJson);
        var issues = new List<string>();
        ImmutableDictionary<string, Condition> conditions = ParseConditions(conditionsJson, issues);
        ImmutableArray<Assignment> assignments = ParseAssignments(assignmentsJson, conditions, issues);
        if (issues.Count == 0)
        {
            CheckAmbiguity(assignments, conditions, issues);
        }

        return issues.Count > 0 ? throw new ConfigException(issues) : new ExperimentResolver(conditions, assignments);
    }

    /// <summary>Условия, действующие для профиля, элемента и даты (<c>from</c> включительно).</summary>
    public ExperimentConditions Resolve(long profile, ItemId item, DateOnly date)
    {
        ImmutableArray<string>.Builder ids = ImmutableArray.CreateBuilder<string>();
        ImmutableDictionary<string, string>.Builder overrides = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        foreach (Assignment a in _assignments)
        {
            if ((a.Profile is { } p && p != profile) || date < a.From || !a.Items.Contains(item.Value))
            {
                continue;
            }

            if (!ids.Contains(a.ConditionId, StringComparer.Ordinal))
            {
                ids.Add(a.ConditionId);
            }

            foreach ((string key, string value) in _conditions[a.ConditionId].Overrides)
            {
                overrides[key] = value;
            }
        }

        return ids.Count == 0 ? ExperimentConditions.None : new ExperimentConditions(ids.ToImmutable(), overrides.ToImmutable());
    }

    private static ImmutableDictionary<string, Condition> ParseConditions(string json, List<string> issues)
    {
        ImmutableDictionary<string, Condition>.Builder result = ImmutableDictionary.CreateBuilder<string, Condition>(StringComparer.Ordinal);
        foreach ((JsonElement e, int i) in Items(json, ConditionsKey, issues))
        {
            string at = $"{ConditionsKey}[{i}]";
            if (e.ValueKind != JsonValueKind.Object)
            {
                issues.Add($"{at}: expected an object");
                continue;
            }

            string? id = null;
            ImmutableDictionary<string, string>.Builder overrides = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
            var seenFields = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty p in e.EnumerateObject())
            {
                if (!seenFields.Add(p.Name))
                {
                    issues.Add($"{at}.{p.Name}: duplicate field");
                    continue;
                }

                switch (p.Name)
                {
                    case "id" when p.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(p.Value.GetString()):
                        id = p.Value.GetString();
                        break;
                    case "overrides" when p.Value.ValueKind == JsonValueKind.Object:
                        foreach (JsonProperty o in p.Value.EnumerateObject())
                        {
                            if (o.Value.ValueKind == JsonValueKind.Object || o.Value.ValueKind == JsonValueKind.Null)
                            {
                                issues.Add($"{at}.overrides.{o.Name}: a value must be a number, string, boolean or array");
                            }
                            else if (!overrides.TryAdd(o.Name, ConfigCanonical.Write(o.Value)))
                            {
                                issues.Add($"{at}.overrides.{o.Name}: duplicate key");
                            }
                        }

                        break;
                    default:
                        issues.Add($"{at}.{p.Name}: unknown or malformed field");
                        break;
                }
            }

            if (id is null)
            {
                issues.Add($"{at}: 'id' (non-empty string) is required");
            }
            else if (!result.TryAdd(id, new Condition(id, overrides.ToImmutable())))
            {
                issues.Add($"{at}: duplicate condition id '{id}'");
            }
        }

        return result.ToImmutable();
    }

    private static ImmutableArray<Assignment> ParseAssignments(string json, ImmutableDictionary<string, Condition> conditions, List<string> issues)
    {
        ImmutableArray<Assignment>.Builder result = ImmutableArray.CreateBuilder<Assignment>();
        foreach ((JsonElement e, int i) in Items(json, AssignmentsKey, issues))
        {
            string at = $"{AssignmentsKey}[{i}]";
            if (e.ValueKind != JsonValueKind.Object)
            {
                issues.Add($"{at}: expected an object");
                continue;
            }

            bool hasProfile = false;
            long? profile = null;
            ImmutableHashSet<string>? items = null;
            string? condition = null;
            DateOnly? from = null;
            var seenFields = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty p in e.EnumerateObject())
            {
                if (!seenFields.Add(p.Name))
                {
                    issues.Add($"{at}.{p.Name}: duplicate field");
                    continue;
                }

                switch (p.Name)
                {
                    case "profile":
                        hasProfile = true;
                        if (p.Value.ValueKind == JsonValueKind.String && p.Value.GetString() == "*")
                        {
                            profile = null;
                        }
                        else if (p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt64(out long id))
                        {
                            profile = id;
                        }
                        else
                        {
                            hasProfile = false;
                            issues.Add($"{at}.profile: expected \"*\" or an integer profile id");
                        }

                        break;
                    case "items" when p.Value.ValueKind == JsonValueKind.Array:
                        items = ReadItems(p.Value, at, issues);
                        break;
                    case "condition" when p.Value.ValueKind == JsonValueKind.String:
                        condition = p.Value.GetString();
                        break;
                    case "from" when p.Value.ValueKind == JsonValueKind.String:
                        if (DateOnly.TryParseExact(p.Value.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly d))
                        {
                            from = d;
                        }
                        else
                        {
                            issues.Add($"{at}.from: expected a date yyyy-MM-dd");
                        }

                        break;
                    default:
                        issues.Add($"{at}.{p.Name}: unknown or malformed field");
                        break;
                }
            }

            if (!hasProfile || items is null || condition is null || from is null)
            {
                issues.Add($"{at}: 'profile', 'items', 'condition' and 'from' are required");
            }
            else if (!conditions.ContainsKey(condition))
            {
                issues.Add($"{at}.condition: unknown condition '{condition}'");
            }
            else
            {
                result.Add(new Assignment(profile, items, condition, from.Value));
            }
        }

        return result.ToImmutable();
    }

    private static ImmutableHashSet<string> ReadItems(JsonElement array, string at, List<string> issues)
    {
        ImmutableHashSet<string>.Builder set = ImmutableHashSet.CreateBuilder<string>(StringComparer.Ordinal);
        foreach (JsonElement item in array.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString()))
            {
                set.Add(item.GetString()!);
            }
            else
            {
                issues.Add($"{at}.items: every element must be a non-empty item id string");
            }
        }

        if (set.Count == 0)
        {
            issues.Add($"{at}.items: at least one item is required");
        }

        return set.ToImmutable();
    }

    private static void CheckAmbiguity(ImmutableArray<Assignment> assignments, ImmutableDictionary<string, Condition> conditions, List<string> issues)
    {
        for (int i = 0; i < assignments.Length; i++)
        {
            for (int j = i + 1; j < assignments.Length; j++)
            {
                Assignment a = assignments[i];
                Assignment b = assignments[j];
                bool sameProfile = a.Profile is null || b.Profile is null || a.Profile == b.Profile;
                if (!sameProfile || !a.Items.Overlaps(b.Items) || a.ConditionId == b.ConditionId)
                {
                    continue;
                }

                foreach ((string key, string value) in conditions[a.ConditionId].Overrides)
                {
                    if (conditions[b.ConditionId].Overrides.TryGetValue(key, out string? other) && other != value)
                    {
                        issues.Add($"{AssignmentsKey}[{i}] and [{j}]: conditions '{a.ConditionId}' and '{b.ConditionId}' can apply together and set '{key}' differently");
                    }
                }
            }
        }
    }

    private static List<(JsonElement Element, int Index)> Items(string json, string name, List<string> issues)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            issues.Add($"{name}: not valid JSON ({ex.Message})");
            return [];
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                issues.Add($"{name}: expected an array");
                return [];
            }

            // Элементы копируются, чтобы пережить Dispose документа.
            return doc.RootElement.EnumerateArray().Select((e, i) => (e.Clone(), i)).ToList();
        }
    }

    private sealed record Condition(string Id, ImmutableDictionary<string, string> Overrides);

    private sealed record Assignment(long? Profile, ImmutableHashSet<string> Items, string ConditionId, DateOnly From);
}
