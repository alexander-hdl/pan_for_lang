namespace PenForLang.Tools.PenProbe;

/// <summary>Вид сообщения окна с точки зрения пробы.</summary>
public enum ProbeMessageKind
{
    Other,
    PointerUpdate,
    PointerDown,
    PointerUp,
    PointerEnter,
    PointerLeave,
    PointerCaptureChanged,
    PointerWheel,
    PointerOther,
    MouseMove,
    MouseLeftDown,
    MouseLeftUp,
    Tablet,
    Gesture,
    Touch,
}

/// <summary>Происхождение мышиного сообщения по <c>GetMessageExtraInfo</c>.</summary>
public enum MouseOrigin
{
    /// <summary>Настоящая мышь (или драйвер без подписи).</summary>
    Mouse,

    /// <summary>Рождено пером (подпись 0xFF515700, бит 0x80 не взведён).</summary>
    Pen,

    /// <summary>Рождено касанием (подпись 0xFF515700, бит 0x80 взведён).</summary>
    Touch,
}

/// <summary>Чистые функции классификации сообщений Windows и extra-info (тестируются без окна).</summary>
public static class ProbeClassification
{
    public const uint WmGesture = 0x0119;
    public const uint WmTouch = 0x0240;
    public const uint WmMouseMove = 0x0200;
    public const uint WmLButtonDown = 0x0201;
    public const uint WmLButtonUp = 0x0202;
    public const uint WmPointerUpdate = 0x0245;
    public const uint WmPointerDown = 0x0246;
    public const uint WmPointerUp = 0x0247;
    public const uint WmPointerEnter = 0x0249;
    public const uint WmPointerLeave = 0x024A;
    public const uint WmPointerCaptureChanged = 0x024C;
    public const uint WmPointerWheel = 0x024E;
    public const uint WmTabletFirst = 0x02C0;
    public const uint WmTabletLast = 0x02DF;

    /// <summary>Подпись extra-info сообщений мыши, порождённых пером или касанием.</summary>
    public const uint ExtraInfoSignature = 0xFF515700;

    /// <summary>Маска подписи (старшие 24 бита).</summary>
    public const uint ExtraInfoMask = 0xFFFFFF00;

    /// <summary>Бит «касание» в extra-info.</summary>
    public const uint ExtraInfoTouchBit = 0x80;

    public const uint PointerTypePointer = 1;
    public const uint PointerTypeTouch = 2;
    public const uint PointerTypePen = 3;
    public const uint PointerTypeMouse = 4;
    public const uint PointerTypeTouchPad = 5;

    /// <summary>Флаг <c>POINTER_FLAG_INCONTACT</c>.</summary>
    public const uint PointerFlagInContact = 0x00000004;

    /// <summary>Классифицирует сообщение окна.</summary>
    public static ProbeMessageKind Classify(uint message) => message switch
    {
        WmPointerUpdate => ProbeMessageKind.PointerUpdate,
        WmPointerDown => ProbeMessageKind.PointerDown,
        WmPointerUp => ProbeMessageKind.PointerUp,
        WmPointerEnter => ProbeMessageKind.PointerEnter,
        WmPointerLeave => ProbeMessageKind.PointerLeave,
        WmPointerCaptureChanged => ProbeMessageKind.PointerCaptureChanged,
        WmPointerWheel => ProbeMessageKind.PointerWheel,
        WmTouch => ProbeMessageKind.Touch,
        >= 0x0238 and <= 0x024F => ProbeMessageKind.PointerOther, // DEVICECHANGE, INRANGE, OUTOFRANGE, ACTIVATE, HWHEEL...
        WmMouseMove => ProbeMessageKind.MouseMove,
        WmLButtonDown => ProbeMessageKind.MouseLeftDown,
        WmLButtonUp => ProbeMessageKind.MouseLeftUp,
        WmGesture => ProbeMessageKind.Gesture,
        >= WmTabletFirst and <= WmTabletLast => ProbeMessageKind.Tablet,
        _ => ProbeMessageKind.Other,
    };

    /// <summary>Сообщение WM_POINTER (любое).</summary>
    public static bool IsPointerMessage(ProbeMessageKind kind) =>
        kind is >= ProbeMessageKind.PointerUpdate and <= ProbeMessageKind.PointerOther;

    /// <summary>Сообщение мыши, которое разбирается по extra-info.</summary>
    public static bool IsMouseMessage(ProbeMessageKind kind) =>
        kind is ProbeMessageKind.MouseMove or ProbeMessageKind.MouseLeftDown or ProbeMessageKind.MouseLeftUp;

    /// <summary>Рождено ли сообщение мыши пером или касанием: <c>(extra &amp; 0xFFFFFF00) == 0xFF515700</c>.</summary>
    public static bool IsPenOrTouchOrigin(nint extraInfo) => ((uint)(ulong)extraInfo & ExtraInfoMask) == ExtraInfoSignature;

    /// <summary>Происхождение мышиного сообщения.</summary>
    public static MouseOrigin OriginOf(nint extraInfo)
    {
        if (!IsPenOrTouchOrigin(extraInfo))
        {
            return MouseOrigin.Mouse;
        }

        return ((uint)(ulong)extraInfo & ExtraInfoTouchBit) != 0 ? MouseOrigin.Touch : MouseOrigin.Pen;
    }

    /// <summary>Идентификатор указателя из wParam сообщений WM_POINTER (<c>GET_POINTERID_WPARAM</c>).</summary>
    public static uint PointerIdOf(nint wParam) => (uint)(ulong)wParam & 0xFFFF;

    /// <summary>Флаги указателя из wParam (<c>HIWORD</c>).</summary>
    public static uint PointerFlagsOf(nint wParam) => ((uint)(ulong)wParam >> 16) & 0xFFFF;

    /// <summary>Имя типа указателя.</summary>
    public static string PointerTypeName(uint type) => type switch
    {
        PointerTypePointer => "PT_POINTER",
        PointerTypeTouch => "PT_TOUCH",
        PointerTypePen => "PT_PEN",
        PointerTypeMouse => "PT_MOUSE",
        PointerTypeTouchPad => "PT_TOUCHPAD",
        _ => "PT_" + type.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };
}
