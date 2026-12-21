using System.Text.Json.Serialization;

namespace PenForLang.Core;

/// <summary>
/// Идентификатор элемента модели знаний: <c>letter/zaner-bloser/a</c>, <c>capital/zaner-bloser/A</c>,
/// <c>join/zaner-bloser/JF4</c>, <c>digraph/sh</c>, <c>word/cat</c> (ARCHITECTURE.md §3.5, <c>item_state.item_id</c>).
/// Формат содержимого определяют T1.x; здесь проверяется только, что значение непустое.
/// </summary>
[JsonConverter(typeof(ItemIdJsonConverter))]
public readonly record struct ItemId
{
    private readonly string? _value;

    /// <summary>Создаёт идентификатор.</summary>
    /// <exception cref="ArgumentException">Значение пусто.</exception>
    public ItemId(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        _value = value;
    }

    /// <summary>Текст идентификатора; для <c>default</c> — пустая строка.</summary>
    public string Value => _value ?? string.Empty;

    /// <inheritdoc />
    public override string ToString() => Value;
}

/// <summary>Сериализация <see cref="ItemId"/> строкой. Запись <c>default</c> и чтение пустой строки бросают <see cref="System.Text.Json.JsonException"/> — симметрично.</summary>
public sealed class ItemIdJsonConverter : JsonConverter<ItemId>
{
    /// <inheritdoc />
    public override ItemId Read(ref System.Text.Json.Utf8JsonReader reader, Type typeToConvert, System.Text.Json.JsonSerializerOptions options)
    {
        string? text = reader.GetString();
        return string.IsNullOrWhiteSpace(text)
            ? throw new System.Text.Json.JsonException("ItemId must be a non-empty string.")
            : new ItemId(text);
    }

    /// <inheritdoc />
    public override void Write(System.Text.Json.Utf8JsonWriter writer, ItemId value, System.Text.Json.JsonSerializerOptions options)
    {
        if (value.Value.Length == 0)
        {
            throw new System.Text.Json.JsonException("default(ItemId) cannot be serialized: it would not read back.");
        }

        writer.WriteStringValue(value.Value);
    }
}
