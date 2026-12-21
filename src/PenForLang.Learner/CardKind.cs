using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace PenForLang.Learner;

/// <summary>
/// Вид карточки: все 13 видов <c>card_state.card_kind</c> (ARCHITECTURE.md §3.5; METHODOLOGY.md §8.1).
/// Шесть головных имеют свою коробку Leitner, семь пассивных расписания не имеют. Строка хранения — атрибут
/// <see cref="JsonStringEnumMemberNameAttribute"/>; преобразование «вид ↔ строка» — только через <see cref="CardKinds"/>.
/// </summary>
public enum CardKind
{
    /// <summary>Головная: строчная буква.</summary>
    [JsonStringEnumMemberName("write:sound>cursive")]
    WriteSoundCursive,

    /// <summary>Головная: заглавная.</summary>
    [JsonStringEnumMemberName("write:capital")]
    WriteCapital,

    /// <summary>Головная: соединение (семейство JF).</summary>
    [JsonStringEnumMemberName("write:join")]
    WriteJoin,

    /// <summary>Головная: диграф.</summary>
    [JsonStringEnumMemberName("write:sound>digraph")]
    WriteSoundDigraph,

    /// <summary>Головная: написание слова (только у активных слов).</summary>
    [JsonStringEnumMemberName("write:word")]
    WriteWord,

    /// <summary>Головная (v1.3): значение слова, коробки 0–8 (ADR-027).</summary>
    [JsonStringEnumMemberName("recall:meaning>word")]
    RecallMeaningWord,

    /// <summary>Пассивная: печатная → прописная.</summary>
    [JsonStringEnumMemberName("write:print>cursive")]
    WritePrintCursive,

    /// <summary>Пассивная: название буквы → прописная.</summary>
    [JsonStringEnumMemberName("write:name>cursive")]
    WriteNameCursive,

    /// <summary>Пассивная: чтение прописи.</summary>
    [JsonStringEnumMemberName("read:cursive")]
    ReadCursive,

    /// <summary>Пассивная: графема → звук.</summary>
    [JsonStringEnumMemberName("read:grapheme>sound")]
    ReadGraphemeSound,

    /// <summary>Пассивная: чтение печатного слова.</summary>
    [JsonStringEnumMemberName("read:word")]
    ReadWord,

    /// <summary>Пассивная: фраза.</summary>
    [JsonStringEnumMemberName("write:phrase")]
    WritePhrase,

    /// <summary>Пассивная (v1.3): E38, звук слова → картинка.</summary>
    [JsonStringEnumMemberName("listen:word>picture")]
    ListenWordPicture,
}

/// <summary>Единая функция «вид карточки ↔ строка хранения» и признак головной карточки (для <c>Infrastructure</c> и тестов).</summary>
public static class CardKinds
{
    private static readonly (CardKind Kind, string Text, bool Head)[] Table =
    [
        (CardKind.WriteSoundCursive, "write:sound>cursive", true),
        (CardKind.WriteCapital, "write:capital", true),
        (CardKind.WriteJoin, "write:join", true),
        (CardKind.WriteSoundDigraph, "write:sound>digraph", true),
        (CardKind.WriteWord, "write:word", true),
        (CardKind.RecallMeaningWord, "recall:meaning>word", true),
        (CardKind.WritePrintCursive, "write:print>cursive", false),
        (CardKind.WriteNameCursive, "write:name>cursive", false),
        (CardKind.ReadCursive, "read:cursive", false),
        (CardKind.ReadGraphemeSound, "read:grapheme>sound", false),
        (CardKind.ReadWord, "read:word", false),
        (CardKind.WritePhrase, "write:phrase", false),
        (CardKind.ListenWordPicture, "listen:word>picture", false),
    ];

    /// <summary>Головная ли карточка (своя коробка Leitner).</summary>
    public static bool IsHead(this CardKind kind) => Table.First(row => row.Kind == kind).Head;

    /// <summary>Строка хранения (<c>card_state.card_kind</c>, <c>attempts.card_kind</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">Неизвестное значение перечисления.</exception>
    public static string ToStorageString(this CardKind kind) =>
        Table.FirstOrDefault(row => row.Kind == kind).Text ?? throw new ArgumentOutOfRangeException(nameof(kind), kind, null);

    /// <summary>Разбирает строку хранения; <c>false</c>, если строка неизвестна.</summary>
    public static bool TryParse([NotNullWhen(true)] string? text, out CardKind kind)
    {
        foreach (var row in Table)
        {
            if (string.Equals(row.Text, text, StringComparison.Ordinal))
            {
                kind = row.Kind;
                return true;
            }
        }

        kind = default;
        return false;
    }
}
