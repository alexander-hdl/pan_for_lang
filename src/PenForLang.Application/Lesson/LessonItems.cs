using PenForLang.Core;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;

namespace PenForLang.Application.Lesson;

/// <summary>Общие преобразования цели задания в идентификаторы модели знаний (внутреннее).</summary>
internal static class LessonItems
{
    /// <summary>Префикс идентификатора фразы в <c>item_state</c> (<c>phrase/&lt;id&gt;</c>); у <see cref="ItemRef.ToItemId"/> для фраз его нет.</summary>
    public const string PhrasePrefix = "phrase/";

    /// <summary>Идентификатор цели; фраза — <c>phrase/&lt;id&gt;</c>.</summary>
    public static ItemId IdOf(ItemRef target) =>
        target.Kind == ItemKind.Phrase ? new ItemId(PhrasePrefix + target.Value) : target.ToItemId();

    /// <summary>Режим попытки по режиму оценки.</summary>
    public static AttemptMode ModeOf(AttemptEvaluationMode mode) => mode switch
    {
        AttemptEvaluationMode.Trace => AttemptMode.Trace,
        AttemptEvaluationMode.Copy => AttemptMode.Copy,
        AttemptEvaluationMode.Memory => AttemptMode.Memory,
        _ => AttemptMode.Dictation,
    };

    /// <summary>Вид паузы (для статистики) по виду цели.</summary>
    public static PauseKind PauseKindOf(ItemKind kind) => kind switch
    {
        ItemKind.Letter or ItemKind.Capital => PauseKind.Letter,
        ItemKind.Phrase or ItemKind.Text or ItemKind.Sequence => PauseKind.Phrase,
        _ => PauseKind.Word,
    };
}
