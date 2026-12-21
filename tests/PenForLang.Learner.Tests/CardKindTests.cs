using System.Text.Json;
using PenForLang.Learner;

namespace PenForLang.Learner.Tests;

/// <summary>Виды карточек: строки хранения ровно как в ARCHITECTURE.md §3.5.</summary>
public class CardKindTests
{
    // Независимая от кода копия таблицы §3.5 (card_state.card_kind и список пассивных заданий): ловит опечатку в самом коде.
    private static readonly Dictionary<CardKind, (string Text, bool Head)> Expected = new()
    {
        [CardKind.WriteSoundCursive] = ("write:sound>cursive", true),
        [CardKind.WriteCapital] = ("write:capital", true),
        [CardKind.WriteJoin] = ("write:join", true),
        [CardKind.WriteSoundDigraph] = ("write:sound>digraph", true),
        [CardKind.WriteWord] = ("write:word", true),
        [CardKind.RecallMeaningWord] = ("recall:meaning>word", true),
        [CardKind.WritePrintCursive] = ("write:print>cursive", false),
        [CardKind.WriteNameCursive] = ("write:name>cursive", false),
        [CardKind.ReadCursive] = ("read:cursive", false),
        [CardKind.ReadGraphemeSound] = ("read:grapheme>sound", false),
        [CardKind.ReadWord] = ("read:word", false),
        [CardKind.WritePhrase] = ("write:phrase", false),
        [CardKind.ListenWordPicture] = ("listen:word>picture", false),
    };

    [Fact]
    public void Table_CoversEveryEnumValue_ExactlyThirteen()
    {
        Assert.Equal(13, Enum.GetValues<CardKind>().Length);
        Assert.Equal(Enum.GetValues<CardKind>().Order(), Expected.Keys.Order());
    }

    [Fact]
    public void StorageString_MatchesArchitectureForEveryKind()
    {
        foreach (CardKind kind in Enum.GetValues<CardKind>())
        {
            Assert.Equal(Expected[kind].Text, kind.ToStorageString());
        }
    }

    [Fact]
    public void IsHead_SixHeadKindsOnly()
    {
        foreach (CardKind kind in Enum.GetValues<CardKind>())
        {
            Assert.Equal(Expected[kind].Head, kind.IsHead());
        }

        Assert.Equal(6, Enum.GetValues<CardKind>().Count(k => k.IsHead()));
    }

    [Fact]
    public void ParseAndJson_RoundTripForEveryKind_AndUseTheSameString()
    {
        foreach (CardKind kind in Enum.GetValues<CardKind>())
        {
            string text = kind.ToStorageString();
            Assert.True(CardKinds.TryParse(text, out CardKind parsed));
            Assert.Equal(kind, parsed);

            string json = JsonSerializer.Serialize(kind, LearnerJsonContext.Default.CardKind);
            // JSON экранирует «>» как \u003E — это тот же текст; сравниваем значение, а не запись.
            Assert.Equal(text, JsonDocument.Parse(json).RootElement.GetString());
            Assert.Equal(kind, JsonSerializer.Deserialize(json, LearnerJsonContext.Default.CardKind));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("write:word ")]
    [InlineData("WriteWord")]
    [InlineData(null)]
    public void TryParse_RejectsUnknownStrings(string? text) => Assert.False(CardKinds.TryParse(text, out _));
}
