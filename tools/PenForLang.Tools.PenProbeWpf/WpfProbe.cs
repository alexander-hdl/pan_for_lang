using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using PenForLang.Platform.Windows;
using PenForLang.Tools.PenProbe;

namespace PenForLang.Tools.PenProbeWpf;

/// <summary>
/// Окно WPF и перехват сообщений на нескольких уровнях сразу (от раннего к позднему):
/// L0 WH_GETMESSAGE (очередь, до WPF) → L0b WH_CALLWNDPROC (отправленные сообщения) → L1 ComponentDispatcher.ThreadFilterMessage →
/// L1b ThreadPreprocessMessage → L2 сабкласс окна (SetWindowLongPtr, сразу после создания HWND) → L3 HwndSource.AddHook.
/// </summary>
internal sealed unsafe class WpfProbe
{
    private readonly WpfProbeOptions _options;
    private readonly CultureInfo _inv = CultureInfo.InvariantCulture;
    private readonly StringBuilder _timeline = new();
    private readonly Dictionary<nint, string> _classes = [];
    private readonly Dictionary<nint, nint> _oldProcs = [];
    private readonly LevelCounters _getMsg = new("L0  WH_GETMESSAGE (queue, before WPF dispatcher; any window of the thread)");
    private readonly LevelCounters _callWnd = new("L0b WH_CALLWNDPROC (sent messages, any window of the thread)");
    private readonly LevelCounters _filter = new("L1  ComponentDispatcher.ThreadFilterMessage (any window)");
    private readonly LevelCounters _preprocess = new("L1b ComponentDispatcher.ThreadPreprocessMessage (not handled by filter)");
    private readonly LevelCounters _subclass = new("L2  window subclass (SetWindowLongPtr, all thread windows)");
    private readonly LevelCounters _hook = new("L3  HwndSource.AddHook (main window; what Win32PointerPenSource sees)");
    private readonly HookProc _getMsgProc;
    private readonly HookProc _callWndProc;
    private readonly SubclassProc _subclassProc;
    private readonly EnumProc _enumProc;
    private readonly EnumPropProc _propProc;
    private readonly List<string> _enumResult = [];
    private readonly List<string> _propResult = [];
    private readonly Dictionary<string, long> _wpfEvents = [];
    private Window? _window;
    private HwndSource? _hwndSource;
    private nint _mainHwnd;
    private DateTime _deadline;
    private TextBlock? _text;
    private Canvas? _canvas;
    private MonitorRect? _bounds;
    private string _monitorInfo = string.Empty;
    private long _startQpc;
    private long _freq;

    public WpfProbe(WpfProbeOptions options)
    {
        _options = options;
        _getMsgProc = OnGetMessage;
        _callWndProc = OnCallWnd;
        _subclassProc = OnSubclass;
        _enumProc = OnEnumWindow;
        _propProc = OnEnumProp;
        Native.QueryPerformanceFrequency(out _freq);
        Native.QueryPerformanceCounter(out _startQpc);
    }

    /// <summary>Хуки потока и события диспетчера — до создания Application.</summary>
    public void InstallEarlyHooks()
    {
        uint thread = Native.GetCurrentThreadId();
        nint h1 = Native.SetWindowsHookEx(Native.WhGetMessage, Marshal.GetFunctionPointerForDelegate(_getMsgProc), 0, thread);
        nint h2 = Native.SetWindowsHookEx(Native.WhCallWndProc, Marshal.GetFunctionPointerForDelegate(_callWndProc), 0, thread);
        _timeline.AppendLine(_inv, $"hooks: WH_GETMESSAGE {(h1 != 0 ? "ok" : "FAILED")}, WH_CALLWNDPROC {(h2 != 0 ? "ok" : "FAILED")}");
        ComponentDispatcher.ThreadFilterMessage += (ref MSG m, ref bool _) => _filter.Observe(m.hwnd, (uint)m.message, m.wParam, m.lParam, Describe);
        ComponentDispatcher.ThreadPreprocessMessage += (ref MSG m, ref bool _) => _preprocess.Observe(m.hwnd, (uint)m.message, m.wParam, m.lParam, Describe);
    }

