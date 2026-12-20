namespace PenForLang.Learner;

/// <summary>
/// Вид карточки (METHODOLOGY.md §8.1; ARCHITECTURE.md §3.5, <c>card_state.card_kind</c>).
/// Головные карточки имеют свою коробку Leitner; пассивные задания расписания не имеют.
/// </summary>
public enum CardKind
{
    /// <summary>Головная: <c>write:sound&gt;cursive</c> — строчная буква.</summary>
    WriteSoundCursive,

    /// <summary>Головная: <c>write:capital</c> — заглавная.</summary>
    WriteCapital,

    /// <summary>Головная: <c>write:join</c> — соединение (семейство JF).</summary>
    WriteJoin,

    /// <summary>Головная: <c>write:sound&gt;digraph</c> — диграф.</summary>
    WriteSoundDigraph,

    /// <summary>Головная: <c>write:word</c> — написание слова (только у активных слов).</summary>
    WriteWord,

    /// <summary>Головная (v1.3): <c>recall:meaning&gt;word</c> — значение слова, коробки 0–8 (ADR-027).</summary>
    RecallMeaningWord,

    /// <summary>Пассивное (v1.3): <c>listen:word&gt;picture</c> — E38, без своей коробки; исход пишется в журнал.</summary>
    ListenWordPicture,
}
