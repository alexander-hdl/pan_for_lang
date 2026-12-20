using System.Globalization;
using System.Text;
using PenForLang.Platform.Windows;

namespace PenForLang.Tools.PenProbe;

/// <summary>PenProbe: что именно Windows присылает окну от пера (V0.5b).</summary>
internal static class Program
{
    public static int Main(string[] args)
    {
        ProbeOptions options = ProbeOptions.Parse(args);
        CultureInfo inv = CultureInfo.InvariantCulture;
        Console.OutputEncoding = Encoding.UTF8;

        string dir = options.ReportDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        Directory.CreateDirectory(dir);
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", inv);
        string jsonlPath = options.OutPath ?? Path.Combine(dir, $"penprobe-{stamp}.jsonl");
        string summaryPath = Path.ChangeExtension(jsonlPath, ".txt");

        var header = new StringBuilder();
        header.AppendLine(inv, $"PenProbe {stamp}; args: {string.Join(' ', args)}");
        header.AppendLine(inv, $"OS: {Environment.OSVersion.VersionString}; mode: {(options.EnableMouseInPointer ? "EnableMouseInPointer(TRUE)" : "plain")}{(options.Suppress ? " + suppress" : string.Empty)}; seconds {options.Seconds:0.#}");
        if (options.UnknownArguments.Count > 0)
        {
            header.AppendLine("Unknown arguments: " + string.Join(' ', options.UnknownArguments));
        }

        if (options.EnableMouseInPointer)
        {
            bool ok = Native.EnableMouseInPointer(true);
            header.AppendLine(inv, $"EnableMouseInPointer(TRUE): {(ok ? "ok" : "FAILED")}");
        }

        IReadOnlyList<PointerDeviceDescription> devices = PenMonitorLocator.EnumeratePointerDevices();
        IReadOnlyList<MonitorDescription> monitors = PenMonitorLocator.EnumerateMonitors();
        header.AppendLine("Pointer devices: " + (devices.Count == 0 ? "none" : string.Join("; ", devices.Select(d => $"{d.Kind} '{d.Product}'"))));
        for (int i = 0; i < monitors.Count; i++)
        {
            MonitorRect b = monitors[i].BoundsPx;
            header.AppendLine(inv, $"Monitor {i + 1}: {monitors[i].DeviceName} {b.Width}x{b.Height} at ({b.Left},{b.Top}) dpi scale {monitors[i].DpiScale:0.00}");
        }

        PenMonitorChoice choice = PenMonitorLocator.Locate(options.MonitorIndex);
        MonitorRect bounds = choice.Monitor?.BoundsPx ?? new MonitorRect(100, 100, 1100, 700);
        header.AppendLine(inv, $"Window on: {choice.Monitor?.DeviceName ?? "no pen monitor found, windowed at 100,100"} ({choice.Source})");
        Console.Write(header.ToString());
        Console.WriteLine("Draw with the PEN now; Esc closes early.");

        var stats = new ProbeStats();
        using var log = new StreamWriter(jsonlPath, false, new UTF8Encoding(false));
        using var window = new ProbeWindow(options, stats, log);
        window.Create(bounds.Left, bounds.Top, bounds.Width, bounds.Height);
        ProbeWindow.RunMessageLoop();
        log.Flush();

        string body = stats.BuildSummary("=== PenProbe summary ===");
        Console.WriteLine();
        Console.Write(body);
        File.WriteAllText(summaryPath, header + body, new UTF8Encoding(false));
        Console.WriteLine($"Files: {summaryPath} ; {jsonlPath}");
        return 0;
    }
}