    public Window CreateWindow()
    {
        PenMonitorChoice choice = PenMonitorLocator.Locate(_options.MonitorIndex);
        _bounds = choice.Monitor?.BoundsPx;
        _monitorInfo = $"{choice.Monitor?.DeviceName ?? "none"} ({choice.Source})";
        _canvas = new Canvas { Background = Brushes.White };
        _text = new TextBlock { FontSize = 36, Margin = new Thickness(20), IsHitTestVisible = false };
        var grid = new Grid();
        grid.Children.Add(_canvas);
        grid.Children.Add(_text);
        _window = new Window
        {
            Title = "PenProbeWpf",
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            Topmost = true,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = 100,
            Top = 100,
            Width = 800,
            Height = 500,
            Content = grid,
        };
        _window.SourceInitialized += OnSourceInitialized;
        _window.Loaded += (_, _) =>
        {
            Place();
            Snap("Loaded");
            SubclassAll();
        };
        _window.ContentRendered += (_, _) =>
        {
            Place();
            Snap("ContentRendered");
            SubclassAll();
        };
        _window.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                _window.Close();
            }
        };
        _window.MouseMove += (_, e) => OnWpfPointer("WPF MouseMove", e.GetPosition(_canvas), e.LeftButton == MouseButtonState.Pressed);
        _window.PreviewMouseDown += (_, _) => Count("WPF MouseDown");
        _window.PreviewStylusMove += (_, e) => OnWpfPointer("WPF StylusMove", e.GetPosition(_canvas), e.InAir is false);
        _window.PreviewStylusDown += (_, _) => Count("WPF StylusDown");
        _window.PreviewTouchDown += (_, _) => Count("WPF TouchDown");
        _deadline = DateTime.UtcNow.AddSeconds(_options.Seconds);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        int tick = 0;
        timer.Tick += (_, _) =>
        {
            double left = (_deadline - DateTime.UtcNow).TotalSeconds;
            string events = string.Join(", ", _wpfEvents.Select(p => $"{p.Key}={p.Value}"));
            _text!.Text = string.Create(_inv, $"Draw with the PEN ({Math.Max(0, left):0} s left)\nPT_PEN: GETMSG {_getMsg.PenPointerMessages}, filter {_filter.PenPointerMessages}, subclass {_subclass.PenPointerMessages}, hook {_hook.PenPointerMessages}\nWPF events: {events}");
            if (++tick % 4 == 0)
            {
                _timeline.AppendLine(_inv, $"t={ElapsedMs()} ms: IsMouseInPointerEnabled={Native.IsMouseInPointerEnabled()}");
            }

            if (left <= 0)
            {
                timer.Stop();
                _window!.Close();
            }
        };
        timer.Start();
        return _window;
    }

    public void Snap(string label)
    {
        CultureInfo inv = _inv;
        _timeline.AppendLine(inv, $"[{label}] t={ElapsedMs()} ms; IsMouseInPointerEnabled={Native.IsMouseInPointerEnabled()}");
        _enumResult.Clear();
        Native.EnumThreadWindows(Native.GetCurrentThreadId(), Marshal.GetFunctionPointerForDelegate(_enumProc), 0);
        foreach (string w in _enumResult)
        {
            _timeline.AppendLine("    window: " + w);
        }

        if (_mainHwnd != 0)
        {
            bool touch = Native.IsTouchWindow(_mainHwnd, out uint touchFlags);
            _timeline.AppendLine(inv, $"    main hwnd: exstyle=0x{(ulong)Native.GetWindowLongPtr(_mainHwnd, Native.GwlExStyle):X}; IsTouchWindow={touch} (flags 0x{touchFlags:X})");
            _propResult.Clear();
            _ = Native.EnumPropsEx(_mainHwnd, Marshal.GetFunctionPointerForDelegate(_propProc), 0);
            _timeline.AppendLine("    window properties: " + (_propResult.Count == 0 ? "none" : string.Join(", ", _propResult)));
        }
    }

    public string BuildReport(IReadOnlyList<string> args, string stamp)
    {
        var sb = new StringBuilder();
        sb.AppendLine(_inv, $"PenProbeWpf {stamp}; args: {string.Join(' ', args)}");
        sb.AppendLine(_inv, $"OS: {Environment.OSVersion.VersionString}; DisableStylusAndTouchSupport={_options.DisableStylus}; EnablePointerSupport={_options.PointerStack}; forced mip={(_options.MouseInPointer is bool b ? b.ToString() : "no")}; seconds {_options.Seconds:0.#}");
        if (_options.UnknownArguments.Count > 0)
        {
            sb.AppendLine("Unknown arguments: " + string.Join(' ', _options.UnknownArguments));
        }

        sb.AppendLine("Window on monitor: " + _monitorInfo);
        IReadOnlyList<PointerDeviceDescription> devices = PenMonitorLocator.EnumeratePointerDevices();
        sb.AppendLine("Pointer devices: " + (devices.Count == 0 ? "none" : string.Join("; ", devices.Select(d => $"{d.Kind} '{d.Product}'"))));
        sb.AppendLine();
        sb.AppendLine("=== Timeline (state of the process) ===");
        sb.Append(_timeline);
        sb.AppendLine();
        sb.AppendLine("=== WPF events ===");
        sb.AppendLine(_wpfEvents.Count == 0 ? "none" : string.Join(", ", _wpfEvents.Select(p => $"{p.Key}={p.Value}")));
        sb.AppendLine();
        sb.AppendLine("=== Levels ===");
        LevelCounters[] levels = [_getMsg, _callWnd, _filter, _preprocess, _subclass, _hook];
        foreach (LevelCounters level in levels)
        {
            level.AppendReport(sb);
        }

        sb.AppendLine("=== Conclusion ===");
        foreach (LevelCounters level in levels)
        {
            sb.AppendLine(_inv, $"PT_PEN at {level.Name.Split("  ")[0].Trim()}: {level.PenPointerMessages}; mouse born from pen: {level.Stats.MouseFrom(MouseOrigin.Pen)}");
        }

        long earliest = levels.Max(l => l.PenPointerMessages);
        if (earliest == 0)
        {
            sb.AppendLine("PT_PEN is not visible at ANY level: Windows does not send WM_POINTER pen messages to this thread (the pen goes by another route, e.g. through RealTimeStylus/legacy mouse path).");
        }
        else if (_hook.PenPointerMessages == 0)
        {
            sb.AppendLine("PT_PEN is visible at an early level but NOT in HwndSource.AddHook: an upper WPF layer swallows them (use --pen-hook with the first level that has them).");
        }
        else
        {
            sb.AppendLine("PT_PEN reaches HwndSource.AddHook in this configuration.");
        }

        return sb.ToString();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        // Самый ранний уровень внутри процесса после диспетчера: сабкласс сразу после создания HWND.
        _hwndSource = (HwndSource)PresentationSource.FromVisual(_window!)!;
        _mainHwnd = _hwndSource.Handle;
        SubclassAll();
        _hwndSource.AddHook(HwndHook);
        if (_options.MouseInPointer is bool mip)
        {
            _timeline.AppendLine(_inv, $"forced EnableMouseInPointer({mip}) -> {MouseInPointerMode.TrySet(mip)}");
        }

        Snap("SourceInitialized");
    }

    private nint HwndHook(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        _hook.Observe(hwnd, (uint)msg, wParam, lParam, Describe);
        return 0;
    }

    private void Place()
    {
        if (_bounds is MonitorRect bounds && _mainHwnd != 0)
        {
            WindowPlacement.Place(_mainHwnd, bounds, true);
        }
    }

    private void SubclassAll()
    {
        _enumResult.Clear();
        Native.EnumThreadWindows(Native.GetCurrentThreadId(), Marshal.GetFunctionPointerForDelegate(_enumProc), 0);
    }

    private nint OnEnumWindow(nint hwnd, nint param)
    {
        _enumResult.Add($"{Describe(hwnd)} visible={Native.IsWindowVisible(hwnd)}");
        TrySubclass(hwnd);
        Native.EnumChildWindows(hwnd, Marshal.GetFunctionPointerForDelegate(_enumProc), 0);
        return 1;
    }

    private void TrySubclass(nint hwnd)
    {
        if (_oldProcs.ContainsKey(hwnd))
        {
            return;
        }

        nint old = Native.SetWindowLongPtr(hwnd, Native.GwlpWndProc, Marshal.GetFunctionPointerForDelegate(_subclassProc));
        if (old != 0)
        {
            _oldProcs[hwnd] = old;
        }
    }

    private nint OnSubclass(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        _subclass.Observe(hwnd, msg, wParam, lParam, Describe);
        return _oldProcs.TryGetValue(hwnd, out nint old) ? Native.CallWindowProc(old, hwnd, msg, wParam, lParam) : Native.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private nint OnGetMessage(int code, nint wParam, nint lParam)
    {
        if (code >= 0 && wParam == 1 && lParam != 0)
        {
            var m = (NativeMsg*)lParam;
            _getMsg.Observe(m->Hwnd, m->Message, m->WParam, m->LParam, Describe);
        }

        return Native.CallNextHookEx(0, code, wParam, lParam);
    }

    private nint OnCallWnd(int code, nint wParam, nint lParam)
    {
        if (code >= 0 && lParam != 0)
        {
            var c = (CwpStruct*)lParam;
            _callWnd.Observe(c->Hwnd, c->Message, c->WParam, c->LParam, Describe);
        }

        return Native.CallNextHookEx(0, code, wParam, lParam);
    }

    private nint OnEnumProp(nint hwnd, nint name, nint data, nint param)
    {
        string text = (ulong)name < 0x10000
            ? AtomName((ushort)(ulong)name)
            : Marshal.PtrToStringUni(name) ?? "?";
        _propResult.Add(text);
        return 1;
    }

    private static string AtomName(ushort atom)
    {
        var buf = new char[256];
        uint n = Native.GlobalGetAtomName(atom, buf, buf.Length);
        return n == 0 ? $"atom#{atom}" : new string(buf, 0, (int)n);
    }

    private string Describe(nint hwnd)
    {
        if (hwnd == 0)
        {
            return "null";
        }

        if (!_classes.TryGetValue(hwnd, out string? cls))
        {
            var buf = new char[256];
            int n = Native.GetClassName(hwnd, buf, buf.Length);
            cls = n > 0 ? new string(buf, 0, n) : "?";
            _classes[hwnd] = cls;
        }

        return $"{cls}@0x{hwnd:X}{(hwnd == _mainHwnd ? "(main)" : string.Empty)}";
    }

    private void OnWpfPointer(string eventName, Point pos, bool down)
    {
        Count(eventName);
        if (down && _canvas is not null && _canvas.Children.Count < 4000)
        {
            var dot = new Ellipse { Width = 6, Height = 6, Fill = Brushes.RoyalBlue };
            Canvas.SetLeft(dot, pos.X - 3);
            Canvas.SetTop(dot, pos.Y - 3);
            _canvas.Children.Add(dot);
        }
    }

    private void Count(string name) => _wpfEvents[name] = _wpfEvents.GetValueOrDefault(name) + 1;

    private long ElapsedMs()
    {
        Native.QueryPerformanceCounter(out long now);
        return (now - _startQpc) * 1000 / _freq;
    }

    private delegate nint HookProc(int code, nint wParam, nint lParam);

    private delegate nint SubclassProc(nint hwnd, uint msg, nint wParam, nint lParam);

    private delegate nint EnumProc(nint hwnd, nint param);

    private delegate nint EnumPropProc(nint hwnd, nint name, nint data, nint param);

    [StructLayout(LayoutKind.Sequential)]
    private struct CwpStruct
    {
        public nint LParam;
        public nint WParam;
        public uint Message;
        public nint Hwnd;
    }
}
