namespace PenForLang.Learner;

/// <summary>
/// Единственный источник истины о кодах упражнений, которые меняют правила модели знаний: показ образца (E01) и «копийные» упражнения
/// (E02, E03, E37), где образец виден и зачисляется только исполнение (ARCHITECTURE.md §3.6 <c>implicitCredit.copyAxes</c>; М §8.1).
/// Остальные слои (<c>Lesson</c>, <c>Application</c>) делегируют сюда, а не дублируют список.
/// </summary>
public static class ExerciseCodes
{
    /// <summary>Код упражнения «показ образца» (демонстрация буквы).</summary>
    public const string Demo = "E01";

    /// <summary>«Копийные» упражнения: обводка и копия с моделью (E02, E03) и копия слова в знакомстве (E37).</summary>
    public static IReadOnlyList<string> CopyOnly { get; } = ["E02", "E03", "E37"];

    /// <summary>Упражнение зачисляет только исполнение: выбор подсказан образцом.</summary>
    public static bool IsCopyOnly(string exerciseCode)
    {
        ArgumentNullException.ThrowIfNull(exerciseCode);
        return exerciseCode is "E02" or "E03" or "E37";
    }

    /// <summary>Упражнение — показ образца: после него у элемента <c>DemoShown</c>.</summary>
    public static bool IsDemo(string exerciseCode)
    {
        ArgumentNullException.ThrowIfNull(exerciseCode);
        return exerciseCode == Demo;
    }
}
