using PenForLang.Reporting;

namespace PenForLang.Application;

/// <summary>Порт вывода листа в PDF (ARCHITECTURE.md §4.5, §8.3). Реализация <c>PdfWorksheetRenderer</c> — в <c>Infrastructure</c> (PDFsharp).</summary>
public interface IPdfRenderer
{
    /// <summary>Рисует лист в PDF и записывает его в <paramref name="output"/>.</summary>
    Task RenderAsync(WorksheetDocument document, Stream output, CancellationToken ct);
}
