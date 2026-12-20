namespace PenForLang.Platform.Windows.Tests;

public class PenHookLevelsTests
{
    [Theory]
    [InlineData("hwnd", PenHookLevel.HwndHook)]
    [InlineData("FILTER", PenHookLevel.ThreadFilter)]
    [InlineData("Subclass", PenHookLevel.Subclass)]
    [InlineData("getmessage", PenHookLevel.GetMessageHook)]
    public void Known_names_parse(string text, PenHookLevel expected)
    {
        Assert.True(PenHookLevels.TryParse(text, out PenHookLevel level));
        Assert.Equal(expected, level);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("wndproc")]
    public void Unknown_names_are_rejected_and_fall_back_to_the_hwnd_hook(string? text)
    {
        Assert.False(PenHookLevels.TryParse(text, out PenHookLevel level));
        Assert.Equal(PenHookLevel.HwndHook, level);
    }

    [Fact]
    public void Hwnd_level_is_not_a_tap()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MessageTap(PenHookLevel.HwndHook, 0, (_, _, _, _) => false));
    }
}
