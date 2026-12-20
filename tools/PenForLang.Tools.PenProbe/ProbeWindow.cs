using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using PenForLang.Platform.Windows;

namespace PenForLang.Tools.PenProbe;

/// <summary>Чистое Win32-окно пробы: считает сообщения, пишет JSONL, рисует точки пера (синие) и мыши (красные).</summary>
internal sealed class ProbeWindow : IDisposable
{
    private const string ClassName = "PenForLangPenProbe";
    private const int TextBandHeight = 220;
    private const nint TimerId = 1;

    private readonly ProbeOptions _options;
    private readonly ProbeStats _stats;
    private readonly StreamWriter? _log;
    private readonly long _qpcFrequency;
    private readonly long _qpcStart;
    private readonly WndProcDelegate _proc;
    private readonly nint _penBrush = Native.CreateSolidBrush(0x00C04000); // BGR: синий
    private readonly nint _mouseBrush = Native.CreateSolidBrush(0x000000D0); // красный
    private readonly nint _font;
    private nint _hwnd;
    private long _deadlineQpc;
    private int _lastSecondsShown = -1;
    private readonly StringBuilder _line = new(160);

    public ProbeWindow(ProbeOptions options, ProbeStats stats, StreamWriter? log)
    {
        _options = options;
        _stats = stats;
        _log = log;
        _proc = WndProc;
        Native.QueryPerformanceFrequency(out _qpcFrequency);
        Native.QueryPerformanceCounter(out _qpcStart);
        _font = Native.CreateFont(-64, 0, 0, 0, 700, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");
    }

    public nint Handle => _hwnd;

    /// <summary>Создаёт окно в заданном прямоугольнике (физические px) и показывает его.</summary>
    public void Create(int left, int top, int width, int height)
    {
        nint instance = Native.GetModuleHandle(null);
        nint classNamePtr = Marshal.StringToHGlobalUni(ClassName);
        var wc = new WndClassEx
        {
            Size = (uint)Marshal.SizeOf<WndClassEx>(),
            Style = 0,
            WndProc = Marshal.GetFunctionPointerForDelegate(_proc),
            Instance = instance,
            Cursor = Native.LoadCursor(0, 32515), // IDC_CROSS
            Background = 0,
            ClassName = classNamePtr,
        };
        if (Native.RegisterClassEx(ref wc) == 0)
        {
            throw new InvalidOperationException("RegisterClassEx failed: " + Marshal.GetLastWin32Error());
        }

        _hwnd = Native.CreateWindowEx(Native.WsExTopmost, ClassName, "PenProbe", Native.WsPopup | Native.WsVisible, left, top, width, height, 0, 0, instance, 0);
        if (_hwnd == 0)
        {
            throw new InvalidOperationException("CreateWindowEx failed: " + Marshal.GetLastWin32Error());
        }

        if (_options.Suppress)
        {
            InkSuppressionResult r = WindowInkSuppressor.Apply(_hwnd);
            Console.WriteLine($"Ink suppression: tablet property {(r.TabletPropertySet ? "set" : "FAILED")}, feedback off {r.FeedbackSettingsApplied}/{WindowInkSuppressor.PenFeedbackTypes.Count}");
        }

        Native.QueryPerformanceCounter(out long now);
        _deadlineQpc = now + (long)(_options.Seconds * _qpcFrequency);
        Native.SetTimer(_hwnd, TimerId, 200, 0);
        Native.ShowWindow(_hwnd, Native.SwShow);
    }

    /// <summary>Цикл сообщений до закрытия окна.</summary>
    public static void RunMessageLoop()
    {
        while (Native.GetMessage(out NativeMsg msg, 0, 0, 0) > 0)
        {
            Native.TranslateMessage(ref msg);
            Native.DispatchMessage(ref msg);
        }
    }

    public void Dispose()
    {
        Native.DeleteObject(_penBrush);
        Native.DeleteObject(_mouseBrush);
        Native.DeleteObject(_font);
    }

    private long NowUs()
    {
        Native.QueryPerformanceCounter(out long now);
        return (now - _qpcStart) * 1_000_000 / _qpcFrequency;
    }

    private nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        ProbeMessageKind kind = ProbeClassification.Classify(msg);
        if (kind != ProbeMessageKind.Other)
        {
            _stats.RecordMessage(kind, msg);
            if (ProbeClassification.IsPointerMessage(kind))
            {
                OnPointer(hwnd, msg, kind, wParam, lParam);
            }
            else if (ProbeClassification.IsMouseMessage(kind))
            {
                OnMouse(hwnd, msg, kind, wParam, lParam);
            }
            else
            {
                Log(msg, kind, null, null, null, null, null, null);
            }

            if (_options.Suppress && WindowInkSuppressor.TryGetMessageResult(msg, out nint answer))
            {
                return answer;
            }
        }

        switch (msg)
        {
            case Native.WmEraseBkgnd:
                return 1;
            case Native.WmPaint:
                Paint(hwnd);
                return 0;
            case Native.WmTimer:
                OnTimer(hwnd);
                return 0;
            case Native.WmKeyDown when (uint)wParam == Native.VkEscape:
                Native.DestroyWindow(hwnd);
                return 0;
            case Native.WmDestroy:
                Native.KillTimer(hwnd, TimerId);
                Native.PostQuitMessage(0);
                return 0;
            default:
                return Native.DefWindowProc(hwnd, msg, wParam, lParam);
        }
    }

