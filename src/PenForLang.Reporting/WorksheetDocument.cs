namespace PenForLang.Reporting;

/// <summary>
/// Модель печатного листа (ARCHITECTURE.md §2.2, §8.3): все виды METHODOLOGY.md §9.5. Рендерится в SVG (<c>SvgWorksheetRenderer</c>) и PDF (<c>IPdfRenderer</c>).
/// </summary>
/// <remarks>
/// TODO(T0.9a): заготовка, нужная порту <c>IPdfRenderer</c>. Состав полей определяет T1.41 (<c>WorksheetBuilder</c>); T0.9a его не вводит.
/// </remarks>
public sealed record WorksheetDocument;
