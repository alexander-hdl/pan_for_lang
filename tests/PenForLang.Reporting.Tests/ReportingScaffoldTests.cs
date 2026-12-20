using PenForLang.Reporting;

namespace PenForLang.Reporting.Tests;

/// <summary>Заготовка Reporting (T0.9a): тип листа существует, содержательные тесты — T1.41.</summary>
public class ReportingScaffoldTests
{
    [Fact]
    public void WorksheetDocument_CanBeCreated() => Assert.NotNull(new WorksheetDocument());
}
