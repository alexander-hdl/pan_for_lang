using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using PenForLang.Core;

namespace PenForLang.Lesson.Exercises;

/// <summary>Ошибка в <c>params.json</c> (формат <c>pfl.exercises.params/1</c>, ARCHITECTURE.md §5.4).</summary>
public sealed class ExerciseParamsException : Exception
{
    /// <summary>Создаёт исключение.</summary>
    public ExerciseParamsException(string message)
        : base(message)
    {
    }

    /// <summary>Создаёт исключение с причиной.</summary>
    public ExerciseParamsException(string message, Exception inner)
        : base(message, inner)
    {
    }
}

/// <summary>
/// Числовые параметры упражнений из <c>content/exercises/params.json</c> (ARCHITECTURE.md §5.4): по коду упражнения — объект,
/// который сценарий читает в свой тип через <see cref="For{T}"/>. Типы параметров регистрируются в <see cref="ExerciseParamsJsonContext"/> (R7).
/// </summary>
public sealed class ExerciseParams
{
    private readonly IReadOnlyDictionary<string, JsonElement> _byCode;

    /// <summary>Создаёт набор из уже разобранных объектов (ключ — код упражнения).</summary>
    public ExerciseParams(IReadOnlyDictionary<string, JsonElement> byCode)
    {
        ArgumentNullException.ThrowIfNull(byCode);
        _byCode = byCode;
    }

    /// <summary>Пустой набор.</summary>
    public static ExerciseParams Empty { get; } = new(new Dictionary<string, JsonElement>());

    /// <summary>Коды, для которых заданы параметры.</summary>
    public IEnumerable<string> Codes => _byCode.Keys;

    /// <summary>Заданы ли параметры упражнения.</summary>
    public bool Has(string exerciseCode) => _byCode.ContainsKey(exerciseCode);

    /// <summary>Параметры упражнения в типе <typeparamref name="T"/> (регистрируется в <see cref="ExerciseParamsJsonContext"/>).</summary>
    /// <exception cref="ExerciseParamsException">Параметров нет или они не разбираются.</exception>
    public T For<T>(string exerciseCode)
        where T : class
    {
        if (!_byCode.TryGetValue(exerciseCode, out JsonElement element))
        {
            throw new ExerciseParamsException($"No parameters for exercise '{exerciseCode}' in params.json.");
        }

        if (ExerciseParamsJsonContext.Default.GetTypeInfo(typeof(T)) is not JsonTypeInfo<T> info)
        {
            throw new InvalidOperationException($"Type {typeof(T).Name} is not registered in ExerciseParamsJsonContext.");
        }

        try
        {
            return element.Deserialize(info)
                ?? throw new ExerciseParamsException($"Parameters of '{exerciseCode}' are null.");
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            throw new ExerciseParamsException($"Parameters of '{exerciseCode}' do not match {typeof(T).Name}: {ex.Message}", ex);
        }
    }
}

/// <summary>Читает <c>params.json</c> через порт <see cref="IContentSource"/> (файлов домен не открывает).</summary>
public static class ExerciseParamsLoader
{
    /// <summary>Значение поля <c>schema</c>.</summary>
    public const string SchemaId = "pfl.exercises.params/1";

    /// <summary>Путь в контент-пакете.</summary>
    public const string DefaultPath = "exercises/params.json";

    /// <summary>Загружает параметры.</summary>
    /// <param name="source">Контент-пакет.</param>
    /// <param name="catalogCodes">Коды каталога упражнений (<c>content/exercises/catalog.json</c>): параметры неизвестного кода — ошибка.</param>
    /// <param name="path">Путь к файлу.</param>
    /// <exception cref="ExerciseParamsException">Нет файла, неверная схема или форма, код не из каталога.</exception>
    public static ExerciseParams Load(IContentSource source, IReadOnlySet<string> catalogCodes, string path = DefaultPath)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(catalogCodes);
        if (!source.Exists(path))
        {
            throw new ExerciseParamsException($"'{path}' not found.");
        }

