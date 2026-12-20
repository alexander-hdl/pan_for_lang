using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using PenForLang.Core;
using PenForLang.Ink;

namespace PenForLang.Wpf.Controls;

/// <summary>Счётчики источника стилуса WPF для отчёта сеанса (почему точек нет).</summary>
/// <param name="Down">Получено StylusDown.</param>
/// <param name="Move">Получено StylusMove.</param>
/// <param name="Up">Получено StylusUp.</param>
/// <param name="InAir">Получено StylusInAirMove.</param>
/// <param name="OutOfRange">Получено StylusOutOfRange.</param>
/// <param name="DroppedOutsideCanvas">Касаний/наведений отброшено как «вне холста».</param>
/// <param name="DroppedOverButton">Касаний отброшено как «над кнопкой».</param>
/// <param name="DroppedNoSurface">Отброшено, потому что прямоугольник холста ещё не задан.</param>
/// <param name="SamplesEmitted">Выдано точек.</param>
/// <param name="LastSurface">Последний прямоугольник холста (экранные физ. px).</param>
/// <param name="LastPointScreenX">Последняя проверенная точка события, экран, физ. px.</param>
/// <param name="LastPointScreenY">То же по Y.</param>
/// <param name="FallbackBatches">Пачек, где координаты StylusPoint не совпали с положением пера (<c>GetPosition</c>) и взято положение пера.</param>
/// <param name="Subscribed">Подписка на события окна выполнена (источник запущен).</param>
public readonly record struct WpfStylusDiagnostics(
    long Down,
    long Move,
    long Up,
    long InAir,
    long OutOfRange,
    long DroppedOutsideCanvas,
    long DroppedOverButton,
    long DroppedNoSurface,
    long SamplesEmitted,
    PenSurface? LastSurface,
    double LastPointScreenX,
    double LastPointScreenY,
    long FallbackBatches,
    bool Subscribed);

/// <summary>
/// Запасной источник пера на событиях стилуса WPF (ARCHITECTURE.md §7.1, ADR-003): работает и в стеке WISP
/// (<c>DisableStylusAndTouchSupport=false</c>), и в pointer-стеке WPF (<c>EnablePointerSupport=true</c>). Подписывается на
/// <c>PreviewStylus*</c> корня окна и берёт те события, что начались внутри экранного прямоугольника холста
/// (<see cref="SetSurface"/>, как у остальных источников); кнопки интерфейса вне холста работают пером как обычно.
/// События холста помечаются <c>Handled</c>, чтобы касание не продвигалось в мышь.
/// </summary>
/// <remarks>
/// У WPF нет метки времени на каждую точку: время — QPC момента события, точки пачки распределяются равномерно
/// (<see cref="SampleFlags.InterpolatedTime"/>, <see cref="WpfStylusSampleConverter"/>). Должен жить в потоке UI.
/// </remarks>
public sealed class WpfStylusPenSource : IPenInputSource
{
    private readonly UIElement _root;
    private readonly IMonotonicClock _clock;
    private readonly Dictionary<int, long> _lastTimeUs = [];
    private readonly Dictionary<int, (double X, double Y)> _lastPoint = [];
    private PenSample[] _buffer = new PenSample[64];
    private PenDeviceInfo _device = new("WPF stylus", PenSourceKind.WpfStylus, null, null, null, false, PenTimestampKind.Interpolated);
    private PenSurface? _surface;
    private bool _running;
    private bool _subscribed;
    private bool _tiltSeen;
    private bool _pressureSeen;
    private bool _pressureReported = true;
    private string _stylusName = string.Empty;
    private long _down;
    private long _move;
    private long _up;
    private long _inAir;
    private long _outOfRange;
    private long _droppedOutside;
    private long _droppedButton;
    private long _droppedNoSurface;
    private long _emitted;
    private long _fallbackBatches;
    private double _lastScreenX;
    private double _lastScreenY;

