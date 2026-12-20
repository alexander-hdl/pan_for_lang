using System.IO;
using System.Xml.Linq;

namespace PenForLang.App.Wpf.Tests;

public class AppOptionsTests
{
    [Fact]
    public void Pen_hook_and_mip_flags_are_parsed_and_default_to_off()
    {
        AppOptions defaults = AppOptions.Parse([]);
        Assert.Equal(PenForLang.Platform.Windows.PenHookLevel.HwndHook, defaults.PenHook);
        Assert.Null(defaults.MouseInPointer);

        AppOptions options = AppOptions.Parse(["--source", "win32", "--pen-hook", "filter", "--mip", "off"]);
        Assert.Equal(PenForLang.Platform.Windows.PenHookLevel.ThreadFilter, options.PenHook);
        Assert.False(options.MouseInPointer);
        Assert.Empty(options.UnknownArguments);

        AppOptions bad = AppOptions.Parse(["--pen-hook", "nope", "--mip", "maybe"]);
        Assert.Equal(2, bad.UnknownArguments.Count(a => a is "--pen-hook" or "--mip"));
    }

    [Fact]
    public void Defaults_are_pen_mode_fullscreen_with_the_wpf_pointer_source()
    {
        AppOptions options = AppOptions.Parse([]);

        // V0.5b: временно по умолчанию wpf-pointer (WpfStylusPenSource в pointer-стеке WPF).
        Assert.Equal(PenSourceMode.WpfPointer, options.Source);
        Assert.False(options.UseMouse);
        Assert.True(options.KeepWpfStylus);
        Assert.False(options.Windowed);
        Assert.True(options.WpfPointer);
        Assert.Null(options.ExitAfter);
        Assert.Null(options.MonitorIndex);
        Assert.Null(options.ReportDirectory);
        Assert.Empty(options.UnknownArguments);
    }

    [Fact]
    public void Monitor_report_dir_and_wpf_pointer_are_parsed()
    {
        AppOptions options = AppOptions.Parse(["--monitor", "2", "--report-dir", "reports/v0", "--wpf-pointer"]);

        Assert.Equal(2, options.MonitorIndex);
        Assert.Equal("reports/v0", options.ReportDirectory);
        Assert.True(options.WpfPointer);
        Assert.True(options.KeepWpfStylus); // EnablePointerSupport работает только при включённом стилусе WPF
        Assert.Empty(options.UnknownArguments);
    }

    [Theory]
    [InlineData("--monitor")]
    [InlineData("--monitor", "0")]
    [InlineData("--monitor", "x")]
    [InlineData("--report-dir")]
    public void Bad_monitor_or_report_dir_is_reported_not_thrown(params string[] args)
    {
        AppOptions options = AppOptions.Parse(args);

        Assert.Null(options.MonitorIndex);
        Assert.Null(options.ReportDirectory);
        Assert.Contains(args[0], options.UnknownArguments);
    }

    [Fact]
    public void Flags_are_recognised_case_insensitively()
    {
        AppOptions options = AppOptions.Parse(["--wpf-stylus", "--MOUSE", "--Windowed", "--exit-after", "2.5"]);

        Assert.True(options.UseMouse);
        Assert.False(options.KeepWpfStylus);
        Assert.True(options.Windowed);
        Assert.Equal(TimeSpan.FromSeconds(2.5), options.ExitAfter);
        Assert.Empty(options.UnknownArguments);
    }

    [Theory]
    [InlineData("--exit-after")]
    [InlineData("--exit-after", "abc")]
    [InlineData("--exit-after", "-3")]
    [InlineData("--exit-after", "0")]
    public void Bad_exit_after_is_reported_not_thrown(params string[] args)
    {
        AppOptions options = AppOptions.Parse(args);

        Assert.Null(options.ExitAfter);
        Assert.Contains("--exit-after", options.UnknownArguments);
    }

    [Fact]
    public void Unknown_arguments_are_collected()
    {
        AppOptions options = AppOptions.Parse(["--mouse", "--bogus", "x"]);

        Assert.True(options.UseMouse);
        Assert.Equal(["--bogus", "x"], options.UnknownArguments);
    }

