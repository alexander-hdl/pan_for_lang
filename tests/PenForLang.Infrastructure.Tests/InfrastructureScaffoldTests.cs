using System.Reflection;

namespace PenForLang.Infrastructure.Tests;

/// <summary>Заготовка Infrastructure (T0.9a): граф ссылок проверяет Architecture.Tests (R5), реализации — T1.x.</summary>
public class InfrastructureScaffoldTests
{
    [Fact]
    public void Assembly_Loads_AndHasNoPublicTypesYet()
    {
        // Страж заготовки: когда появится первая реализация (T1.x), этот тест нужно заменить настоящими.
        Assembly assembly = Assembly.Load("PenForLang.Infrastructure");

        Assert.Equal("PenForLang.Infrastructure", assembly.GetName().Name);
        Assert.Empty(assembly.GetExportedTypes());
    }
}