        using Stream stream = source.Open(path);
        try
        {
            using JsonDocument doc = JsonDocument.Parse(
                stream, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return Parse(doc.RootElement, catalogCodes, path);
        }
        catch (JsonException ex)
        {
            throw new ExerciseParamsException($"'{path}' is not valid JSON: {ex.Message}", ex);
        }
    }

    private static ExerciseParams Parse(JsonElement root, IReadOnlySet<string> catalogCodes, string path)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new ExerciseParamsException($"'{path}': the root must be an object.");
        }

        if (!root.TryGetProperty("schema", out JsonElement schema) || schema.ValueKind != JsonValueKind.String
            || schema.GetString() != SchemaId)
        {
            throw new ExerciseParamsException($"'{path}': 'schema' must be \"{SchemaId}\".");
        }

        var byCode = new SortedDictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (JsonProperty property in root.EnumerateObject())
        {
            if (property.Name == "schema")
            {
                continue;
            }

            if (!catalogCodes.Contains(property.Name))
            {
                throw new ExerciseParamsException($"'{path}': '{property.Name}' is not an exercise code of the catalog.");
            }

            if (property.Value.ValueKind != JsonValueKind.Object)
            {
                throw new ExerciseParamsException($"'{path}': parameters of '{property.Name}' must be an object.");
            }

            byCode[property.Name] = property.Value.Clone();
        }

        return new ExerciseParams(byCode);
    }
}

/// <summary>Диапазон числа попыток (<c>attempts.min/max</c> в <c>params.json</c>).</summary>
public sealed record AttemptRange
{
    /// <summary>Создаёт диапазон.</summary>
    /// <param name="min">Не меньше (≥ 0).</param>
    /// <param name="max">Не больше (≥ min).</param>
    /// <exception cref="ArgumentException">Диапазон некорректен.</exception>
    public AttemptRange(int min, int max)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(min);
        if (max < min)
        {
            throw new ArgumentException($"Attempts max ({max}) must not be less than min ({min}).", nameof(max));
        }

        Min = min;
        Max = max;
    }

    /// <summary>Не меньше.</summary>
    public int Min { get; }

    /// <summary>Не больше.</summary>
    public int Max { get; }
}

/// <summary>Параметры E04 «Посмотри — запомни — пиши» (§5.4): <c>{ "flashMs": 2000, "attempts": { "min": 2, "max": 3 } }</c>.</summary>
/// <param name="FlashMs">Сколько показывать эталон, мс.</param>
/// <param name="Attempts">Число попыток.</param>
public sealed record MemoryParams(int FlashMs, AttemptRange Attempts)
{
    private bool Consistent { get; } = Ensure(FlashMs, Attempts);

    private static bool Ensure(int flashMs, AttemptRange attempts)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(flashMs, 0);
        ArgumentNullException.ThrowIfNull(attempts);
        ArgumentOutOfRangeException.ThrowIfLessThan(attempts.Max, 1);
        return true;
    }
}

/// <summary>
/// Source-generated JSON-контекст для <c>params.json</c> (R7): camelCase, обязательные параметры конструктора,
/// неизвестные ключи — ошибка (опечатка не должна молча давать значение по умолчанию). Новые типы параметров регистрируются здесь.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = false,
    RespectRequiredConstructorParameters = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(MemoryParams))]
[JsonSerializable(typeof(AttemptRange))]
[JsonSerializable(typeof(TraceParams))]
[JsonSerializable(typeof(CopyParams))]
[JsonSerializable(typeof(SoundToLetterParams))]
[JsonSerializable(typeof(FirstEncounterParams))]
[JsonSerializable(typeof(ReadWriteParams))]
[JsonSerializable(typeof(DictationParams))]
[JsonSerializable(typeof(PictureToWordParams))]
[JsonSerializable(typeof(ReadWordParams))]
[JsonSerializable(typeof(PhraseCopyParams))]
public sealed partial class ExerciseParamsJsonContext : JsonSerializerContext;
