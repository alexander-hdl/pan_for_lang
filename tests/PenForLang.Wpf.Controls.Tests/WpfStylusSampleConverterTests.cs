using PenForLang.Ink;

namespace PenForLang.Wpf.Controls.Tests;

public class WpfStylusSampleConverterTests
{
    private static WpfStylusPoint P(double x, double y, float pressure = 0.5f, float? tx = null, float? ty = null, bool barrel = false) =>
        new(x, y, pressure, tx, ty, barrel);

    private static PenSample[] Run(
        WpfStylusPoint[] points,
        WpfStylusBatchKind kind,
        double dpi = 1.0,
        double offsetX = 0,
        double offsetY = 0,
        bool inverted = false,
        bool pressure = true,
        long? previous = null,
        long now = 1_000_000)
    {
        var output = new PenSample[points.Length];
        int n = WpfStylusSampleConverter.Convert(points, kind, inverted, pressure, 7, dpi, dpi, offsetX, offsetY, 1000, 800, previous, now, output);
        Assert.Equal(points.Length, n);
        return output;
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    public void Dip_coordinates_are_scaled_once_to_physical_pixels(double dpi)
    {
        PenSample[] samples = Run([P(100, 40)], WpfStylusBatchKind.Move, dpi: dpi);

        Assert.Equal(100 * dpi, samples[0].X, 9);
        Assert.Equal(40 * dpi, samples[0].Y, 9);
    }

    [Fact]
    public void Negative_monitor_origin_cancels_out_through_the_offset()
    {
        // Окно на мониторе левее основного: начало окна на экране (-1920, 0), холст начинается на 100 px правее окна.
        // offset = окно - холст = -100: x холста = dip*dpi + offset.
        PenSample[] samples = Run([P(300, 20)], WpfStylusBatchKind.Move, dpi: 1.25, offsetX: -100, offsetY: -50);

        Assert.Equal((300 * 1.25) - 100, samples[0].X, 9);
        Assert.Equal((20 * 1.25) - 50, samples[0].Y, 9);
    }

    [Fact]
    public void Down_marks_only_the_first_point_and_up_only_the_last()
    {
        PenSample[] down = Run([P(1, 1), P(2, 2), P(3, 3)], WpfStylusBatchKind.Down);
        PenSample[] up = Run([P(1, 1), P(2, 2), P(3, 3)], WpfStylusBatchKind.Up);

        Assert.Equal([PenPhase.Down, PenPhase.Move, PenPhase.Move], down.Select(s => s.Phase));
        Assert.Equal([PenPhase.Move, PenPhase.Move, PenPhase.Up], up.Select(s => s.Phase));
        Assert.All(down, s => Assert.Equal(7u, s.PointerId));
    }

    [Fact]
    public void Hover_has_no_pressure_and_is_not_contact()
    {
        PenSample[] samples = Run([P(5, 5, pressure: 0.9f)], WpfStylusBatchKind.Hover);

        Assert.Equal(PenPhase.Hover, samples[0].Phase);
        Assert.Equal(0f, samples[0].Pressure);
        Assert.False(samples[0].IsContact);
    }

    [Fact]
    public void Pressure_is_passed_clamped_and_substituted_when_the_device_has_none()
    {
        PenSample[] reported = Run([P(1, 1, pressure: 0.25f), P(2, 2, pressure: 1.4f)], WpfStylusBatchKind.Move);
        PenSample[] none = Run([P(1, 1, pressure: 0.99f)], WpfStylusBatchKind.Move, pressure: false);

        Assert.Equal(0.25f, reported[0].Pressure);
        Assert.Equal(1f, reported[1].Pressure);
        Assert.Equal(WpfStylusSampleConverter.DefaultContactPressure, none[0].Pressure);
    }

    [Fact]
    public void Barrel_and_inverted_become_button_flags_and_tilt_is_kept()
    {
        PenSample[] samples = Run([P(1, 1, tx: 12f, ty: -7f, barrel: true), P(2, 2)], WpfStylusBatchKind.Move, inverted: true);

        Assert.Equal(PenButtons.Barrel | PenButtons.Eraser, samples[0].Buttons);
        Assert.Equal(PenButtons.Eraser, samples[1].Buttons);
        Assert.True(samples[0].IsAuxiliary);
        Assert.Equal(12f, samples[0].TiltXDeg);
        Assert.Equal(-7f, samples[0].TiltYDeg);
        Assert.Equal(0f, samples[1].TiltXDeg);
    }

    [Fact]
    public void Batch_points_are_interpolated_between_the_previous_batch_and_the_event()
    {
        PenSample[] samples = Run([P(1, 1), P(2, 2), P(3, 3), P(4, 4)], WpfStylusBatchKind.Move, previous: 1_000, now: 5_000);

        Assert.Equal([2_000L, 3_000L, 4_000L, 5_000L], samples.Select(s => s.TimeUs));
        Assert.All(samples, s => Assert.True((s.Flags & SampleFlags.InterpolatedTime) != 0));
        // Все, кроме последней точки пачки, помечены coalesced.
        Assert.Equal([true, true, true, false], samples.Select(s => (s.Flags & SampleFlags.Coalesced) != 0));
    }

    [Fact]
    public void A_single_point_batch_is_not_coalesced_and_takes_the_event_time()
    {
        PenSample[] samples = Run([P(1, 1)], WpfStylusBatchKind.Move, previous: 1_000, now: 9_000);

        Assert.Equal(9_000, samples[0].TimeUs);
        Assert.Equal(SampleFlags.InterpolatedTime, samples[0].Flags);
    }

    [Fact]
    public void The_first_batch_of_a_stroke_ends_at_the_event_time_with_a_fixed_step()
    {
        PenSample[] samples = Run([P(1, 1), P(2, 2), P(3, 3)], WpfStylusBatchKind.Down, previous: null, now: 100_000);

        long step = WpfStylusSampleConverter.FirstBatchSpacingUs;
        Assert.Equal([100_000 - (2 * step), 100_000 - step, 100_000L], samples.Select(s => s.TimeUs));
    }

    [Fact]
    public void Time_never_goes_backwards_even_if_the_event_clock_is_behind_the_previous_batch()
    {
        PenSample[] samples = Run([P(1, 1), P(2, 2)], WpfStylusBatchKind.Move, previous: 8_000, now: 7_000);

        Assert.All(samples, s => Assert.True(s.TimeUs >= 8_000));
        Assert.True(samples[1].TimeUs >= samples[0].TimeUs);
    }

    [Fact]
    public void Time_is_monotonic_across_many_batches()
    {
        long previous = 0;
        long last = long.MinValue;
        for (int batch = 1; batch <= 50; batch++)
        {
            long now = batch * 4_000L;
            PenSample[] samples = Run([P(batch, 0), P(batch, 1), P(batch, 2)], WpfStylusBatchKind.Move, previous: batch == 1 ? null : previous, now: now);
            foreach (PenSample s in samples)
            {
                Assert.True(s.TimeUs >= last);
                last = s.TimeUs;
            }

            previous = last;
        }
    }

    [Fact]
    public void Points_outside_the_surface_are_clipped()
    {
        PenSample[] samples = Run([P(10, 10), P(2000, 10), P(10, -1)], WpfStylusBatchKind.Move);

        Assert.Equal([false, true, true], samples.Select(s => s.IsClipped));
    }

    [Fact]
    public void An_empty_batch_writes_nothing_and_a_short_output_is_rejected()
    {
        Assert.Equal(0, WpfStylusSampleConverter.Convert([], WpfStylusBatchKind.Move, false, true, 1, 1, 1, 0, 0, 10, 10, null, 0, []));
        Assert.Throws<ArgumentException>(() =>
            WpfStylusSampleConverter.Convert([P(1, 1), P(2, 2)], WpfStylusBatchKind.Move, false, true, 1, 1, 1, 0, 0, 10, 10, null, 0, new PenSample[1]));
    }

    [Theory]
    [InlineData(4500, 100f, 45f)]
    [InlineData(-2000, 100f, -20f)]
    [InlineData(30, 0f, 30f)]
    public void Tilt_is_divided_by_the_resolution_when_there_is_one(int raw, float resolution, float expected)
    {
        Assert.Equal(expected, WpfStylusSampleConverter.TiltDegrees(raw, resolution));
    }

    [Theory]
    [InlineData(100, 50, 100.5, 50.5, false)]
    [InlineData(100, 50, 101.4, 50, false)]
    [InlineData(-1857, 40, 496, 40, true)] // StylusPoint «уехал» относительно положения пера
    [InlineData(100, 50, 100, 53, true)]
    public void Position_fallback_triggers_when_the_tail_point_disagrees_with_the_pen_position(double tx, double ty, double px, double py, bool expected)
    {
        Assert.Equal(expected, WpfStylusSampleConverter.NeedsPositionFallback(tx, ty, px, py));
    }
}
