using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;

namespace PenForLang.Core.Config;

/// <summary>
/// Неизменяемый снимок конфигурации (ARCHITECTURE.md §3.6): плоская карта «точечный путь → каноническая запись значения JSON»
/// и <see cref="ConfigHash"/>. Снимок фиксируется на сессию и пишется в <c>sessions</c> и <c>attempts</c> (§6.6).
/// Служебные ключи файлов (<c>schema</c>, <c>version</c>, <c>meta</c>) в снимок не входят.
/// </summary>
public sealed class ConfigSnapshot
{
    private readonly ImmutableSortedDictionary<string, string> _fileHashes;

    private ConfigSnapshot(ImmutableSortedDictionary<string, string> values)
    {
        Values = values;
        ConfigHash = ConfigCanonical.Hash(values);
        _fileHashes = values
            .GroupBy(kv => FileOf(kv.Key), StringComparer.Ordinal)
            .ToImmutableSortedDictionary(g => g.Key, g => ConfigCanonical.Hash(g), StringComparer.Ordinal);
    }

    /// <summary>
    /// Общий хеш снимка: SHA-256 (hex, нижний регистр) канонического JSON — один объект «ключ → значение», ключи по
    /// <see cref="StringComparer.Ordinal"/>, без пробелов. Правило чисел: значение записывается <b>как в файле</b>
    /// (<c>1</c>, <c>1.0</c> и <c>1e0</c> дают разные хеши), массивы сохраняют порядок, вложенные объекты внутри массивов
    /// сортируют ключи. Порядок ключей в файле, пробелы, комментарии и служебные поля (<c>schema</c>, <c>version</c>, <c>meta</c>) на хеш не влияют.
    /// </summary>
    public string ConfigHash { get; }