    private void OnPointer(nint hwnd, uint msg, ProbeMessageKind kind, nint wParam, nint lParam)
    {
        uint id = ProbeClassification.PointerIdOf(wParam);
        uint flags = ProbeClassification.PointerFlagsOf(wParam);
        bool inContact = (flags & ProbeClassification.PointerFlagInContact) != 0;
        uint type = 0;
        if (kind == ProbeMessageKind.PointerCaptureChanged || !Native.GetPointerType(id, out type))
        {
            // CAPTURECHANGED приходит после отрыва: тип уже не спросить. Считаем как «неизвестно» (0).
            type = 0;
        }

        bool penInfo = false;
        uint pressure = 0;
        if (type == ProbeClassification.PointerTypePen && Native.GetPointerPenInfo(id, out NativePointerPenInfo info))
        {
            penInfo = true;
            pressure = info.Pressure;
        }

        _stats.RecordPointer(type, inContact, penInfo, pressure);

        var pt = new NativePoint { X = (short)(lParam & 0xFFFF), Y = (short)((lParam >> 16) & 0xFFFF) };
        Native.ScreenToClient(hwnd, ref pt);
        Log(msg, kind, type, id, flags, pt, penInfo ? pressure : null, null);
        if (inContact && kind != ProbeMessageKind.PointerEnter)
        {
            Dot(hwnd, pt, _penBrush);
        }
    }

    private void OnMouse(nint hwnd, uint msg, ProbeMessageKind kind, nint wParam, nint lParam)
    {
        nint extra = Native.GetMessageExtraInfo();
        MouseOrigin origin = ProbeClassification.OriginOf(extra);
        _stats.RecordMouse(origin);
        var pt = new NativePoint { X = (short)(lParam & 0xFFFF), Y = (short)((lParam >> 16) & 0xFFFF) };
        Log(msg, kind, null, null, null, pt, null, (extra, origin));
        if ((wParam & 1) != 0)
        {
            Dot(hwnd, pt, _mouseBrush);
        }
    }

    private static void Dot(nint hwnd, NativePoint pt, nint brush)
    {
        nint dc = Native.GetDC(hwnd);
        nint old = Native.SelectObject(dc, brush);
        Native.Ellipse(dc, pt.X - 4, pt.Y - 4, pt.X + 4, pt.Y + 4);
        Native.SelectObject(dc, old);
        _ = Native.ReleaseDC(hwnd, dc);
    }

    private void Log(uint raw, ProbeMessageKind kind, uint? type, uint? id, uint? flags, NativePoint? pt, uint? pressure, (nint Extra, MouseOrigin Origin)? mouse)
    {
        if (_log is null)
        {
            return;
        }

        CultureInfo inv = CultureInfo.InvariantCulture;
        _line.Clear();
        _line.Append(inv, $"{{\"t\":{NowUs()},\"msg\":\"{kind}\",\"raw\":\"0x{raw:X4}\"");
        if (type is uint pointerType)
        {
            _line.Append(inv, $",\"ptype\":\"{ProbeClassification.PointerTypeName(pointerType)}\"");
        }

        if (id is uint pointerId)
        {
            _line.Append(inv, $",\"pid\":{pointerId}");
        }

        if (flags is uint f)
        {
            _line.Append(inv, $",\"flags\":\"0x{f:X}\"");
        }

        if (pt is NativePoint p)
        {
            _line.Append(inv, $",\"x\":{p.X},\"y\":{p.Y}");
        }

        if (pressure is uint pr)
        {
            _line.Append(inv, $",\"pressure\":{pr}");
        }

        if (mouse is (nint extra, MouseOrigin origin))
        {
            _line.Append(inv, $",\"extra\":\"0x{(uint)(ulong)extra:X8}\",\"origin\":\"{origin}\"");
        }

        _line.Append('}');
        _log.WriteLine(_line.ToString());
    }

    private void OnTimer(nint hwnd)
    {
        Native.QueryPerformanceCounter(out long now);
        double left = (double)(_deadlineQpc - now) / _qpcFrequency;
        if (left <= 0)
        {
            Native.DestroyWindow(hwnd);
            return;
        }

        int seconds = (int)Math.Ceiling(left);
        if (seconds != _lastSecondsShown)
        {
            _lastSecondsShown = seconds;
            Native.GetClientRect(hwnd, out NativeRect client);
            var band = new NativeRect { Left = 0, Top = 0, Right = client.Right, Bottom = Math.Min(TextBandHeight, client.Bottom) };
            Native.InvalidateRect(hwnd, ref band, false);
        }
    }

    private void Paint(nint hwnd)
    {
        nint dc = Native.BeginPaint(hwnd, out NativePaint ps);
        nint white = Native.CreateSolidBrush(0x00FFFFFF);
        NativeRect area = ps.Rect;
        Native.FillRect(dc, ref area, white);
        Native.DeleteObject(white);

        Native.GetClientRect(hwnd, out NativeRect client);
        var band = new NativeRect { Left = 0, Top = 0, Right = client.Right, Bottom = Math.Min(TextBandHeight, client.Bottom) };
        nint old = Native.SelectObject(dc, _font);
        _ = Native.SetBkMode(dc, 1);
        _ = Native.SetTextColor(dc, 0x00202020);
        int seconds = _lastSecondsShown < 0 ? (int)Math.Ceiling(_options.Seconds) : _lastSecondsShown;
        string text = string.Create(CultureInfo.InvariantCulture, $"Рисуйте пером {_options.Seconds:0.#} секунд (осталось {seconds})\nEsc — выход");
        Native.DrawText(dc, text, -1, ref band, Native.DtCenter | Native.DtVCenter | Native.DtWordBreak);
        Native.SelectObject(dc, old);
        Native.EndPaint(hwnd, ref ps);
    }
}
