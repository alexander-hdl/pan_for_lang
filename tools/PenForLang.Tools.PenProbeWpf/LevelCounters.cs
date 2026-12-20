using System.Globalization;
using System.Text;
using PenForLang.Tools.PenProbe;

namespace PenForLang.Tools.PenProbeWpf;

/// <summary>Счётчики одного уровня перехвата: сообщения по видам, типу указателя, адресату (HWND), устройству-источнику.</summary>
internal sealed class LevelCounters(string name)
{
    private readonly Dictionary<string, long> _penByHwnd = [];
    private readonly Dictionary<string, long> _targetByHwnd = [];
    private readonly Dictionary<string, long> _penBySourceDevice = [];
    private readonly Dictionary<uint, long> _rawHistogram = [];
    private readonly List<string> _firstPen = [];

    public string Name { get; } = name;

    public ProbeStats Stats { get; } = new();

    public long PenPointerMessages => Stats.PointerOfType(ProbeClassification.PointerTypePen);

    /// <summary>Учитывает сообщение; <paramref name="describe"/> превращает HWND в «класс@hwnd».</summary>
    public void Observe(nint hwnd, uint msg, nint wParam, nint lParam, Func<nint, string> describe)
    {
        ProbeMessageKind kind = ProbeClassification.Classify(msg);
        if (kind == ProbeMessageKind.Other)
        {
            return;
        }

        Stats.RecordMessage(kind, msg);
        if (ProbeClassification.IsMouseMessage(kind))
        {
            Stats.RecordMouse(ProbeClassification.OriginOf(Native.GetMessageExtraInfo()));
            return;
        }

        if (!ProbeClassification.IsPointerMessage(kind))
        {
            return;
        }

        _rawHistogram[msg] = _rawHistogram.GetValueOrDefault(msg) + 1;
        uint id = ProbeClassification.PointerIdOf(wParam);
        uint flags = ProbeClassification.PointerFlagsOf(wParam);
        uint type = 0;
        if (kind != ProbeMessageKind.PointerCaptureChanged && !Native.GetPointerType(id, out type))
        {
            type = 0;
        }

        bool penInfo = false;
        uint pressure = 0;
        if (type == ProbeClassification.PointerTypePen && Native.GetPointerPenInfo(id, out NativePointerPenInfo info))
        {
            penInfo = true;
            pressure = info.Pressure;
            string where = describe(hwnd);
            _penByHwnd[where] = _penByHwnd.GetValueOrDefault(where) + 1;
            string target = describe(info.PointerInfo.HwndTarget);
            _targetByHwnd[target] = _targetByHwnd.GetValueOrDefault(target) + 1;
            string dev = $"0x{info.PointerInfo.SourceDevice:X}";
            _penBySourceDevice[dev] = _penBySourceDevice.GetValueOrDefault(dev) + 1;
            if (_firstPen.Count < 5)
            {
                _firstPen.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{kind} id={id} flags=0x{flags:X} msg.hwnd={where} info.hwndTarget={target} sourceDevice={dev} qpc={info.PointerInfo.PerformanceCount} history={info.PointerInfo.HistoryCount} pressure={pressure}"));
            }
        }

        Stats.RecordPointer(type, (flags & ProbeClassification.PointerFlagInContact) != 0, penInfo, pressure);
    }

    public void AppendReport(StringBuilder sb)
    {
        sb.Append(Stats.BuildSummary($"--- {Name} ---"));
        Append(sb, "PT_PEN by msg.hwnd (window the message is addressed to):", _penByHwnd);
        Append(sb, "PT_PEN by POINTER_INFO.hwndTarget:", _targetByHwnd);
        Append(sb, "PT_PEN by POINTER_INFO.sourceDevice:", _penBySourceDevice);
        if (_firstPen.Count > 0)
        {
            sb.AppendLine("First PT_PEN messages:");
            foreach (string line in _firstPen)
            {
                sb.AppendLine("  " + line);
            }
        }

        if (_rawHistogram.Count > 0)
        {
            sb.AppendLine("Raw WM_POINTER* ids: " + string.Join(", ", _rawHistogram.OrderBy(p => p.Key).Select(p => $"0x{p.Key:X3}={p.Value}")));
        }

        sb.AppendLine();
    }

    private static void Append(StringBuilder sb, string title, Dictionary<string, long> map)
    {
        if (map.Count == 0)
        {
            return;
        }

        sb.AppendLine(title);
        foreach (KeyValuePair<string, long> pair in map.OrderByDescending(p => p.Value))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"  {pair.Key}: {pair.Value}");
        }
    }
}
