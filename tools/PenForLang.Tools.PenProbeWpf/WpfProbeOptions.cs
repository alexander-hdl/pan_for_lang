using System.Globalization;

namespace PenForLang.Tools.PenProbeWpf;

/// <summary>
/// Параметры: <c>--wpf-disable-stylus</c> (DisableStylusAndTouchSupport=true), <c>--wpf-pointer</c> (EnablePointerSupport=true),
/// <c>--mip on|off</c> (после создания окна вызвать EnableMouseInPointer), <c>--seconds N</c> (15), <c>--monitor N</c>, <c>--report-dir &lt;папка&gt;</c>.
/// </summary>
public sealed record WpfProbeOptions(
    bool DisableStylus,
    bool PointerStack,
    bool? MouseInPointer,
    double Seconds,
    int? MonitorIndex,
    string? ReportDirectory,
    IReadOnlyList<string> UnknownArguments)
{
    public const double DefaultSeconds = 15;

    public static WpfProbeOptions Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        bool disable = false;
        bool pointer = false;
        bool? mip = null;
        double seconds = DefaultSeconds;
        int? monitor = null;
        string? dir = null;
        var unknown = new List<string>();
        for (int i = 0; i < args.Count; i++)
        {
            bool hasValue = i + 1 < args.Count;
            switch (args[i].ToLowerInvariant())
            {
                case "--wpf":
                    break;
                case "--wpf-disable-stylus":
                    disable = true;
                    break;
                case "--wpf-pointer":
                    pointer = true;
                    break;
                case "--mip" when hasValue && args[i + 1].ToLowerInvariant() is "on" or "off":
                    mip = args[++i].Equals("on", StringComparison.OrdinalIgnoreCase);
                    break;
                case "--seconds" when hasValue
                    && double.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out double s) && double.IsFinite(s) && s > 0:
                    seconds = s;
                    i++;
                    break;
                case "--monitor" when hasValue
                    && int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int m) && m >= 1:
                    monitor = m;
                    i++;
                    break;
                case "--report-dir" when hasValue && !string.IsNullOrWhiteSpace(args[i + 1]):
                    dir = args[++i];
                    break;
                default:
                    unknown.Add(args[i]);
                    break;
            }
        }

        return new WpfProbeOptions(disable, pointer, mip, seconds, monitor, dir, unknown);
    }
}
