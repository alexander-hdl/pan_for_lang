using PenForLang.Ink;

namespace PenForLang.Wpf.Controls;

/// <summary>Вид пачки событий стилуса WPF.</summary>
public enum WpfStylusBatchKind
{
    /// <summary>Перо в воздухе (<c>StylusInAirMove</c>).</summary>
    Hover,

    /// <summary>Касание (<c>StylusDown</c>): первая точка — <see cref="PenPhase.Down"/>.</summary>
    Down,

    /// <summary>Движение в контакте (<c>StylusMove</c>).</summary>
    Move,

    /// <summary>Отрыв (<c>StylusUp</c>): последняя точка — <see cref="PenPhase.Up"/>.</summary>
    Up,
}

/// <summary>Одна точка пачки стилуса WPF, уже прочитанная из <c>StylusPoint</c> (чистая структура для тестов без WPF-ввода).</summary>
/// <param name="XDip">X в DIP относительно элемента, у которого запрошены точки (корень окна).</param>
/// <param name="YDip">Y в DIP относительно того же элемента.</param>
/// <param name="PressureFactor">Давление 0..1 (<c>PressureFactor</c>); значение по умолчанию WPF для устройств без давления не отличимо — смотри флаг пачки.</param>
/// <param name="TiltXDeg">Наклон по X, градусы (<c>null</c>, если устройство не сообщает).</param>
/// <param name="TiltYDeg">Наклон по Y, градусы (<c>null</c>, если устройство не сообщает).</param>
/// <param name="Barrel">Нажата барабанная кнопка в этой точке.</param>
public readonly record struct WpfStylusPoint(double XDip, double YDip, float PressureFactor, float? TiltXDeg, float? TiltYDeg, bool Barrel);

/// <summary>
/// Чистое преобразование пачки точек стилуса WPF в <see cref="PenSample"/> (ARCHITECTURE.md §7.1, запасной источник ADR-003).
/// Координаты: DIP × DPI-масштаб = физические px от начала элемента; плюс смещение «начало элемента на экране минус начало холста
/// на экране» — получаются физические px от левого верхнего угла холста (единственное масштабирование, A12; то же число,
/// что даёт <c>PointToScreen</c> минус начало холста; отрицательное начало монитора сокращается). Время: у WPF нет метки на точку, поэтому точки пачки
/// равномерно распределяются между временем предыдущей пачки и моментом события.
/// </summary>
public static class WpfStylusSampleConverter
{
    /// <summary>Шаг по времени между точками первой пачки штриха (нет предыдущей пачки), мкс.</summary>
    public const long FirstBatchSpacingUs = 4000;

    /// <summary>Давление контакта у устройства, которое его не сообщает.</summary>
    public const float DefaultContactPressure = 0.5f;

