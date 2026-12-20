namespace PenForLang.Tools.PenProbe.Tests;

public class ProbeClassificationTests
{
    [Theory]
    [InlineData(0x0245u, ProbeMessageKind.PointerUpdate)]
    [InlineData(0x0246u, ProbeMessageKind.PointerDown)]
    [InlineData(0x0247u, ProbeMessageKind.PointerUp)]
    [InlineData(0x0249u, ProbeMessageKind.PointerEnter)]
    [InlineData(0x024Au, ProbeMessageKind.PointerLeave)]
    [InlineData(0x024Cu, ProbeMessageKind.PointerCaptureChanged)]
    [InlineData(0x024Eu, ProbeMessageKind.PointerWheel)]
    [InlineData(0x0238u, ProbeMessageKind.PointerOther)]
    [InlineData(0x024Fu, ProbeMessageKind.PointerOther)]
    [InlineData(0x0200u, ProbeMessageKind.MouseMove)]
    [InlineData(0x0201u, ProbeMessageKind.MouseLeftDown)]
    [InlineData(0x0202u, ProbeMessageKind.MouseLeftUp)]
    [InlineData(0x0119u, ProbeMessageKind.Gesture)]
    [InlineData(0x0240u, ProbeMessageKind.Touch)]
    [InlineData(0x02C0u, ProbeMessageKind.Tablet)]
    [InlineData(0x02CCu, ProbeMessageKind.Tablet)]
    [InlineData(0x02DFu, ProbeMessageKind.Tablet)]
    [InlineData(0x02E0u, ProbeMessageKind.Other)]
    [InlineData(0x02BFu, ProbeMessageKind.Other)]
    [InlineData(0x000Fu, ProbeMessageKind.Other)]
    public void Messages_are_classified(uint message, ProbeMessageKind expected)
    {
        Assert.Equal(expected, ProbeClassification.Classify(message));
    }

    [Theory]
    [InlineData(0xFF515700u, MouseOrigin.Pen)]
    [InlineData(0xFF515701u, MouseOrigin.Pen)]
    [InlineData(0xFF515780u, MouseOrigin.Touch)]
    [InlineData(0xFF5157FFu, MouseOrigin.Touch)]
    [InlineData(0x00000000u, MouseOrigin.Mouse)]
    [InlineData(0xFF515600u, MouseOrigin.Mouse)]
    [InlineData(0xFE515700u, MouseOrigin.Mouse)]
    public void Extra_info_tells_pen_touch_and_mouse_apart(uint extra, MouseOrigin expected)
    {
        Assert.Equal(expected, ProbeClassification.OriginOf((nint)(int)extra));
        Assert.Equal(expected != MouseOrigin.Mouse, ProbeClassification.IsPenOrTouchOrigin((nint)(int)extra));
    }

    [Fact]
    public void Extra_info_with_the_signature_in_a_64bit_value_is_recognised()
    {
        Assert.Equal(MouseOrigin.Pen, ProbeClassification.OriginOf(unchecked((nint)0x00000000FF515700L)));
    }

    [Fact]
    public void Pointer_id_and_flags_come_from_wparam()
    {
        nint wParam = (nint)((0x4u << 16) | 0x1234u);

        Assert.Equal(0x1234u, ProbeClassification.PointerIdOf(wParam));
        Assert.Equal(0x4u, ProbeClassification.PointerFlagsOf(wParam));
        Assert.True((ProbeClassification.PointerFlagsOf(wParam) & ProbeClassification.PointerFlagInContact) != 0);
    }

    [Theory]
    [InlineData(3u, "PT_PEN")]
    [InlineData(2u, "PT_TOUCH")]
    [InlineData(4u, "PT_MOUSE")]
    [InlineData(5u, "PT_TOUCHPAD")]
    [InlineData(1u, "PT_POINTER")]
    [InlineData(9u, "PT_9")]
    public void Pointer_types_have_names(uint type, string name)
    {
        Assert.Equal(name, ProbeClassification.PointerTypeName(type));
    }

