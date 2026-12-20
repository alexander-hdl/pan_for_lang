using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Threading;
using PenForLang.Ink;
using PenForLang.Platform.Windows;
using PenForLang.Platform.Windows.Native;
using PenForLang.Wpf.Controls;

namespace PenForLang.App.Wpf.StylusTests;

/// <summary>
/// Interactive (ARCHITECTURE.md §10.1): синтетическое перо (<c>InjectSyntheticPointerInput</c>, PT_PEN) против настоящего
/// <see cref="LessonWindow"/> с <c>WpfStylusPenSource</c>. Стек WPF — процессный переключатель, поэтому за один запуск проверяется один стек:
/// по умолчанию pointer (<c>EnablePointerSupport=true</c>); <c>PFL_STYLUS_STACK=wisp</c> — WISP. Запускать дважды:
/// <c>dotnet test --filter-trait "Category=Interactive"</c> и то же с <c>PFL_STYLUS_STACK=wisp</c>. Окно ставится на неосновной монитор
/// (тест «secondary», если он есть) или на основной.
/// </summary>
[Trait("Category", "Interactive")]
public class SyntheticStylusInteractiveTests
{
    private const int Moves = 30;
    private static readonly bool Wisp = string.Equals(Environment.GetEnvironmentVariable("PFL_STYLUS_STACK"), "wisp", StringComparison.OrdinalIgnoreCase);

    static SyntheticStylusInteractiveTests()
    {
        AppContext.SetSwitch(AppOptions.DisableStylusSwitch, false);
        AppContext.SetSwitch(AppOptions.EnablePointerSupportSwitch, !Wisp);
    }

    [Fact]
    public void Stroke_on_a_secondary_monitor_reaches_the_wpf_stylus_source()
    {
        IReadOnlyList<MonitorDescription> monitors = PenMonitorLocator.EnumerateMonitors();
        int index = monitors.ToList().FindIndex(m => m.BoundsPx.Left != 0 || m.BoundsPx.Top != 0);
        if (index < 0)
        {
            Assert.Skip("No secondary monitor in this system.");
        }

        RunStroke(index + 1);
    }

    [Fact]
    public void Stroke_on_the_primary_monitor_reaches_the_wpf_stylus_source()
    {
        IReadOnlyList<MonitorDescription> monitors = PenMonitorLocator.EnumerateMonitors();
        int index = monitors.ToList().FindIndex(m => m.BoundsPx.Left == 0 && m.BoundsPx.Top == 0);
        if (index < 0)
        {
            Assert.Skip("No primary monitor found.");
        }

        RunStroke(index + 1);
    }

