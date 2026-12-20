using System.Globalization;
using PenForLang.Platform.Windows;

namespace PenForLang.App.Wpf;

/// <summary>
/// Параметры командной строки (V0.5, режим разработки и проверки на железе).
/// <list type="bullet">
/// <item><c>--source win32|wpf-stylus|wpf-pointer|mouse</c> (V0.5b) — источник пера; ПО УМОЛЧАНИЮ <c>wpf-pointer</c> (временное решение
/// до результатов диагностики на железе). Последний из флагов выбора источника побеждает.</item>
/// <item><c>--mouse</c> — синоним <c>--source mouse</c>: мышь как перо (<c>MousePenSource</c>).</item>
/// <item><c>--wpf-stylus</c> — синоним <c>--source wpf-stylus</c>: <c>WpfStylusPenSource</c> в стеке WISP
/// (<c>DisableStylusAndTouchSupport=false</c>).</item>
/// <item><c>--wpf-pointer</c> — синоним <c>--source wpf-pointer</c>: <c>WpfStylusPenSource</c> в pointer-стеке WPF
/// (<c>EnablePointerSupport=true</c>).</item>
/// <item><c>--win32</c> — синоним <c>--source win32</c>: прежний <c>Win32PointerPenSource</c> (WM_POINTER в хуке окна, стилус WPF отключён, ADR-003).</item>
/// <item><c>--pen-hook hwnd|filter|subclass|getmessage</c> (V0.5c) — на каком уровне Win32/мышиные источники перехватывают сообщения окна
/// (по умолчанию <c>hwnd</c> = <c>HwndSource.AddHook</c>; остальные — раньше: очередь потока, сабкласс, <c>WH_GETMESSAGE</c>).</item>
/// <item><c>--mip on|off</c> (V0.5c) — после создания окна принудительно вызвать <c>EnableMouseInPointer</c> (диагностика).</item>
/// <item><c>--windowed</c> — не разворачивать окно на весь монитор пера и не ставить поверх остальных (удобно при отладке).</item>
/// <item><c>--monitor &lt;N&gt;</c> — принудительно открыть окно на мониторе номер N (нумерация и имена — в панели и отчёте).</item>
/// <item><c>--exit-after &lt;секунды&gt;</c> — закрыть окно само через указанное время (для проверок и защиты от «застрявшего» киоска).</item>
/// <item><c>--report-dir &lt;папка&gt;</c> — писать отчёт сюда вместо рабочего стола.</item>
/// <item><c>--dev</c> / <c>--no-dev</c> (V0.6) — режим разработчика: penlog каждой попытки пишется в dev-папку (только взрослый, ребёнку в этом
/// режиме не писать) и показывается dev-оверлей. По умолчанию ВЫКЛЮЧЕН; запускатели протокола железа указывают <c>--dev</c> явно.</item>
/// <item><c>--pressure-width</c> (V0.6) — только для разработчика: ширина линии зависит от давления (по умолчанию выключено: методика не даёт
/// видимой обратной связи по давлению; клавиша P переключает на лету).</item>
/// <item><c>--penlog-dir &lt;папка&gt;</c> (V0.6) — писать penlog сюда вместо <c>%LOCALAPPDATA%\PenForLang\dev\penlogs</c>.</item>
/// <item><c>--content-dir &lt;папка&gt;</c> (V0.6) — корень контента (в нём <c>styles/zaner-bloser</c>) вместо найденного рядом с программой.</item>
/// <item><c>--sandbox</c> (V0.8) — открыть «урок-песочницу» V0.6 (режим протокола железа и отчёта V0.5/V0.6) вместо фиксированного сценария урока.</item>
/// <item><c>--lang ru|en</c> (V0.8) — язык интерфейса урока при запуске (переключается кнопкой в полосе).</item>
/// <item><c>--letter a|i|t</c> (V0.8) — буква урока при запуске.</item>
/// <item><c>--xheight-mm &lt;мм&gt;</c> (V0.6) — x-height линейки прописи в миллиметрах (по умолчанию 15).</item>
/// <item><c>--latency</c> (V0.6) — сразу открыть режим замера задержки «перо → пиксель» (клавиша L переключает его).</item>
/// </list>
/// </summary>
/// <param name="UseMouse">Мышь как перо (<c>Source == Mouse</c>).</param>
/// <param name="KeepWpfStylus">Не отключать стилус WPF (источники <c>wpf-stylus</c> и <c>wpf-pointer</c>).</param>
/// <param name="WpfPointer">Стилус WPF на WM_POINTER (<c>EnablePointerSupport</c>; источник <c>wpf-pointer</c>).</param>
/// <param name="Windowed">Оконный режим вместо полноэкранного.</param>
/// <param name="ExitAfter">Автозакрытие через интервал.</param>
/// <param name="MonitorIndex">Номер монитора (с 1), на котором открыть окно.</param>
/// <param name="ReportDirectory">Папка отчёта; <c>null</c> — рабочий стол.</param>
/// <param name="UnknownArguments">Нераспознанные аргументы (показываются в панели).</param>
/// <param name="Dev">Режим разработчика: запись penlog и dev-оверлей (по умолчанию выключен).</param>
/// <param name="PenLogDirectory">Папка penlog; <c>null</c> — dev-папка по умолчанию.</param>
/// <param name="ContentDirectory">Корень контента; <c>null</c> — найти рядом с программой.</param>
/// <param name="StartInLatencyMode">Открыть режим замера задержки.</param>
/// <param name="XHeightMm">x-height линейки, мм.</param>
/// <param name="PressureWidth">Ширина линии от давления (только разработчик).</param>
/// <param name="Sandbox">Открыть песочницу V0.6 вместо сценария урока.</param>
/// <param name="Language">Язык интерфейса урока (<c>ru</c>, <c>en</c>).</param>
/// <param name="Letter">Буква урока (a, i, t).</param>
/// <param name="Source">Выбранный источник пера.</param>
/// <param name="PenHook">Уровень перехвата сообщений для хуковых источников (V0.5c, <c>--pen-hook hwnd|filter|subclass|getmessage</c>).</param>
/// <param name="MouseInPointer">Принудительно включить/выключить <c>EnableMouseInPointer</c> после создания окна (V0.5c, <c>--mip on|off</c>); <c>null</c> — не трогать.</param>
public sealed record AppOptions(
    bool UseMouse,
    bool KeepWpfStylus,
    bool WpfPointer,
    bool Windowed,
    TimeSpan? ExitAfter,
    int? MonitorIndex,
    string? ReportDirectory,
    IReadOnlyList<string> UnknownArguments,
    bool Dev = false,
    string? PenLogDirectory = null,
    string? ContentDirectory = null,
    bool StartInLatencyMode = false,
    double XHeightMm = SandboxLayout.DefaultXHeightMm,
    bool PressureWidth = false,
    bool Sandbox = false,
    string Language = "ru",
    string Letter = "a",
    PenSourceMode Source = PenSourceMode.WpfPointer,
    PenHookLevel PenHook = PenHookLevel.HwndHook,
    bool? MouseInPointer = null)
{
    /// <summary>Имя переключателя WPF, отключающего WISP/стилус (ARCHITECTURE.md §7.1).</summary>
    public const string DisableStylusSwitch = "Switch.System.Windows.Input.Stylus.DisableStylusAndTouchSupport";

    /// <summary>Имя переключателя WPF, включающего стилус на WM_POINTER.</summary>
    public const string EnablePointerSupportSwitch = "Switch.System.Windows.Input.Stylus.EnablePointerSupport";

    /// <summary>Разбирает аргументы; неизвестные собираются в <see cref="UnknownArguments"/>, исключений нет.</summary>
    public static AppOptions Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        PenSourceMode source = PenSourceMode.WpfPointer;
        bool windowed = false;
        TimeSpan? exitAfter = null;
        int? monitor = null;
        string? reportDir = null;
        bool dev = false;
        bool pressureWidth = false;
        string? penLogDir = null;
        string? contentDir = null;
        bool latency = false;
        double xHeightMm = SandboxLayout.DefaultXHeightMm;
        bool sandbox = false;
        string language = "ru";
        string letter = "a";
        PenHookLevel penHook = PenHookLevel.HwndHook;
        bool? mip = null;
        var unknown = new List<string>();

        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            switch (arg.ToLowerInvariant())
            {
                case "--mouse":
                    source = PenSourceMode.Mouse;
                    break;
                case "--wpf-stylus":
                    source = PenSourceMode.WpfStylus;
                    break;
                case "--wpf-pointer":
                    source = PenSourceMode.WpfPointer;
                    break;
                case "--win32":
                    source = PenSourceMode.Win32;
                    break;
                case "--source":
                    if (i + 1 < args.Count && TryParseSource(args[i + 1], out PenSourceMode parsed))
                    {
                        source = parsed;
                        i++;
                    }
                    else
                    {
                        unknown.Add(arg);
                    }

                    break;
                case "--pen-hook":
                    if (i + 1 < args.Count && PenHookLevels.TryParse(args[i + 1], out PenHookLevel parsedHook))
                    {
                        penHook = parsedHook;
                        i++;
                    }
                    else
                    {
                        unknown.Add(arg);
                    }

                    break;
                case "--mip":
                    if (i + 1 < args.Count && args[i + 1].ToLowerInvariant() is "on" or "off")
                    {
                        mip = args[i + 1].Equals("on", StringComparison.OrdinalIgnoreCase);
                        i++;
                    }
                    else
                    {
                        unknown.Add(arg);
                    }

                    break;
                case "--windowed":
                    windowed = true;
                    break;
                case "--exit-after":
                    if (i + 1 < args.Count
                        && double.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds)
                        && seconds > 0
                        && double.IsFinite(seconds))
                    {
                        exitAfter = TimeSpan.FromSeconds(seconds);
                        i++;
                    }
                    else
                    {
                        unknown.Add(arg);
                    }

                    break;
                case "--monitor":
                    if (i + 1 < args.Count
                        && int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)
                        && index >= 1)
                    {
                        monitor = index;
                        i++;
                    }
                    else
                    {
                        unknown.Add(arg);
                    }

                    break;
                case "--report-dir":
                    if (i + 1 < args.Count && !string.IsNullOrWhiteSpace(args[i + 1]))
                    {
                        reportDir = args[i + 1];
                        i++;
                    }
                    else
                    {
                        unknown.Add(arg);
                    }

                    break;
                case "--dev":
                    dev = true;
                    break;
                case "--no-dev":
                    dev = false;
                    break;
                case "--pressure-width":
                    pressureWidth = true;
                    break;
                case "--latency":
                    latency = true;
                    break;
                case "--sandbox":
                    sandbox = true;
                    break;
                case "--lang":
                    if (i + 1 < args.Count && args[i + 1].ToLowerInvariant() is "ru" or "en")
                    {
                        language = args[i + 1].ToLowerInvariant();
                        i++;
                    }
                    else
                    {
                        unknown.Add(arg);
                    }

                    break;
                case "--letter":
                    if (i + 1 < args.Count && args[i + 1].ToLowerInvariant() is "a" or "i" or "t")
                    {
                        letter = args[i + 1].ToLowerInvariant();
                        i++;
                    }
                    else
                    {
                        unknown.Add(arg);
                    }

                    break;
                case "--xheight-mm":
                    if (i + 1 < args.Count
                        && double.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out double xh)
                        && double.IsFinite(xh)
                        && xh is >= 3 and <= 40)
                    {
                        xHeightMm = xh;
                        i++;
                    }
                    else
                    {
                        unknown.Add(arg);
                    }

                    break;
                case "--penlog-dir":
                    if (i + 1 < args.Count && !string.IsNullOrWhiteSpace(args[i + 1]))
                    {
                        penLogDir = args[i + 1];
                        i++;
                    }
                    else
                    {
                        unknown.Add(arg);
                    }

                    break;
                case "--content-dir":
                    if (i + 1 < args.Count && !string.IsNullOrWhiteSpace(args[i + 1]))
                    {
                        contentDir = args[i + 1];
                        i++;
                    }
                    else
                    {
                        unknown.Add(arg);
                    }

                    break;
                default:
                    unknown.Add(arg);
                    break;
            }
        }

        return new AppOptions(
            source == PenSourceMode.Mouse,
            source is PenSourceMode.WpfStylus or PenSourceMode.WpfPointer,
            source == PenSourceMode.WpfPointer,
            windowed, exitAfter, monitor, reportDir, unknown, dev, penLogDir, contentDir, latency, xHeightMm, pressureWidth, sandbox, language, letter, source, penHook, mip);
    }

    /// <summary>Разбирает значение <c>--source</c> (<c>win32</c>, <c>wpf-stylus</c>, <c>wpf-pointer</c>, <c>mouse</c>).</summary>
    public static bool TryParseSource(string? value, out PenSourceMode mode)
    {
        switch (value?.ToLowerInvariant())
        {
            case "win32":
                mode = PenSourceMode.Win32;
                return true;
            case "wpf-stylus":
                mode = PenSourceMode.WpfStylus;
                return true;
            case "wpf-pointer":
                mode = PenSourceMode.WpfPointer;
                return true;
            case "mouse":
                mode = PenSourceMode.Mouse;
                return true;
            default:
                mode = PenSourceMode.WpfPointer;
                return false;
        }
    }
}

/// <summary>Источник пера, выбираемый флагом <c>--source</c>.</summary>
public enum PenSourceMode
{
    /// <summary><c>Win32PointerPenSource</c>: WM_POINTER в хуке окна, стилус WPF отключён (ADR-003).</summary>
    Win32,

    /// <summary><c>WpfStylusPenSource</c> в стеке WISP.</summary>
    WpfStylus,

    /// <summary><c>WpfStylusPenSource</c> в pointer-стеке WPF.</summary>
    WpfPointer,

    /// <summary>Мышь как перо.</summary>
    Mouse,
}
