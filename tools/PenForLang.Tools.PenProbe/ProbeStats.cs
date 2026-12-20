using System.Globalization;
using System.Text;

namespace PenForLang.Tools.PenProbe;

/// <summary>Счётчики пробы и текст сводки (чистый класс, без окна).</summary>
public sealed class ProbeStats
{
    private readonly Dictionary<ProbeMessageKind, long> _byKind = [];
    private readonly Dictionary<uint, long> _pointerByType = [];
    private readonly long[] _mouseByOrigin = new long[3];
    private readonly Dictionary<uint, long> _tabletByMessage = [];

    /// <summary>Сколько раз удалось получить <c>GetPointerPenInfo</c> (признак пера с давлением).</summary>
    public long PenInfoAvailable { get; private set; }

    /// <summary>Наибольшее давление (0..1024), увиденное в <c>GetPointerPenInfo</c>.</summary>
    public uint MaxPressure { get; private set; }

    /// <summary>Сколько сообщений WM_POINTER пришло в контакте (INCONTACT).</summary>
    public long PointerInContact { get; private set; }

    /// <summary>Всего сообщений.</summary>
    public long Total { get; private set; }

    public long Count(ProbeMessageKind kind) => _byKind.GetValueOrDefault(kind);

    public long PointerOfType(uint type) => _pointerByType.GetValueOrDefault(type);

    public long MouseFrom(MouseOrigin origin) => _mouseByOrigin[(int)origin];

    public long TabletMessages => _tabletByMessage.Values.Sum();

    /// <summary>Учитывает сообщение.</summary>
    public void RecordMessage(ProbeMessageKind kind, uint rawMessage)
    {
        Total++;
        _byKind[kind] = _byKind.GetValueOrDefault(kind) + 1;
        if (kind == ProbeMessageKind.Tablet)
        {
            _tabletByMessage[rawMessage] = _tabletByMessage.GetValueOrDefault(rawMessage) + 1;
        }
    }

    /// <summary>Учитывает тип указателя сообщения WM_POINTER.</summary>
    public void RecordPointer(uint pointerType, bool inContact, bool penInfoAvailable, uint pressure)
    {
        _pointerByType[pointerType] = _pointerByType.GetValueOrDefault(pointerType) + 1;
        if (inContact)
        {
            PointerInContact++;
        }

        if (penInfoAvailable)
        {
            PenInfoAvailable++;
            MaxPressure = Math.Max(MaxPressure, pressure);
        }
    }

    /// <summary>Учитывает мышиное сообщение с его происхождением.</summary>
    public void RecordMouse(MouseOrigin origin) => _mouseByOrigin[(int)origin]++;

    /// <summary>Текст сводки.</summary>
    public string BuildSummary(string title)
    {
        CultureInfo inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine(title);
        sb.AppendLine(inv, $"Messages total: {Total}");
        foreach (ProbeMessageKind kind in Enum.GetValues<ProbeMessageKind>())
        {
            if (kind != ProbeMessageKind.Other)
            {
                sb.AppendLine(inv, $"  {kind}: {Count(kind)}");
            }
        }

        sb.AppendLine("WM_POINTER by pointer type (GetPointerType):");
        foreach (uint type in new uint[] { ProbeClassification.PointerTypePen, ProbeClassification.PointerTypeTouch, ProbeClassification.PointerTypeMouse, ProbeClassification.PointerTypeTouchPad, ProbeClassification.PointerTypePointer })
        {
            sb.AppendLine(inv, $"  {ProbeClassification.PointerTypeName(type)}: {PointerOfType(type)}");
        }

        sb.AppendLine(inv, $"  in contact: {PointerInContact}; GetPointerPenInfo succeeded: {PenInfoAvailable}; max pressure {MaxPressure}/1024");
        sb.AppendLine("Mouse messages by GetMessageExtraInfo:");
        sb.AppendLine(inv, $"  real mouse: {MouseFrom(MouseOrigin.Mouse)}; born from PEN (0xFF515700): {MouseFrom(MouseOrigin.Pen)}; born from TOUCH (0xFF515780): {MouseFrom(MouseOrigin.Touch)}");
        sb.AppendLine(inv, $"WM_TABLET_* (0x02C0-0x02DF): {TabletMessages}");
        foreach (KeyValuePair<uint, long> pair in _tabletByMessage.OrderBy(p => p.Key))
        {
            sb.AppendLine(inv, $"  0x{pair.Key:X4}: {pair.Value}");
        }

        sb.AppendLine(inv, $"WM_GESTURE: {Count(ProbeMessageKind.Gesture)}; WM_TOUCH: {Count(ProbeMessageKind.Touch)}");
        sb.AppendLine("Verdict:");
        foreach (string line in Verdict())
        {
            sb.AppendLine("  - " + line);
        }

        return sb.ToString();
    }

    /// <summary>Автоматические выводы (подсказки, не решение).</summary>
    public IReadOnlyList<string> Verdict()
    {
        var lines = new List<string>();
        long penPointer = PointerOfType(ProbeClassification.PointerTypePen);
        long penMouse = MouseFrom(MouseOrigin.Pen);
        if (penPointer > 0)
        {
            lines.Add($"The pen arrives as WM_POINTER (PT_PEN: {penPointer}); pressure {(PenInfoAvailable > 0 ? "available" : "NOT available")}.");
        }
        else if (penMouse > 0)
        {
            lines.Add($"The pen arrives only as MOUSE messages born from the pen ({penMouse}): the driver/stack does not deliver WM_POINTER to this window.");
        }
        else if (MouseFrom(MouseOrigin.Mouse) > 0)
        {
            lines.Add("Only plain mouse messages arrived (no pen signature): the pen looks like a mouse (check Windows Ink in the driver, mouse mode off).");
        }
        else if (Total == 0)
        {
            lines.Add("Nothing arrived: was the window on the pen monitor and was the pen used?");
        }

        if (TabletMessages > 0)
        {
            lines.Add($"WM_TABLET_* messages arrived ({TabletMessages}): the Windows tablet service sees the pen.");
        }

        if (Count(ProbeMessageKind.Touch) + Count(ProbeMessageKind.Gesture) > 0)
        {
            lines.Add("WM_TOUCH/WM_GESTURE arrived: part of the input is treated as touch.");
        }

        return lines;
    }
}
