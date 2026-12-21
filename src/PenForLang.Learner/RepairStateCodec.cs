using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;

namespace PenForLang.Learner;

/// <summary>Состояние цикла исправления не читается: неизвестная версия формата, неизвестный код или повреждённая запись.</summary>
public sealed class RepairStateFormatException : Exception
{
    /// <summary>Создаёт исключение с описанием проблемы.</summary>
    public RepairStateFormatException(string message)
        : base(message)
    {
    }

    /// <summary>Создаёт исключение с описанием проблемы и причиной.</summary>
    public RepairStateFormatException(string message, Exception inner)
        : base(message, inner)
    {
    }
}

/// <summary>
/// Запись <see cref="RepairState"/> в строку JSON для колонки <c>item_state.repair_json</c> и чтение обратно.
/// Формат версионирован, состояния записаны строковыми кодами, а не числами перечисления: перестановка значений
/// <see cref="RepairStage"/> сохранённых данных не ломает. Ввода-вывода нет.
/// </summary>
public static class RepairStateCodec
{
    /// <summary>Текущая версия формата.</summary>
    public const int Version = 1;

    private static readonly ImmutableDictionary<RepairStage, string> Codes = ImmutableDictionary<RepairStage, string>.Empty
        .Add(RepairStage.Idle, "idle")
        .Add(RepairStage.Triggered, "triggered")
        .Add(RepairStage.Awareness, "awareness")
        .Add(RepairStage.SlowControlled, "slowControlled")
        .Add(RepairStage.Interleaved, "interleaved")
        .Add(RepairStage.Transfer, "transfer")
        .Add(RepairStage.SpeedCheckDue, "speedCheckDue")
        .Add(RepairStage.Flagged, "flagged");

    /// <summary>Строковый код состояния для хранения.</summary>
    public static string CodeOf(RepairStage stage) => Codes[stage];

    /// <summary>Записывает состояние.</summary>
    public static string Serialize(RepairState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject();
            w.WriteNumber("v", Version);
            w.WriteString("stage", CodeOf(state.Stage));
            w.WriteNumber("cycles", state.Cycles);
            w.WriteStartArray("processErrorSessions");
            foreach (int s in state.ProcessErrorSessions.IsDefault ? [] : state.ProcessErrorSessions)
            {
                w.WriteNumberValue(s);
            }

            w.WriteEndArray();
            WriteInt(w, "triggeredInSession", state.TriggeredInSession);
            WriteInt(w, "lastSession", state.LastSession);
            WriteInt(w, "lastSlotSession", state.LastSlotSession);
            w.WriteNumber("slotsInCycle", state.SlotsInCycle);
            w.WriteNumber("stageStreak", state.StageStreak);
            w.WriteBoolean("pairDone", state.PairDone);
            w.WriteBoolean("wordDone", state.WordDone);
            WriteDate(w, "transferLastDate", state.TransferLastDate);
            WriteDate(w, "speedCheckDueOn", state.SpeedCheckDueOn);
            w.WriteBoolean("parentFlagRaised", state.ParentFlagRaised);
            w.WriteBoolean("printHabitCycleStarted", state.PrintHabitCycleStarted);
            if (state.LastAttemptId is { } id)
            {
                w.WriteNumber("lastAttemptId", id);
            }
            else
            {
                w.WriteNull("lastAttemptId");
            }

            w.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Читает состояние.</summary>
    /// <exception cref="RepairStateFormatException">Неизвестная версия или код, нет поля, неверный тип, отрицательный счётчик.</exception>
    public static RepairState Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new RepairStateFormatException("repair_json must be a JSON object");
            }

            int version = Field(root, "v").GetInt32();
            if (version != Version)
            {
                throw new RepairStateFormatException($"repair_json: unsupported format version {version}, expected {Version}");
            }

            string code = Field(root, "stage").GetString() ?? string.Empty;
            RepairStage? stage = Codes.Where(p => p.Value == code).Select(p => (RepairStage?)p.Key).FirstOrDefault();
            if (stage is null)
            {
                throw new RepairStateFormatException($"repair_json: unknown stage code '{code}'");
            }

            var sessions = ImmutableArray.CreateBuilder<int>();
            foreach (JsonElement e in Field(root, "processErrorSessions").EnumerateArray())
            {
                sessions.Add(e.GetInt32());
            }

            JsonElement attempt = Field(root, "lastAttemptId");
            return new RepairState(
                stage.Value,
                Counter(root, "cycles"),
                sessions.ToImmutable(),
                ReadInt(root, "triggeredInSession"),
                ReadInt(root, "lastSession"),
                ReadInt(root, "lastSlotSession"),
                Counter(root, "slotsInCycle"),
                Counter(root, "stageStreak"),
                Field(root, "pairDone").GetBoolean(),
                Field(root, "wordDone").GetBoolean(),
                ReadDate(root, "transferLastDate"),
                ReadDate(root, "speedCheckDueOn"),
                Field(root, "parentFlagRaised").GetBoolean(),
                Field(root, "printHabitCycleStarted").GetBoolean(),
                attempt.ValueKind == JsonValueKind.Null ? null : attempt.GetInt64());
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or KeyNotFoundException)
        {
            throw new RepairStateFormatException("repair_json is malformed: " + ex.Message, ex);
        }
    }

    private static JsonElement Field(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement e) ? e : throw new KeyNotFoundException($"field '{name}' is missing");

    private static int Counter(JsonElement root, string name)
    {
        int value = Field(root, name).GetInt32();
        return value >= 0 ? value : throw new RepairStateFormatException($"repair_json: field '{name}' must not be negative, got {value}");
    }

    private static int? ReadInt(JsonElement root, string name) =>
        Field(root, name) is { ValueKind: not JsonValueKind.Null } e ? e.GetInt32() : null;

    private static DateOnly? ReadDate(JsonElement root, string name) =>
        Field(root, name) is { ValueKind: not JsonValueKind.Null } e
            ? DateOnly.ParseExact(e.GetString() ?? string.Empty, "yyyy-MM-dd", CultureInfo.InvariantCulture)
            : null;

    private static void WriteInt(Utf8JsonWriter w, string name, int? value)
    {
        if (value is { } v)
        {
            w.WriteNumber(name, v);
        }
        else
        {
            w.WriteNull(name);
        }
    }

    private static void WriteDate(Utf8JsonWriter w, string name, DateOnly? value)
    {
        if (value is { } v)
        {
            w.WriteString(name, v.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }
        else
        {
            w.WriteNull(name);
        }
    }
}
