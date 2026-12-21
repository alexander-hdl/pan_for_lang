using System.Text.Json;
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
/// который сценарий читает в свой тип через <see cref="For{T}"/>. Типы параметров регистрируются в <see cref="LessonJsonContext"/> (R7).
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

    /// <summary>Параметры упражнения в типе <typeparamref name="T"/> (регистрируется в <see cref="LessonJsonContext"/>).</summary>
    /// <exception cref="ExerciseParamsException">Параметров нет или они не разбираются.</exception>
    public T For<T>(string exerciseCode)
        where T : class
    {
        if (!_byCode.TryGetValue(exerciseCode, out JsonElement element))
        {
            throw new ExerciseParamsException($"No parameters for exercise '{exerciseCode}' in params.json.");
        }

        if (LessonJsonContext.Default.GetTypeInfo(typeof(T)) is not JsonTypeInfo<T> info)
        {
            throw new InvalidOperationException($"Type {typeof(T).Name} is not registered in LessonJsonContext.");
        }

        try
        {
            return element.Deserialize(info)
                ?? throw new ExerciseParamsException($"Parameters of '{exerciseCode}' are null.");
        }
        catch (JsonException ex)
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
    /// <exception cref="ExerciseParamsException">Нет файла, неверная схема или форма, код не похож на код упражнения.</exception>
    public static ExerciseParams Load(IContentSource source, string path = DefaultPath)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.Exists(path))
        {
            throw new ExerciseParamsException($"'{path}' not found.");
        }

        using Stream stream = source.Open(path);
        try
        {
            using JsonDocument doc = JsonDocument.Parse(
                stream, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return Parse(doc.RootElement, path);
        }
        catch (JsonException ex)
        {
            throw new ExerciseParamsException($"'{path}' is not valid JSON: {ex.Message}", ex);
        }
    }

    private static ExerciseParams Parse(JsonElement root, string path)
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

            if (!IsExerciseCode(property.Name))
            {
                throw new ExerciseParamsException($"'{path}': '{property.Name}' is not an exercise code (E01…E41, E14a).");
            }

            if (property.Value.ValueKind != JsonValueKind.Object)
            {
                throw new ExerciseParamsException($"'{path}': parameters of '{property.Name}' must be an object.");
            }

            byCode[property.Name] = property.Value.Clone();
        }

        return new ExerciseParams(byCode);
    }

    private static bool IsExerciseCode(string name) =>
        name.Length is 3 or 4 && name[0] == 'E' && char.IsAsciiDigit(name[1]) && char.IsAsciiDigit(name[2])
        && (name.Length == 3 || char.IsAsciiLetterLower(name[3]));
}

/// <summary>Диапазон числа попыток (<c>attempts.min/max</c> в <c>params.json</c>).</summary>
/// <param name="Min">Не меньше.</param>
/// <param name="Max">Не больше.</param>
public sealed record AttemptRange(int Min, int Max);

/// <summary>Параметры E04 «Посмотри — запомни — пиши» (§5.4): <c>{ "flashMs": 2000, "attempts": { "min": 2, "max": 3 } }</c>.</summary>
/// <param name="FlashMs">Сколько показывать эталон, мс.</param>
/// <param name="Attempts">Число попыток.</param>
public sealed record MemoryParams(int FlashMs, AttemptRange Attempts);