    /// <summary>
    /// Хеш одного файла (<paramref name="file"/> — имя без расширения, например <c>scoring</c>): та же запись, что у
    /// <see cref="ConfigHash"/>, но только по ключам этого файла. Правка другого файла его не меняет — по нему оценщик и кеш эталонов (§6.6)
    /// узнают, что <c>scoring.json</c> не менялся. Файл без ключей даёт хеш пустого объекта.
    /// </summary>
    public string HashOf(string file)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        return _fileHashes.TryGetValue(file, out string? hash) ? hash : ConfigCanonical.Hash([]);
    }

    /// <summary>Значения: ключ (файл + точечный путь, <c>learner.vocab.newPerWeekMax</c>) → каноническая запись JSON. Листья: числа, строки, булевы, массивы целиком.</summary>
    public ImmutableSortedDictionary<string, string> Values { get; }

    /// <summary>Создаёт снимок из готовых значений (ключ → каноническая запись JSON).</summary>
    /// <exception cref="ArgumentException">Значение — не корректный JSON, в ключе нет имени файла или значение конфликтует с разделом.</exception>
    public static ConfigSnapshot FromRawValues(IEnumerable<KeyValuePair<string, string>> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        ImmutableSortedDictionary<string, string>.Builder builder = ImmutableSortedDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        foreach ((string key, string raw) in values)
        {
            ArgumentException.ThrowIfNullOrEmpty(key);
            if (!key.Contains('.', StringComparison.Ordinal))
            {
                throw new ArgumentException($"Key '{key}' must start with the file name: 'file.path'.", nameof(values));
            }

            using JsonDocument doc = JsonDocument.Parse(raw);
            builder[key] = ConfigCanonical.Write(doc.RootElement);
        }

        foreach (string key in builder.Keys)
        {
            if (builder.Keys.Any(other => other.StartsWith(key + ".", StringComparison.Ordinal)))
            {
                throw new ArgumentException($"Key '{key}' is both a value and a section.", nameof(values));
            }
        }

        return new ConfigSnapshot(builder.ToImmutable());
    }

    /// <summary>Есть ли ключ.</summary>
    public bool Contains(string key) => Values.ContainsKey(key);

    /// <summary>Каноническая запись значения.</summary>
    /// <exception cref="KeyNotFoundException">Ключа нет.</exception>
    public string GetRaw(string key) =>
        Values.TryGetValue(key, out string? raw) ? raw : throw new KeyNotFoundException($"Config key '{key}' is not defined.");

    /// <summary>Число.</summary>
    /// <exception cref="KeyNotFoundException">Ключа нет.</exception>
    /// <exception cref="InvalidOperationException">Значение другого типа.</exception>
    public double GetDouble(string key) => Read(key, JsonValueKind.Number, e => e.GetDouble());

    /// <summary>Целое число.</summary>
    /// <exception cref="KeyNotFoundException">Ключа нет.</exception>
    /// <exception cref="InvalidOperationException">Значение другого типа или не целое.</exception>
    public int GetInt(string key) => Read(key, JsonValueKind.Number, e => e.TryGetInt32(out int v) ? v : throw new InvalidOperationException($"Config key '{key}' is not an integer."));

    /// <summary>Логическое значение.</summary>
    /// <exception cref="KeyNotFoundException">Ключа нет.</exception>
    /// <exception cref="InvalidOperationException">Значение другого типа.</exception>
    public bool GetBool(string key) =>
        Read(key, null, e => e.ValueKind is JsonValueKind.True or JsonValueKind.False ? e.GetBoolean() : throw new InvalidOperationException($"Config key '{key}' is not a boolean."));

    /// <summary>Строка.</summary>
    /// <exception cref="KeyNotFoundException">Ключа нет.</exception>
    /// <exception cref="InvalidOperationException">Значение другого типа.</exception>
    public string GetString(string key) => Read(key, JsonValueKind.String, e => e.GetString()!);

    /// <summary>Массив чисел.</summary>
    /// <exception cref="KeyNotFoundException">Ключа нет.</exception>
    /// <exception cref="InvalidOperationException">Значение — не массив чисел.</exception>
    public ImmutableArray<double> GetDoubleArray(string key) =>
        ReadArray(key, JsonValueKind.Number, e => e.GetDouble());

    /// <summary>Массив целых чисел.</summary>
    /// <exception cref="KeyNotFoundException">Ключа нет.</exception>
    /// <exception cref="InvalidOperationException">Значение — не массив целых.</exception>
    public ImmutableArray<int> GetIntArray(string key) =>
        ReadArray(key, JsonValueKind.Number, e => e.TryGetInt32(out int v) ? v : throw new InvalidOperationException($"Config key '{key}' has a non-integer element."));

    /// <summary>Массив строк.</summary>
    /// <exception cref="KeyNotFoundException">Ключа нет.</exception>
    /// <exception cref="InvalidOperationException">Значение — не массив строк.</exception>
    public ImmutableArray<string> GetStringArray(string key) =>
        ReadArray(key, JsonValueKind.String, e => e.GetString()!);

    /// <summary>
    /// Накладывает переопределения слоем поверх снимка (слои 3–5 §3.6, в том числе условия эксперимента): ключ → каноническая
    /// запись JSON. Ключ обязан уже существовать в снимке (опечатка — ошибка; раздел вместо значения — ошибка), тип нового значения
    /// обязан совпасть с описанным в <see cref="ConfigSchema"/>. Хеши нового снимка считаются заново; исходный снимок не меняется.
    /// </summary>
    /// <exception cref="ConfigException">Значение не JSON, не лист (объект) или другого типа, чем в схеме.</exception>
    public ConfigSnapshot Overlay(IReadOnlyDictionary<string, string> overrides)
    {
        ArgumentNullException.ThrowIfNull(overrides);
        if (overrides.Count == 0)
        {
            return this;
        }

        ImmutableSortedDictionary<string, string>.Builder builder = Values.ToBuilder();
        var issues = new List<string>();
        foreach ((string key, string raw) in overrides)
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(raw);
                if (!Values.ContainsKey(key))
                {
                    issues.Add(Values.Keys.Any(k => k.StartsWith(key + ".", StringComparison.Ordinal))
                        ? $"{key}: is a section, not a value"
                        : Values.Keys.Any(k => key.StartsWith(k + ".", StringComparison.Ordinal))
                            ? $"{key}: conflicts with an existing value"
                            : $"{key}: no such configuration key");
                    continue;
                }

                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    issues.Add($"{key}: an override must be a value, not an object");
                    continue;
                }

                if (ConfigValidator.FindSchemaType(key) is { } expected && !ConfigValidator.Matches(doc.RootElement, expected))
                {
                    issues.Add($"{key}: override {raw} does not match type {expected}");
                    continue;
                }

                builder[key] = ConfigCanonical.Write(doc.RootElement);
            }
            catch (JsonException ex)
            {
                issues.Add($"{key}: override is not valid JSON ({ex.Message})");
            }
        }

        return issues.Count > 0 ? throw new ConfigException(issues) : new ConfigSnapshot(builder.ToImmutable());
    }

    /// <summary>Накладывает условия эксперимента (<see cref="ExperimentConditions.Overrides"/>).</summary>
    /// <exception cref="ConfigException">См. <see cref="Overlay(IReadOnlyDictionary{string, string})"/>.</exception>
    public ConfigSnapshot Overlay(ExperimentConditions conditions)
    {
        ArgumentNullException.ThrowIfNull(conditions);
        return Overlay(conditions.Overrides);
    }

    private static string FileOf(string key) => key[..key.IndexOf('.', StringComparison.Ordinal)];

    internal static ConfigSnapshot Create(ImmutableSortedDictionary<string, string> values) => new(values);

    private T Read<T>(string key, JsonValueKind? kind, Func<JsonElement, T> convert)
    {
        using JsonDocument doc = JsonDocument.Parse(GetRaw(key));
        JsonElement e = doc.RootElement;
        return kind is { } k && e.ValueKind != k
            ? throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"Config key '{key}' is {e.ValueKind}, expected {k}."))
            : convert(e);
    }

    private ImmutableArray<T> ReadArray<T>(string key, JsonValueKind elementKind, Func<JsonElement, T> convert)
    {
        using JsonDocument doc = JsonDocument.Parse(GetRaw(key));
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException($"Config key '{key}' is not an array.");
        }

        ImmutableArray<T>.Builder builder = ImmutableArray.CreateBuilder<T>();
        foreach (JsonElement item in doc.RootElement.EnumerateArray())
        {
            if (item.ValueKind != elementKind)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"Config key '{key}' has an element of kind {item.ValueKind}, expected {elementKind}."));
            }

            builder.Add(convert(item));
        }

        return builder.ToImmutable();
    }
}