    [Fact]
    public void Pointer_and_mouse_groups_are_disjoint()
    {
        foreach (ProbeMessageKind kind in Enum.GetValues<ProbeMessageKind>())
        {
            Assert.False(ProbeClassification.IsPointerMessage(kind) && ProbeClassification.IsMouseMessage(kind));
        }

        Assert.True(ProbeClassification.IsPointerMessage(ProbeMessageKind.PointerWheel));
        Assert.False(ProbeClassification.IsPointerMessage(ProbeMessageKind.MouseMove));
    }
}

public class ProbeStatsTests
{
    [Fact]
    public void Counters_and_verdict_for_a_pen_delivered_as_wm_pointer()
    {
        var stats = new ProbeStats();
        stats.RecordMessage(ProbeMessageKind.PointerUpdate, 0x245);
        stats.RecordPointer(ProbeClassification.PointerTypePen, inContact: true, penInfoAvailable: true, pressure: 700);
        stats.RecordPointer(ProbeClassification.PointerTypePen, inContact: false, penInfoAvailable: true, pressure: 0);

        Assert.Equal(1, stats.Count(ProbeMessageKind.PointerUpdate));
        Assert.Equal(2, stats.PointerOfType(ProbeClassification.PointerTypePen));
        Assert.Equal(1, stats.PointerInContact);
        Assert.Equal(700u, stats.MaxPressure);
        Assert.Contains(stats.Verdict(), l => l.Contains("WM_POINTER", StringComparison.Ordinal) && l.Contains("pressure available", StringComparison.Ordinal));
    }

    [Fact]
    public void A_pen_that_arrives_only_as_pen_born_mouse_is_reported()
    {
        var stats = new ProbeStats();
        stats.RecordMessage(ProbeMessageKind.MouseMove, 0x200);
        stats.RecordMouse(MouseOrigin.Pen);

        Assert.Contains(stats.Verdict(), l => l.Contains("only as MOUSE", StringComparison.Ordinal));
        Assert.Equal(1, stats.MouseFrom(MouseOrigin.Pen));
    }

    [Fact]
    public void A_plain_mouse_and_an_empty_run_get_their_own_verdicts_and_tablet_messages_are_counted_per_code()
    {
        var plain = new ProbeStats();
        plain.RecordMouse(MouseOrigin.Mouse);
        Assert.Contains(plain.Verdict(), l => l.Contains("looks like a mouse", StringComparison.Ordinal));

        var empty = new ProbeStats();
        Assert.Contains(empty.Verdict(), l => l.Contains("Nothing arrived", StringComparison.Ordinal));

        var tablet = new ProbeStats();
        tablet.RecordMessage(ProbeMessageKind.Tablet, 0x02CC);
        tablet.RecordMessage(ProbeMessageKind.Tablet, 0x02CC);
        Assert.Equal(2, tablet.TabletMessages);
        Assert.Contains("0x02CC: 2", tablet.BuildSummary("t"), StringComparison.Ordinal);
    }
}

public class ProbeOptionsTests
{
    [Fact]
    public void Defaults_are_plain_twenty_seconds()
    {
        ProbeOptions o = ProbeOptions.Parse([]);

        Assert.False(o.EnableMouseInPointer);
        Assert.False(o.Suppress);
        Assert.Equal(20, o.Seconds);
        Assert.Null(o.MonitorIndex);
        Assert.Empty(o.UnknownArguments);
    }

    [Fact]
    public void Flags_are_parsed_and_bad_values_are_reported()
    {
        ProbeOptions o = ProbeOptions.Parse(["--plain", "--enable-mouse-in-pointer", "--suppress", "--seconds", "3.5", "--monitor", "2", "--report-dir", "r", "--out", "x.jsonl"]);

        Assert.True(o.EnableMouseInPointer);
        Assert.True(o.Suppress);
        Assert.Equal(3.5, o.Seconds);
        Assert.Equal(2, o.MonitorIndex);
        Assert.Equal("r", o.ReportDirectory);
        Assert.Equal("x.jsonl", o.OutPath);
        Assert.Empty(o.UnknownArguments);

        ProbeOptions bad = ProbeOptions.Parse(["--seconds", "-1", "--monitor", "0", "--bogus"]);
        Assert.Equal(20, bad.Seconds);
        Assert.Null(bad.MonitorIndex);
        Assert.Equal(["--seconds", "-1", "--monitor", "0", "--bogus"], bad.UnknownArguments);
    }
}