    [Fact]
    public void Project_declares_the_disable_stylus_switch_in_runtimeconfig()
    {
        // ADR-003 / §7.1: переключатель идёт в runtimeconfig; --wpf-stylus переопределяет его в Program.Main.
        var csproj = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "PenForLang.App.Wpf.csproj"));

        XElement? option = csproj.Descendants("RuntimeHostConfigurationOption")
            .SingleOrDefault(e => (string?)e.Attribute("Include") == AppOptions.DisableStylusSwitch);

        Assert.NotNull(option);
        Assert.Equal("true", (string?)option.Attribute("Value"));
    }

    [Fact]
    public void Project_does_not_enable_invariant_globalization_because_wpf_text_needs_culture_data()
    {
        // Наблюдалось: при InvariantGlobalization=true WPF падает на первом TextBlock (MS.Internal.FontCache.MajorLanguages).
        // F12: свойство не задаётся в проекте приложения, а Directory.Build.targets включает его только для не-WPF исполняемых.
        var csproj = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "PenForLang.App.Wpf.csproj"));

        Assert.DoesNotContain(csproj.Descendants("InvariantGlobalization"), e => e.Value.Trim() == "true");
        Assert.Equal("true", csproj.Descendants("UseWPF").Single().Value.Trim());
    }

    [Fact]
    public void Project_publishes_the_launcher_scripts_next_to_the_executable()
    {
        var csproj = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "PenForLang.App.Wpf.csproj"));

        XElement? launchers = csproj.Descendants("None")
            .SingleOrDefault(e => ((string?)e.Attribute("Include"))?.EndsWith("*.cmd", StringComparison.Ordinal) == true);

        Assert.NotNull(launchers);
        Assert.Equal("PreserveNewest", (string?)launchers.Attribute("CopyToPublishDirectory"));
    }

    [Theory]
    [InlineData("--source", "win32", PenSourceMode.Win32, false, false)]
    [InlineData("--source", "wpf-stylus", PenSourceMode.WpfStylus, true, false)]
    [InlineData("--source", "wpf-pointer", PenSourceMode.WpfPointer, true, true)]
    [InlineData("--source", "MOUSE", PenSourceMode.Mouse, false, false)]
    [InlineData("--win32", null, PenSourceMode.Win32, false, false)]
    [InlineData("--wpf-stylus", null, PenSourceMode.WpfStylus, true, false)]
    [InlineData("--wpf-pointer", null, PenSourceMode.WpfPointer, true, true)]
    [InlineData("--mouse", null, PenSourceMode.Mouse, false, false)]
    public void Source_flags_and_synonyms_select_the_source_and_the_wpf_switches(string flag, string? value, PenSourceMode expected, bool keepStylus, bool pointerStack)
    {
        AppOptions options = AppOptions.Parse(value is null ? [flag] : [flag, value]);

        Assert.Equal(expected, options.Source);
        Assert.Equal(expected == PenSourceMode.Mouse, options.UseMouse);
        Assert.Equal(keepStylus, options.KeepWpfStylus);
        Assert.Equal(pointerStack, options.WpfPointer);
        Assert.Empty(options.UnknownArguments);
    }

    [Theory]
    [InlineData("--source")]
    [InlineData("--source", "pointer")]
    public void Bad_source_is_reported_and_keeps_the_default(params string[] args)
    {
        AppOptions options = AppOptions.Parse(args);

        Assert.Equal(PenSourceMode.WpfPointer, options.Source);
        Assert.Contains("--source", options.UnknownArguments);
    }

    [Fact]
    public void The_last_source_flag_wins()
    {
        Assert.Equal(PenSourceMode.Win32, AppOptions.Parse(["--mouse", "--source", "win32"]).Source);
        Assert.Equal(PenSourceMode.Mouse, AppOptions.Parse(["--source", "win32", "--mouse"]).Source);
    }

    [Theory]
    [InlineData(true, false, 0, 5, true)]
    [InlineData(true, false, 3, 5, false)] // точки пера пришли — подсказка не нужна
    [InlineData(false, false, 0, 5, false)] // устройства-пера нет
    [InlineData(true, true, 0, 5, false)] // режим мыши
    [InlineData(true, false, 0, 0, false)] // ничего не нажимали
    public void Pen_as_mouse_hint_needs_a_pen_device_no_pen_samples_and_mouse_downs(bool pen, bool mouseSource, long contact, long mouseDowns, bool expected)
    {
        Assert.Equal(expected, PenHints.PenArrivesAsMouse(pen, mouseSource, contact, mouseDowns));
        Assert.Contains("Windows Ink", PenHints.PenAsMouseText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PenSourceMode.Win32, PenForLang.Ink.PenSourceKind.Win32Pointer)]
    [InlineData(PenSourceMode.WpfStylus, PenForLang.Ink.PenSourceKind.WpfStylus)]
    [InlineData(PenSourceMode.WpfPointer, PenForLang.Ink.PenSourceKind.WpfStylus)]
    [InlineData(PenSourceMode.Mouse, PenForLang.Ink.PenSourceKind.Mouse)]
    public void Source_mode_maps_to_the_source_kind(PenSourceMode mode, PenForLang.Ink.PenSourceKind kind)
    {
        Assert.Equal(kind, PenSourceFactory.KindFor(mode));
    }
}