    /// <summary>
    /// Преобразует пачку.
    /// </summary>
    /// <param name="points">Точки пачки в хронологическом порядке.</param>
    /// <param name="kind">Вид пачки.</param>
    /// <param name="inverted">Перо перевёрнуто (ластик).</param>
    /// <param name="pressureReported">Устройство сообщает давление.</param>
    /// <param name="pointerId">Идентификатор указателя (<c>StylusDevice.Id</c>).</param>
    /// <param name="dpiScaleX">Физических px в DIP по X.</param>
    /// <param name="dpiScaleY">Физических px в DIP по Y.</param>
    /// <param name="offsetXPx">Смещение по X: начало элемента на экране минус начало холста на экране, px.</param>
    /// <param name="offsetYPx">Смещение по Y, px.</param>
    /// <param name="surfaceWidthPx">Ширина холста, px (для признака Clipped).</param>
    /// <param name="surfaceHeightPx">Высота холста, px.</param>
    /// <param name="previousTimeUs">Время последней точки предыдущей пачки (мкс), <c>null</c> — у штриха это первая пачка.</param>
    /// <param name="nowUs">Момент события, мкс.</param>
    /// <param name="output">Куда писать; не короче <paramref name="points"/>.</param>
    /// <returns>Число записанных точек.</returns>
    public static int Convert(
        ReadOnlySpan<WpfStylusPoint> points,
        WpfStylusBatchKind kind,
        bool inverted,
        bool pressureReported,
        uint pointerId,
        double dpiScaleX,
        double dpiScaleY,
        double offsetXPx,
        double offsetYPx,
        double surfaceWidthPx,
        double surfaceHeightPx,
        long? previousTimeUs,
        long nowUs,
        Span<PenSample> output)
    {
        int n = points.Length;
        if (n == 0)
        {
            return 0;
        }

        if (output.Length < n)
        {
            throw new ArgumentException("Output is shorter than the input.", nameof(output));
        }

        bool contact = kind != WpfStylusBatchKind.Hover;
        for (int i = 0; i < n; i++)
        {
            WpfStylusPoint p = points[i];
            long time = TimeOf(i, n, previousTimeUs, nowUs);
            double x = (p.XDip * dpiScaleX) + offsetXPx;
            double y = (p.YDip * dpiScaleY) + offsetYPx;

            PenPhase phase = kind switch
            {
                WpfStylusBatchKind.Hover => PenPhase.Hover,
                WpfStylusBatchKind.Down => i == 0 ? PenPhase.Down : PenPhase.Move,
                WpfStylusBatchKind.Up => i == n - 1 ? PenPhase.Up : PenPhase.Move,
                _ => PenPhase.Move,
            };

            float pressure = !contact ? 0f : pressureReported ? Math.Clamp(p.PressureFactor, 0f, 1f) : DefaultContactPressure;
            PenButtons buttons = (p.Barrel ? PenButtons.Barrel : PenButtons.None) | (inverted ? PenButtons.Eraser : PenButtons.None);
            SampleFlags flags = SampleFlags.InterpolatedTime;
            if (n > 1 && i < n - 1)
            {
                flags |= SampleFlags.Coalesced;
            }

            if (x < 0 || y < 0 || x > surfaceWidthPx || y > surfaceHeightPx)
            {
                flags |= SampleFlags.Clipped;
            }

            output[i] = new PenSample(time, x, y, pressure, p.TiltXDeg ?? 0f, p.TiltYDeg ?? 0f, phase, buttons, flags, pointerId);
        }

        return n;
    }

    /// <summary>
    /// Время i-й из n точек: между <paramref name="previousTimeUs"/> (исключая) и <paramref name="nowUs"/> (последняя точка = момент
    /// события) равномерно; для первой пачки — с шагом <see cref="FirstBatchSpacingUs"/> назад от момента события.
    /// Результат неубывающий и не раньше предыдущей пачки.
    /// </summary>
    public static long TimeOf(int index, int count, long? previousTimeUs, long nowUs)
    {
        if (previousTimeUs is not long prev)
        {
            return nowUs - ((count - 1 - index) * FirstBatchSpacingUs);
        }

        long end = Math.Max(nowUs, prev);
        return prev + ((end - prev) * (index + 1) / count);
    }

    /// <summary>Допуск расхождения последней точки пачки и положения пера, DIP.</summary>
    public const double PositionToleranceDip = 1.5;

    /// <summary>Нужно ли заменить пачку одной точкой в положении пера: координаты StylusPoint разошлись с <c>GetPosition</c>.</summary>
    public static bool NeedsPositionFallback(double tailXDip, double tailYDip, double positionXDip, double positionYDip) =>
        Math.Abs(tailXDip - positionXDip) > PositionToleranceDip || Math.Abs(tailYDip - positionYDip) > PositionToleranceDip;

    /// <summary>Наклон в градусах из «сырого» значения свойства и его разрешения (единиц на градус); 0 или меньше — значение уже в градусах.</summary>
    public static float TiltDegrees(int raw, float resolution) => resolution > 0f ? raw / resolution : raw;
}
