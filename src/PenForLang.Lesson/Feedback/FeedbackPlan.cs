using System.Collections.Immutable;
using PenForLang.Lesson.Exercises;

namespace PenForLang.Lesson.Feedback;

/// <summary>Где подсвечивать на экране.</summary>
public enum HighlightSurface
{
    /// <summary>На эталоне.</summary>
    Model,

    /// <summary>На рукописи ребёнка (только чернила этой сессии).</summary>
    Ink,
}

/// <summary>Подсвеченный участок: буква или соединение эталона (ARCHITECTURE.md §4.1: «подсветка на эталоне и рукописи»).</summary>
/// <param name="Surface">Где подсвечивать.</param>
/// <param name="LetterIndex">Индекс буквы; <c>null</c>, если подсвечивается соединение.</param>
/// <param name="JoinIndex">Индекс соединения; <c>null</c>, если подсвечивается буква.</param>
public sealed record FeedbackHighlight(HighlightSurface Surface, int? LetterIndex, int? JoinIndex);

/// <summary>Одна подсказка: только ключ фразы (в домене нет пользовательских строк, R8).</summary>
/// <param name="PhraseKey">Ключ фразы в <c>locales</c>.</param>
/// <param name="ErrorCode">Код ошибки, к которой относится подсказка (<c>L1</c>, <c>P2</c>…); <c>null</c> — общая.</param>
public sealed record FeedbackHint(string PhraseKey, string? ErrorCode);

/// <summary>
/// Что показать как правильный ответ при <see cref="FeedbackPolicyKind.RevealAnswer"/> (v1.3): слово и его звук;
/// у E38 — ещё правильная картинка и перевод (METHODOLOGY.md §14.4). Это ответ, а не подсказка.
/// </summary>
/// <param name="ShowWord">Показать слово.</param>
/// <param name="PlaySound">Проиграть звук слова.</param>
/// <param name="ShowPicture">Показать правильную картинку (E38).</param>
/// <param name="ShowTranslation">Показать перевод (E38).</param>
public sealed record RevealAnswerPlan(bool ShowWord, bool PlaySound, bool ShowPicture, bool ShowTranslation);

/// <summary>
/// План обратной связи по попытке (ARCHITECTURE.md §4.1): одна подсказка, подсветка на эталоне и рукописи, похвала, <c>FollowUps</c>.
/// Строит <c>FeedbackPlanner</c> (T1.30); здесь только контракт.
/// </summary>
/// <param name="Policy">Применённая политика.</param>
/// <param name="Hint">Единственная подсказка; <c>null</c> — подсказки нет.</param>
/// <param name="Highlights">Подсветка.</param>
/// <param name="PraiseKey">Ключ фразы похвалы; <c>null</c> — без похвалы.</param>
/// <param name="Reveal">Показ ответа (только для <see cref="FeedbackPolicyKind.RevealAnswer"/>); иначе <c>null</c>.</param>
/// <param name="FollowUps">Просьбы к планировщику.</param>
public sealed record FeedbackPlan(
    FeedbackPolicyKind Policy,
    FeedbackHint? Hint,
    ImmutableArray<FeedbackHighlight> Highlights,
    string? PraiseKey,
    RevealAnswerPlan? Reveal,
    ImmutableArray<FollowUpAction> FollowUps);

/// <summary>Вид живой подсказки во время письма (ARCHITECTURE.md §4.1: «точка старта, стрелка, тихий звук»).</summary>
public enum LiveCueKind
{
    /// <summary>Показать точку старта.</summary>
    StartDot,

    /// <summary>Показать стрелку.</summary>
    Arrow,

    /// <summary>Тихий звук.</summary>
    SoftSound,
}

/// <summary>Живая подсказка (не прерывает попытку; только L4–L2).</summary>
/// <param name="Kind">Вид.</param>
/// <param name="ErrorCode">Сигнал, вызвавший подсказку (<c>P1</c>, <c>P2</c>).</param>
public sealed record LiveCue(LiveCueKind Kind, string ErrorCode);
