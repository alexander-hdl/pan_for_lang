using System.Windows;
using System.Windows.Interop;
using PenForLang.Core;
using PenForLang.Ink;
using PenForLang.Platform.Windows;
using PenForLang.Wpf.Controls;

namespace PenForLang.App.Wpf;

/// <summary>Создание источника пера по <see cref="AppOptions.Source"/> (флаг <c>--source</c>, V0.5b).</summary>
internal static class PenSourceFactory
{
    /// <summary>Вид источника для заглушки описания устройства до старта.</summary>
    public static PenSourceKind KindFor(PenSourceMode mode) => mode switch
    {
        PenSourceMode.Win32 => PenSourceKind.Win32Pointer,
        PenSourceMode.Mouse => PenSourceKind.Mouse,
        _ => PenSourceKind.WpfStylus,
    };

    /// <summary>Создаёт источник; хуковые (Win32, мышь) сразу подключаются к окну.</summary>
    /// <param name="mode">Режим.</param>
    /// <param name="clock">Монотонные часы.</param>
    /// <param name="window">Окно (корень событий стилуса WPF).</param>
    /// <param name="hwndSource">Источник HWND окна.</param>
    public static IPenInputSource Create(PenSourceMode mode, IMonotonicClock clock, Window window, HwndSource hwndSource)
    {
        switch (mode)
        {
            case PenSourceMode.Mouse:
                var mouse = new MousePenSource(clock);
                mouse.Attach(hwndSource);
                return mouse;
            case PenSourceMode.Win32:
                var win32 = new Win32PointerPenSource(clock);
                win32.Attach(hwndSource);
                return win32;
            default:
                return new WpfStylusPenSource(window, clock);
        }
    }
}

/// <summary>Подсказки по вводу пера (V0.5b): чистые функции.</summary>
internal static class PenHints
{
    /// <summary>Текст подсказки, когда перо приходит как мышь.</summary>
    public const string PenAsMouseText = "Перо приходит как мышь: проверьте Windows Ink в драйвере";

    /// <summary>
    /// Устройство-перо есть, но ни одной точки пера не пришло, а мышиные нажатия пришли: драйвер отдаёт перо как мышь.
    /// Если WPF видел события стилуса (<paramref name="wpfStylusEvents"/> &gt; 0), перо до окна доходит как перо, а точек нет по другой причине — подсказка ложная.
    /// В режиме мыши (разработка) подсказка не нужна.
    /// </summary>
    public static bool PenArrivesAsMouse(bool penDevicePresent, bool sourceIsMouse, long penContactSamples, long mouseDowns, long wpfStylusEvents) =>
        penDevicePresent && !sourceIsMouse && penContactSamples == 0 && mouseDowns > 0 && wpfStylusEvents == 0;
}
