using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace PenForLang.Platform.Windows;

/// <summary>
/// Уровень, на котором источник перехватывает сообщения окна (V0.5c, диагностика «WM_POINTER не доходят до хука»).
/// От самого позднего к самому раннему: <see cref="HwndHook"/> → <see cref="ThreadFilter"/> → <see cref="Subclass"/> → <see cref="GetMessageHook"/>.
/// </summary>
public enum PenHookLevel
{
    /// <summary><c>HwndSource.AddHook</c> (по умолчанию): после <c>HwndSource</c>, только сообщения этого окна.</summary>
    HwndHook,

    /// <summary><c>ComponentDispatcher.ThreadFilterMessage</c>: очередь потока до диспетчеризации, сообщения ЛЮБОГО окна потока.</summary>
    ThreadFilter,

    /// <summary>Сабклассинг окна через <c>SetWindowLongPtr(GWLP_WNDPROC)</c>: раньше хуков WPF, только это окно.</summary>
    Subclass,

    /// <summary><c>WH_GETMESSAGE</c> потока: самый ранний уровень очереди, сообщения любого окна потока.</summary>
    GetMessageHook,
}

/// <summary>Разбор имён уровней (чистая функция).</summary>
public static class PenHookLevels
{
    /// <summary>Разбирает <c>hwnd|filter|subclass|getmessage</c> без учёта регистра.</summary>
    public static bool TryParse(string? value, out PenHookLevel level)
    {
        switch (value?.ToLowerInvariant())
        {
            case "hwnd":
                level = PenHookLevel.HwndHook;
                return true;
            case "filter":
                level = PenHookLevel.ThreadFilter;
                return true;
            case "subclass":
                level = PenHookLevel.Subclass;
                return true;
            case "getmessage":
                level = PenHookLevel.GetMessageHook;
                return true;
            default:
                level = PenHookLevel.HwndHook;
                return false;
        }
    }
}

/// <summary>
/// Перехват сообщений на выбранном уровне (<see cref="PenHookLevel"/>), кроме <see cref="PenHookLevel.HwndHook"/>.
/// Обработчик возвращает <c>true</c>, если сообщение поглощено. Работает в потоке окна (UI).
/// </summary>
public sealed unsafe partial class MessageTap : IDisposable
{
    private const int GwlpWndProc = -4;
    private const int WhGetMessage = 3;

    private readonly PenHookLevel _level;
    private readonly nint _hwnd;
    private readonly Func<nint, uint, nint, nint, bool> _handler;
    private readonly WndProc? _subclassProc;
    private readonly HookProc? _hookProc;
    private readonly ThreadMessageEventHandler? _filter;
    private nint _oldProc;
    private nint _hook;

    /// <summary>Создаёт и сразу включает перехват.</summary>
    public MessageTap(PenHookLevel level, nint hwnd, Func<nint, uint, nint, nint, bool> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _level = level;
        _hwnd = hwnd;
        _handler = handler;
        switch (level)
        {
            case PenHookLevel.ThreadFilter:
                _filter = OnFilter;
                ComponentDispatcher.ThreadFilterMessage += _filter;
                break;
            case PenHookLevel.Subclass:
                _subclassProc = OnSubclass;
                _oldProc = SetWindowLongPtr(hwnd, GwlpWndProc, Marshal.GetFunctionPointerForDelegate(_subclassProc));
                break;
            case PenHookLevel.GetMessageHook:
                _hookProc = OnGetMessage;
                _hook = SetWindowsHookEx(WhGetMessage, Marshal.GetFunctionPointerForDelegate(_hookProc), 0, GetCurrentThreadId());
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(level), level, "HwndHook is attached by HwndPenSourceBase itself.");
        }
    }

    /// <summary>Выключает перехват.</summary>
    public void Dispose()
    {
        if (_filter is not null)
        {
            ComponentDispatcher.ThreadFilterMessage -= _filter;
        }

        if (_oldProc != 0 && _subclassProc is not null)
        {
            // Если поверх нас уже кто-то встал, возвращать нельзя: оставляем цепочку как есть (мы пропускаем всё дальше).
            if (GetWindowLongPtr(_hwnd, GwlpWndProc) == Marshal.GetFunctionPointerForDelegate(_subclassProc))
            {
                SetWindowLongPtr(_hwnd, GwlpWndProc, _oldProc);
                _oldProc = 0;
            }
        }

        if (_hook != 0)
        {
            UnhookWindowsHookEx(_hook);
            _hook = 0;
        }
    }

    private void OnFilter(ref MSG msg, ref bool handled)
    {
        if (!handled && _handler(msg.hwnd, (uint)msg.message, msg.wParam, msg.lParam))
        {
            handled = true;
        }
    }

    private nint OnSubclass(nint hwnd, uint message, nint wParam, nint lParam)
    {
        if (_handler(hwnd, message, wParam, lParam))
        {
            return 0;
        }

        return CallWindowProc(_oldProc, hwnd, message, wParam, lParam);
    }

    private nint OnGetMessage(int code, nint wParam, nint lParam)
    {
        // wParam == PM_REMOVE (1): сообщение действительно извлекается. Поглощённое превращаем в WM_NULL.
        if (code >= 0 && wParam == 1 && lParam != 0)
        {
            var msg = (RawMsg*)lParam;
            if (msg->Message != 0 && _handler(msg->Hwnd, msg->Message, msg->WParam, msg->LParam))
            {
                msg->Message = 0;
            }
        }

        return CallNextHookEx(0, code, wParam, lParam);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawMsg
    {
        public nint Hwnd;
        public uint Message;
        public nint WParam;
        public nint LParam;
        public uint Time;
        public int PtX;
        public int PtY;
    }

    private delegate nint WndProc(nint hwnd, uint message, nint wParam, nint lParam);

    private delegate nint HookProc(int code, nint wParam, nint lParam);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static partial nint SetWindowLongPtr(nint hwnd, int index, nint value);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(nint hwnd, int index);

    [LibraryImport("user32.dll", EntryPoint = "CallWindowProcW")]
    private static partial nint CallWindowProc(nint proc, nint hwnd, uint message, nint wParam, nint lParam);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowsHookExW")]
    private static partial nint SetWindowsHookEx(int idHook, nint proc, nint module, uint threadId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnhookWindowsHookEx(nint hook);

    [LibraryImport("user32.dll")]
    private static partial nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();
}