    private static void RunStroke(int monitorNumber)
    {
        using SyntheticPenInjector? injector = SyntheticPenInjector.TryCreate(out int error);
        if (injector is null)
        {
            Assert.Skip($"Synthetic pointer device is unavailable (Win32 error {error}).");
        }

        var received = new ConcurrentQueue<PenSample>();
        long wpfStylusDown = 0;
        long wpfStylusMove = 0;
        long wpfMouseDown = 0;
        string uiErrors = string.Empty;
        LessonWindow? window = null;
        Dispatcher? dispatcher = null;
        var ready = new ManualResetEventSlim();
        Exception? uiFailure = null;
        var thread = new Thread(() =>
        {
            try
            {
                string source = Wisp ? "wpf-stylus" : "wpf-pointer";
                AppOptions options = AppOptions.Parse(["--windowed", "--monitor", monitorNumber.ToString(System.Globalization.CultureInfo.InvariantCulture), "--source", source]);
                window = new LessonWindow(options);
                window.Host.SamplesReceived += batch =>
                {
                    foreach (PenSample sample in batch.Span)
                    {
                        received.Enqueue(sample);
                    }
                };
                window.PreviewStylusDown += (_, _) => Interlocked.Increment(ref wpfStylusDown);
                window.PreviewStylusMove += (_, _) => Interlocked.Increment(ref wpfStylusMove);
                window.PreviewMouseDown += (_, _) => Interlocked.Increment(ref wpfMouseDown);
                Dispatcher.CurrentDispatcher.UnhandledException += (_, args) =>
                {
                    uiErrors += args.Exception + " | ";
                    args.Handled = true;
                };
                window.Show();
                dispatcher = Dispatcher.CurrentDispatcher;
                ready.Set();
                Dispatcher.Run();
            }
            catch (Exception ex)
            {
                uiFailure = ex;
                ready.Set();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(ready.Wait(15000), "UI thread did not start.");
        Assert.Null(uiFailure);

        try
        {
            PenSurface surface = WaitForStableSurface(window!, dispatcher!);

            double cx = surface.OriginXPx + (surface.WidthPx / 2);
            double cy = surface.OriginYPx + (surface.HeightPx / 2);
            var probe = new NativePoint { X = (int)cx, Y = (int)cy };
            nint top = NativeMethods.GetAncestor(NativeMethods.WindowFromPoint(probe), NativeConstants.GaRoot);
            nint handle = dispatcher!.Invoke(() => new System.Windows.Interop.WindowInteropHelper(window!).Handle);
            if (top != handle)
            {
                Assert.Skip("Another window covers the injection point; run on an idle desktop.");
            }

            int x0 = (int)cx - 100;
            int y0 = (int)cy;
            bool injected = injector.Hover(x0, y0);
            injected &= injector.Hover(x0 + 1, y0);
            Thread.Sleep(20);
            injected &= injector.Down(x0, y0, pressure: 100);
            for (int i = 1; i <= Moves; i++)
            {
                Thread.Sleep(8);
                injected &= injector.Move(x0 + (i * 6), y0 + (i * 2), pressure: (uint)(100 + (i * 800 / Moves)));
            }

            Thread.Sleep(8);
            injected &= injector.Up(x0 + (Moves * 6), y0 + (Moves * 2));
            if (!injected)
            {
                Assert.Skip($"Pointer injection was refused (Win32 error {injector.LastError}).");
            }

            Thread.Sleep(500);
            PenSample[] all = [.. received];
            WpfStylusDiagnostics? diag = dispatcher.Invoke(() => window!.Host.StylusDiagnostics);
            string context = $"stack={(Wisp ? "WISP" : "pointer")} surface={surface} diag={diag} wpfStylusDown={wpfStylusDown} wpfStylusMove={wpfStylusMove} wpfMouseDown={wpfMouseDown} uiErrors={uiErrors} loaded={dispatcher.Invoke(() => window!.IsLoaded)} errs={dispatcher.Invoke(() => string.Join("|", window!.Host.Errors))}";

            context += " first=" + string.Join(" ; ", all.Where(p => p.IsContact).Take(40).Select(p => $"{p.Phase} {p.X:0.#},{p.Y:0.#} ")) + $" last={all[^1].Phase} {all[^1].X:0.#},{all[^1].Y:0.#} n={all.Length} expectedDown=({cxExpected(surface)})";
            Assert.True(all.Length > 0, "No samples reached the source. " + context);
            PenSample[] contact = [.. all.Where(p => p.IsContact)];
            Assert.True(contact.Length >= Moves / 2, $"Too few contact samples ({contact.Length}). " + context);
            Assert.Equal(PenPhase.Down, contact[0].Phase);
            Assert.Equal(PenPhase.Up, contact[^1].Phase);
            Assert.Contains(contact, p => p.Pressure > 0.2f);
            Assert.All(contact.Skip(1), (p, _) => Assert.NotEqual(PenPhase.Down, p.Phase));
            for (int i = 1; i < all.Length; i++)
            {
                Assert.True(all[i].TimeUs >= all[i - 1].TimeUs, "Time went backwards. " + context);
            }

            // Координаты: относительно холста, физические px (допуск ±2 px; последний штрих до отрыва).
            double expectedX = x0 - surface.OriginXPx;
            double expectedY = y0 - surface.OriginYPx;
            Assert.True(contact[0].X >= expectedX - 2 && contact[0].X <= expectedX + 2, "Out of range: " + context);
            Assert.True(contact[0].Y >= expectedY - 2 && contact[0].Y <= expectedY + 2, "Out of range: " + context);
            PenSample last = contact[^1];
            Assert.True(last.X >= expectedX + (Moves * 6) - 2 && last.X <= expectedX + (Moves * 6) + 2, "Out of range: " + context);
            Assert.True(last.Y >= expectedY + (Moves * 2) - 2 && last.Y <= expectedY + (Moves * 2) + 2, "Out of range: " + context);
        }
        finally
        {
            dispatcher?.InvokeShutdown();
            thread.Join(5000);
        }
    }

    private static string cxExpected(PenSurface s) => $"{s.WidthPx / 2 - 100:0},{s.HeightPx / 2:0}";

    private static PenSurface WaitForStableSurface(LessonWindow window, Dispatcher dispatcher)
    {
        PenSurface? previous = null;
        int stable = 0;
        for (int i = 0; i < 150; i++)
        {
            Thread.Sleep(100);
            PenSurface? current = dispatcher.Invoke(() => window.Host.Surface);
            if (current is not null && current == previous)
            {
                if (++stable >= 5)
                {
                    return current.Value;
                }
            }
            else
            {
                stable = 0;
            }

            previous = current;
        }

        throw new InvalidOperationException("The canvas surface never became stable.");
    }
}
