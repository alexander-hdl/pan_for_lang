using System.Text.Json;
using PenForLang.Core;

namespace PenForLang.Core.Tests;

/// <summary>Типы ID и условия эксперимента, добавленные в T0.9a: JSON-представление (R7).</summary>
public class ContractIdsJsonTests
{
    private static readonly JsonSerializerOptions Options = new() { Converters = { new StyleIdJsonConverter() } };

    [Fact]
    public void ItemId_RoundTripsAsString()
    {
        string json = JsonSerializer.Serialize(new ItemId("word/cat"), Options);
        Assert.Equal("\"word/cat\"", json);
        Assert.Equal(new ItemId("word/cat"), JsonSerializer.Deserialize<ItemId>(json, Options));
    }

    [Fact]
    public void TaskId_RoundTripsAsNumber()
    {
        string json = JsonSerializer.Serialize(new TaskId(42), Options);
        Assert.Equal("42", json);
        Assert.Equal(new TaskId(42), JsonSerializer.Deserialize<TaskId>(json, Options));
    }

    [Fact]
    public void StyleId_RoundTripsIncludingDefault()
    {
        var style = new StyleId("zaner-bloser");
        Assert.Equal(style, JsonSerializer.Deserialize<StyleId>(JsonSerializer.Serialize(style, Options), Options));
        Assert.True(JsonSerializer.Deserialize<StyleId>(JsonSerializer.Serialize(default(StyleId), Options), Options).IsDefault);
    }

    [Fact]
    public void ItemId_DefaultCannotBeWritten_AndEmptyCannotBeRead()
    {
        // Симметрия: то, что нельзя прочитать, нельзя и записать.
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(default(ItemId), Options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ItemId>("\"\"", Options));
    }

    [Fact]
    public void Confidence_HasArchitectureValues() =>
        Assert.Equal(["High", "Medium", "Low"], Enum.GetNames<Confidence>());

    [Fact]
    public void ItemId_RejectsEmpty() => Assert.Throws<ArgumentException>(() => new ItemId(" "));

    [Fact]
    public void ExperimentConditions_NoneIsEmpty()
    {
        Assert.Empty(ExperimentConditions.None.Ids);
        Assert.Empty(ExperimentConditions.None.Overrides);
    }
}
