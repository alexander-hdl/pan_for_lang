using System.Runtime.InteropServices;

namespace PenForLang.Platform.Windows;

/// <summary>
/// <c>EnableMouseInPointer</c> / <c>IsMouseInPointerEnabled</c> (V0.5c): гипотеза диагностики «что-то в процессе переключило режим
/// мыши-как-указателя». Переключатель действует на весь процесс.
/// </summary>
public static partial class MouseInPointerMode
{
    /// <summary>Включена ли доставка мыши как WM_POINTER в этом процессе.</summary>
    public static bool IsEnabled() => IsMouseInPointerEnabled();

    /// <summary>Включает/выключает; <c>false</c>, если ОС отказала.</summary>
    public static bool TrySet(bool enable) => EnableMouseInPointer(enable);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsMouseInPointerEnabled();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnableMouseInPointer([MarshalAs(UnmanagedType.Bool)] bool enable);
}
