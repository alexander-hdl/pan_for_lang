namespace PenForLang.App.Wpf.StylusTests;

/// <summary>
/// Выбор стека ввода для проверок перьевого пути: чистая логика без окон и без синтетического пера.
/// Значение <c>PFL_STYLUS_STACK</c> (регистр не важен): <c>wisp</c> — WISP; любое другое или пустое — pointer (по умолчанию).
/// </summary>
public static class StylusStackSelector
{
    /// <summary>Имя переменной окружения, которой выбирают стек.</summary>
    public const string EnvironmentVariableName = "PFL_STYLUS_STACK";

    /// <summary>Истина, если значение переменной задаёт стек WISP.</summary>
    /// <param name="value">Значение переменной окружения; <c>null</c> допустим.</param>
    public static bool IsWisp(string? value) =>
        string.Equals(value, "wisp", StringComparison.OrdinalIgnoreCase);

    /// <summary>Имя источника ввода WPF для выбранного стека.</summary>
    /// <param name="wisp">Истина — WISP, ложь — pointer.</param>
    public static string SourceFor(bool wisp) => wisp ? "wpf-stylus" : "wpf-pointer";
}