    /// <summary>Счётчики для отчёта.</summary>
    public WpfStylusDiagnostics Diagnostics => new(
        _down, _move, _up, _inAir, _outOfRange, _droppedOutside, _droppedButton, _droppedNoSurface, _emitted, _surface, _lastScreenX, _lastScreenY, _fallbackBatches, _subscribed);

    /// <summary>Создаёт источник.</summary>
    /// <param name="root">Окно (или другой корень), на котором слушаются события стилуса.</param>
    /// <param name="clock">Монотонные часы (QPC).</param>
    public WpfStylusPenSource(UIElement root, IMonotonicClock clock)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(clock);
        _root = root;
        _clock = clock;
    }

    /// <inheritdoc />
    public event Action<ReadOnlyMemory<PenSample>>? SamplesReceived;

    /// <inheritdoc />
    public event Action<PenDeviceEvent>? DeviceChanged;

    /// <inheritdoc />
    public PenTimeBase TimeBase => PenTimeBase.MonotonicAbsolute;

    /// <inheritdoc />
    public PenSourceKind Kind => PenSourceKind.WpfStylus;

    /// <inheritdoc />
    public PenDeviceInfo? Device => _device with { Tilt = _tiltSeen };

    /// <summary>Устройство сообщает давление (<c>false</c> — в контакте подставляется 0,5).</summary>
    public bool PressureReported => _pressureReported;

    /// <summary>Сколько пачек стилуса принято холстом.</summary>
    public long BatchesAccepted { get; private set; }

    /// <inheritdoc />
    public void SetSurface(PenSurface surface) => _surface = surface;

    /// <inheritdoc />
    public ValueTask StartAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (_running)
        {
            return ValueTask.CompletedTask;
        }

        _running = true;
        Subscribe();
        DeviceChanged?.Invoke(new PenDeviceEvent(PenDeviceEventKind.Connected, Device));
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask StopAsync()
    {
        _running = false;
        _lastTimeUs.Clear();
        _lastPoint.Clear();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        Unsubscribe();
        GC.SuppressFinalize(this);
    }

    /// <summary>Отключает для элемента (и его потомков) мышиные «улучшения» пера (удержание, флики, обратная связь касания).</summary>
    public static void DisablePenPromotions(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        Stylus.SetIsPressAndHoldEnabled(element, false);
        Stylus.SetIsFlicksEnabled(element, false);
        Stylus.SetIsTapFeedbackEnabled(element, false);
        Stylus.SetIsTouchFeedbackEnabled(element, false);
    }

    private void Subscribe()
    {
        if (_subscribed)
        {
            return;
        }

        DisablePenPromotions(_root);
        _root.StylusDown += OnDown;
        _root.StylusMove += OnMove;
        _root.StylusUp += OnUp;
        _root.StylusInAirMove += OnInAirMove;
        _root.StylusOutOfRange += OnOutOfRange;
        _subscribed = true;
    }

    private void Unsubscribe()
    {
        if (!_subscribed)
        {
            return;
        }

        _root.StylusDown -= OnDown;
        _root.StylusMove -= OnMove;
        _root.StylusUp -= OnUp;
        _root.StylusInAirMove -= OnInAirMove;
        _root.StylusOutOfRange -= OnOutOfRange;
        _subscribed = false;
    }

    private void OnDown(object sender, StylusDownEventArgs e)
    {
        if (!_running || e.StylusDevice is null)
        {
            return;
        }

        _down++;
        if (!IsOverCanvas(e, countDrop: true))
        {
            return;
        }

        if (IsOverButton(e.OriginalSource))
        {
            _droppedButton++;
            return;
        }

        int id = e.StylusDevice.Id;
        _lastTimeUs.Remove(id);
        _lastPoint.Remove(id);
        Process(e, e.StylusDevice, WpfStylusBatchKind.Down);
        _lastTimeUs.TryAdd(id, 0);
        e.Handled = true;
    }

    private void OnMove(object sender, StylusEventArgs e)
    {
        _move++;
        if (_running && e.StylusDevice is { } device && _lastPoint.ContainsKey(device.Id))
        {
            Process(e, device, WpfStylusBatchKind.Move);
            e.Handled = true;
        }
    }

    private void OnUp(object sender, StylusEventArgs e)
    {
        _up++;
        if (_running && e.StylusDevice is { } device && _lastPoint.ContainsKey(device.Id))
        {
            Process(e, device, WpfStylusBatchKind.Up);
            _lastTimeUs.Remove(device.Id);
            _lastPoint.Remove(device.Id);
            e.Handled = true;
        }
    }

    private void OnInAirMove(object sender, StylusEventArgs e)
    {
        _inAir++;
        if (_running && e.StylusDevice is { } device && !_lastPoint.ContainsKey(device.Id) && IsOverCanvas(e, countDrop: false))
        {
            Process(e, device, WpfStylusBatchKind.Hover);
        }
    }

    private void OnOutOfRange(object sender, StylusEventArgs e)
    {
        _outOfRange++;
        if (!_running || e.StylusDevice is not { } device || !_lastPoint.TryGetValue(device.Id, out (double X, double Y) last))
        {
            return;
        }

        // Перо ушло из зоны без StylusUp: закрываем штрих последней известной точкой.
        long now = MonotonicTime.ToMicroseconds(_clock.Ticks, _clock.Frequency);
        long time = Math.Max(now, _lastTimeUs.GetValueOrDefault(device.Id));
        var sample = new PenSample(time, last.X, last.Y, 0f, 0f, 0f, PenPhase.Up, PenButtons.None, SampleFlags.InterpolatedTime, (uint)device.Id);
        _lastTimeUs.Remove(device.Id);
        _lastPoint.Remove(device.Id);
        _buffer[0] = sample;
        SamplesReceived?.Invoke(_buffer.AsMemory(0, 1));
    }

    private bool IsOverCanvas(StylusEventArgs e, bool countDrop)
    {
        if (_surface is not PenSurface surface)
        {
            if (countDrop)
            {
                _droppedNoSurface++;
            }

            return false;
        }

        DpiScale dpi = VisualTreeHelper.GetDpi(_root);
        Point origin = _root.PointToScreen(new Point(0, 0));
        Point p = e.GetPosition(_root);
        double x = origin.X + (p.X * dpi.DpiScaleX) - surface.OriginXPx;
        double y = origin.Y + (p.Y * dpi.DpiScaleY) - surface.OriginYPx;
        _lastScreenX = origin.X + (p.X * dpi.DpiScaleX);
        _lastScreenY = origin.Y + (p.Y * dpi.DpiScaleY);
        bool inside = surface.ContainsSurfacePoint(x, y);
        if (!inside && countDrop)
        {
            _droppedOutside++;
        }

        return inside;
    }

    private static bool IsOverButton(object? source)
    {
        DependencyObject? node = source as DependencyObject;
        while (node is not null)
        {
            if (node is ButtonBase)
            {
                return true;
            }

            node = node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        }

        return false;
    }

    private void Process(StylusEventArgs e, StylusDevice device, WpfStylusBatchKind kind)
    {
        StylusPointCollection collection = e.GetStylusPoints(_root);
        int n = collection.Count;
        if (n == 0)
        {
            return;
        }

        StylusPointDescription description = collection.Description;
        bool pressure = description.HasProperty(StylusPointProperties.NormalPressure);
        bool tilt = description.HasProperty(StylusPointProperties.XTiltOrientation) && description.HasProperty(StylusPointProperties.YTiltOrientation);
        bool barrelProperty = description.HasProperty(StylusPointProperties.BarrelButton);
        float tiltResolutionX = tilt ? description.GetPropertyInfo(StylusPointProperties.XTiltOrientation).Resolution : 0f;
        float tiltResolutionY = tilt ? description.GetPropertyInfo(StylusPointProperties.YTiltOrientation).Resolution : 0f;
        bool barrelByButton = barrelProperty ? false : IsBarrelDown(device);
        UpdateDevice(device, description, pressure, tilt);

        var points = new WpfStylusPoint[n];
        for (int i = 0; i < n; i++)
        {
            StylusPoint sp = collection[i];
            float? tx = null;
            float? ty = null;
            if (tilt)
            {
                tx = WpfStylusSampleConverter.TiltDegrees(sp.GetPropertyValue(StylusPointProperties.XTiltOrientation), tiltResolutionX);
                ty = WpfStylusSampleConverter.TiltDegrees(sp.GetPropertyValue(StylusPointProperties.YTiltOrientation), tiltResolutionY);
            }

            bool barrel = barrelProperty ? sp.GetPropertyValue(StylusPointProperties.BarrelButton) != 0 : barrelByButton;
            points[i] = new WpfStylusPoint(sp.X, sp.Y, sp.PressureFactor, tx, ty, barrel);
        }

        // Координаты StylusPoint берутся из отображения «устройство → экран» самого WPF; в pointer-стеке оно бывает неверным
        // (синтетическое перо и, возможно, часть драйверов). Положение пера (GetPosition) надёжно, поэтому при расхождении
        // последней точки больше допуска пачка заменяется одной точкой в положении пера.
        Point position = e.GetPosition(_root);
        WpfStylusPoint tail = points[n - 1];
        if (WpfStylusSampleConverter.NeedsPositionFallback(tail.XDip, tail.YDip, position.X, position.Y))
        {
            points = [tail with { XDip = position.X, YDip = position.Y }];
            n = 1;
            _fallbackBatches++;
        }

        if (_buffer.Length < n)
        {
            _buffer = new PenSample[n * 2];
        }

        int id = device.Id;
        long now = MonotonicTime.ToMicroseconds(_clock.Ticks, _clock.Frequency);
        long? previous = _lastPoint.ContainsKey(id) && _lastTimeUs.TryGetValue(id, out long t) && t != 0 ? t : null;
        DpiScale dpi = VisualTreeHelper.GetDpi(_root);
        Point origin = _root.PointToScreen(new Point(0, 0));
        PenSurface surface = _surface ?? new PenSurface(origin.X, origin.Y, 0, 0);
        double offsetX = origin.X - surface.OriginXPx;
        double offsetY = origin.Y - surface.OriginYPx;

        int count = WpfStylusSampleConverter.Convert(
            points, kind, device.Inverted, pressure, (uint)id, dpi.DpiScaleX, dpi.DpiScaleY, offsetX, offsetY, surface.WidthPx, surface.HeightPx, previous, now, _buffer);
        if (count == 0)
        {
            return;
        }

        PenSample last = _buffer[count - 1];
        if (kind != WpfStylusBatchKind.Hover)
        {
            _lastTimeUs[id] = last.TimeUs;
            _lastPoint[id] = (last.X, last.Y);
        }

        BatchesAccepted++;
        _emitted += count;
        SamplesReceived?.Invoke(_buffer.AsMemory(0, count));
    }

    private static bool IsBarrelDown(StylusDevice device)
    {
        foreach (StylusButton button in device.StylusButtons)
        {
            if (button.Guid == StylusPointProperties.BarrelButton.Id && button.StylusButtonState == StylusButtonState.Down)
            {
                return true;
            }
        }

        return false;
    }

    private void UpdateDevice(StylusDevice device, StylusPointDescription description, bool pressure, bool tilt)
    {
        _tiltSeen |= tilt;
        _pressureReported = pressure;
        string name = device.Name ?? string.Empty;
        if (_pressureSeen && name == _stylusName)
        {
            return;
        }

        _pressureSeen = true;
        _stylusName = name;
        int? levels = pressure ? description.GetPropertyInfo(StylusPointProperties.NormalPressure).Maximum + 1 : null;
        _device = _device with { Product = name.Length > 0 ? name : "WPF stylus", PressureLevels = levels };
    }
}
