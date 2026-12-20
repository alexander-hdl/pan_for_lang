using System.Globalization;

namespace PenForLang.Tools.PenProbe;

/// <summary>
/// Параметры PenProbe: <c>--plain</c> (ничего не регистрировать, по умолчанию), <c>--enable-mouse-in-pointer</c>, <c>--suppress</c>,
/// <c>--seconds N</c> (по умолчанию 20), <c>--monitor N</c>, <c>--report-dir &lt;папка&gt;</c>, <c>--out &lt;файл&gt;</c> (JSONL).
/// </summary>
public sealed record ProbeOptions(
    bool EnableMouseInPointer,
    bool Suppress,
    double Seconds,
    int? MonitorIndex,
    string? ReportDirectory,
    string? OutPath,
    IReadOnlyList<string> UnknownArguments)
{
    public const double DefaultSeconds = 20;

    public static ProbeOptions Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        bool mip = false;
        bool suppress = false;
        double seconds = DefaultSeconds;
        int? monitor = null;
        string? reportDir = null;
        string? outPath = null;
        var unknown = new List<string>();
        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            bool hasValue = i + 1 < args.Count;
            switch (arg.ToLowerInvariant())
            {
                case "--plain":
                    break;
                case "--enable-mouse-in-pointer":
                    mip = true;
                    break;
                case "--suppress":
                    suppress = true;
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
                    reportDir = args[++i];
                    break;
                case "--out" when hasValue && !string.IsNullOrWhiteSpace(args[i + 1]):
                    outPath = args[++i];
                    break;
                default:
                    unknown.Add(arg);
                    break;
            }
        }

        return new ProbeOptions(mip, suppress, seconds, monitor, reportDir, outPath, unknown);
    }
}
