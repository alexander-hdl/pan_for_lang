namespace PenForLang.App.Wpf.StylusTests;

/// <summary>Обычные (не Interactive) тесты выбора стека: без окон и без синтетического пера.</summary>
public class StylusStackSelectorTests
{
    [Theory]
    [InlineData("wisp", true)]
    [InlineData("WISP", true)]
    [InlineData("pointer", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsWisp_recognises_only_wisp_case_insensitively(string? value, bool expected)
    {
        Assert.Equal(expected, StylusStackSelector.IsWisp(value));
    }

    [Fact]
    public void SourceFor_maps_stack_to_wpf_input_source()
    {
        Assert.Equal("wpf-stylus", StylusStackSelector.SourceFor(wisp: true));
        Assert.Equal("wpf-pointer", StylusStackSelector.SourceFor(wisp: false));
    }
}
