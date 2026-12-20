using System.Text.Json.Serialization;

namespace PenForLang.Core;

/// <summary>Идентификатор задания занятия (<c>session_tasks.id</c>, ARCHITECTURE.md §3.5).</summary>
/// <param name="Value">Числовое значение.</param>
[JsonConverter(typeof(TaskIdJsonConverter))]
public readonly record struct TaskId(long Value)
{
    /// <inheritdoc />
    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>Сериализация <see cref="TaskId"/> числом.</summary>
public sealed class TaskIdJsonConverter : JsonConverter<TaskId>
{
    /// <inheritdoc />
    public override TaskId Read(ref System.Text.Json.Utf8JsonReader reader, Type typeToConvert, System.Text.Json.JsonSerializerOptions options) =>
        new(reader.GetInt64());

    /// <inheritdoc />
    public override void Write(System.Text.Json.Utf8JsonWriter writer, TaskId value, System.Text.Json.JsonSerializerOptions options) =>
        writer.WriteNumberValue(value.Value);
}
