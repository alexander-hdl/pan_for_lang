using System.Runtime.InteropServices;

namespace PenForLang.Tools.PenProbe;

/// <summary>Дополнения к общему <c>Native</c> для PenProbeWpf (сабклассинг, хуки потока, перечисление окон и свойств).</summary>
internal static partial class Native
{
    public const int GwlpWndProc = -4;
    public const int GwlExStyle = -20;
    public const int WhGetMessage = 3;
    public const int WhCallWndProc = 4;

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    public static partial nint SetWindowLongPtr(nint hwnd, int index, nint value);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    public static partial nint GetWindowLongPtr(nint hwnd, int index);

    [LibraryImport("user32.dll", EntryPoint = "CallWindowProcW")]
    public static partial nint CallWindowProc(nint proc, nint hwnd, uint message, nint wParam, nint lParam);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowsHookExW")]
    public static partial nint SetWindowsHookEx(int idHook, nint proc, nint module, uint threadId);

    [LibraryImport("user32.dll")]
    public static partial nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UnhookWindowsHookEx(nint hook);

    [LibraryImport("kernel32.dll")]
    public static partial uint GetCurrentThreadId();

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int GetClassName(nint hwnd, [Out] char[] buffer, int max);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EnumThreadWindows(uint threadId, nint proc, nint param);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EnumChildWindows(nint parent, nint proc, nint param);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindowVisible(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsMouseInPointerEnabled();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsTouchWindow(nint hwnd, out uint flags);

    [LibraryImport("user32.dll", EntryPoint = "EnumPropsExW")]
    public static partial int EnumPropsEx(nint hwnd, nint proc, nint param);

    [LibraryImport("kernel32.dll", EntryPoint = "GlobalGetAtomNameW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint GlobalGetAtomName(ushort atom, [Out] char[] buffer, int size);
}
