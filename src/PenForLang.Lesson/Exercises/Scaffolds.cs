namespace PenForLang.Lesson.Exercises;

/// <summary>Опоры письма (ARCHITECTURE.md §5.2, <c>ScaffoldSpec</c>).</summary>
[Flags]
public enum ScaffoldKind
{
    /// <summary>Без опор.</summary>
    None = 0,

    /// <summary>Линейки (x-height в мм по номинальной неделе, число строк).</summary>
    Guides = 1,

    /// <summary>Точка старта.</summary>
    StartDot = 2,

    /// <summary>Стрелки.</summary>
    Arrows = 4,

    /// <summary>Эталон над строкой.</summary>
    ModelAbove = 8,

    /// <summary>Эталон под пером.</summary>
    ModelUnderPen = 16,

    /// <summary>Коридор.</summary>
    Corridor = 32,

    /// <summary>Полоска a–z (E33).</summary>
    AlphabetStrip = 64,
}

/// <summary>Набор опор, показываемых вместе со стимулом.</summary>
/// <param name="Kinds">Включённые опоры.</param>
/// <param name="Lines">Число строк письма.</param>
public sealed record ScaffoldSpec(ScaffoldKind Kinds, int Lines = 1)
{
    /// <summary>Только линейки.</summary>
    public static ScaffoldSpec Guides { get; } = new(ScaffoldKind.Guides);
}
