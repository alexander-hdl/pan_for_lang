using PenForLang.Learner;

namespace PenForLang.Lesson.Exercises;

/// <summary>
/// Таблица «упражнение × вид цели → карточка, которую упражнение зачитывает» (ARCHITECTURE.md §5.5, §4.1) и режим оценки упражнения.
/// Чистые функции без состояния: по ним сервис строит факты попытки.
/// </summary>
public static class ExerciseCards
{
    /// <summary>
    /// Карточка, которую зачитывает упражнение для цели; <c>null</c> — сочетание не зачитывается (E01, E04 без карточки слова и т. п.).
    /// Буква → <see cref="CardKind.WriteSoundCursive"/> (E01–E04, E07); заглавная и пара в упражнениях строчной ветки — по виду цели.
    /// </summary>
    public static CardKind? CardOf(string exerciseCode, ItemKind target)
    {
        ArgumentNullException.ThrowIfNull(exerciseCode);
        return (exerciseCode, target) switch
        {
            ("E01" or "E02" or "E03" or "E04" or "E07", ItemKind.Letter) => CardKind.WriteSoundCursive,
            ("E01" or "E02" or "E03" or "E04" or "E07", ItemKind.Capital) => CardKind.WriteCapital,
            ("E01" or "E02" or "E03" or "E04", ItemKind.Pair) => CardKind.WriteJoin,
            ("E03" or "E15" or "E16" or "E37", ItemKind.Word) => CardKind.WriteWord,
            ("E39", ItemKind.Word) => CardKind.RecallMeaningWord,
            ("E14", ItemKind.Word) => CardKind.ReadWord,
            ("E21", ItemKind.Phrase) => CardKind.WritePhrase,
            _ => null,
        };
    }

    /// <summary>
    /// Упражнение оценивает только ось исполнения (выбор не кредитуется): обводка и копия с моделью (E02, E03) и знакомство
    /// со словом (E37) — выбор подсказан эталоном.
    /// </summary>
    public static bool ExecutionOnly(string exerciseCode)
    {
        ArgumentNullException.ThrowIfNull(exerciseCode);
        return exerciseCode is "E02" or "E03" or "E37";
    }

    /// <summary>Режим оценки письма упражнения.</summary>
    /// <exception cref="ArgumentException">У упражнения нет оцениваемого письма (E01, E14) или код неизвестен.</exception>
    public static AttemptEvaluationMode ModeOf(string exerciseCode)
    {
        ArgumentNullException.ThrowIfNull(exerciseCode);
        return exerciseCode switch
        {
            "E02" => AttemptEvaluationMode.Trace,
            "E03" or "E15" or "E21" or "E37" => AttemptEvaluationMode.Copy,
            "E04" => AttemptEvaluationMode.Memory,
            "E07" or "E16" or "E39" => AttemptEvaluationMode.Dictation,
            _ => throw new ArgumentException($"Exercise '{exerciseCode}' has no evaluated writing mode.", nameof(exerciseCode)),
        };
    }
}
