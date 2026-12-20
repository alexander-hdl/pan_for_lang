using PenForLang.Tools.PenProbeWpf;

namespace PenForLang.Tools.PenProbeWpf.Tests;

public class WpfProbeOptionsTests
{
    [Fact]
    public void Defaults_keep_wpf_stylus_on_for_15_seconds()
    {
        WpfProbeOptions o = WpfProbeOptions.Parse([]);
        Assert.False(o.DisableStylus);
        Assert.False(o.PointerStack);
        Assert.Null(o.MouseInPointer);
        Assert.Equal(15, o.Seconds);
    }

    [Fact]
    public void Shortcut_arguments_are_parsed()
    {
        WpfProbeOptions o = WpfProbeOptions.Parse(["--wpf", "--wpf-disable-stylus", "--wpf-pointer", "--mip", "off", "--seconds", "7", "--monitor", "2", "--bogus"]);
        Assert.True(o.DisableStylus);
        Assert.True(o.PointerStack);
        Assert.False(o.MouseInPointer);
        Assert.Equal(7, o.Seconds);
        Assert.Equal(2, o.MonitorIndex);
        Assert.Equal(["--bogus"], o.UnknownArguments);
    }
}
