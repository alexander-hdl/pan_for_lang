namespace PenForLang.Lesson.Exercises;

/// <summary>Запрос на ввод пером (<c>Ink</c>): цель, политика завершения, сигналы, многострочность (ARCHITECTURE.md §5.2, §4.1).</summary>
/// <param name="Target">Что пишем.</param>
/// <param name="Scaffold">Опоры на время письма.</param>
/// <param name="Completion">Политика завершения.</param>
/// <param name="SignalsEnabled">Живые сигналы включены (только L4–L2).</param>
/// <param name="Multiline">Многострочное письмо (фразы).</param>
public sealed record InkCaptureSpec(ItemRef Target, ScaffoldSpec Scaffold, CompletionPolicy Completion, bool SignalsEnabled, bool Multiline);
