using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;

namespace PenForLang.Tools.PenProbeWpf;

/// <summary>PenProbeWpf: где в WPF-процессе видны WM_POINTER пера (V0.5c).</summary>
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        WpfProbeOptions options = WpfProbeOptions.Parse(args);
        Console.OutputEncoding = Encoding.UTF8;
        CultureInfo inv = CultureInfo.InvariantCulture;
        string dir = options.ReportDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        Directory.CreateDirectory(dir);
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", inv);
        string txtPath = Path.Combine(dir, $"probewpf-{stamp}.txt");

        // Переключатели WPF — ДО создания Application.
        AppContext.SetSwitch("Switch.System.Windows.Input.Stylus.DisableStylusAndTouchSupport", options.DisableStylus);
        if (options.PointerStack)
        {
            AppContext.SetSwitch("Switch.System.Windows.Input.Stylus.EnablePointerSupport", true);
        }

        var probe = new WpfProbe(options);
        probe.InstallEarlyHooks();
        probe.Snap("before Application");
        var app = new Application();
        probe.Snap("after Application ctor");
        var window = probe.CreateWindow();
        app.Run(window);
        probe.Snap("after Run (window closed)");

        string report = probe.BuildReport(args, stamp);
        Console.WriteLine();
        Console.Write(report);
        File.WriteAllText(txtPath, report, new UTF8Encoding(false));
        Console.WriteLine("File: " + txtPath);
        return 0;
    }
}
