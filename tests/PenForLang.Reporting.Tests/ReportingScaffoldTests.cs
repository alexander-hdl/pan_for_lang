using PenForLang.Reporting;

namespace PenForLang.Reporting.Tests;

/// <summary>Заготовка Reporting (T0.9a): сборка не тянет лишнего. Содержательные тесты — T1.41.</summary>
public class ReportingScaffoldTests
{
    [Fact]
    public void Assembly_DoesNotReferenceApplicationOrPlatform()
    {
        // R5: Reporting стоит ниже Application; ссылка вверх — нарушение графа.
        var referenced = typeof(WorksheetDocument).Assembly.GetReferencedAssemblies().Select(a => a.Name).ToList();

        Assert.DoesNotContain("PenForLang.Application", referenced);
        Assert.DoesNotContain("PenForLang.Platform.Windows", referenced);
    }
}
