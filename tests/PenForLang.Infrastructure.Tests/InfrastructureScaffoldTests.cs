using System.Reflection;

namespace PenForLang.Infrastructure.Tests;

/// <summary>Заготовка Infrastructure (T0.9a): сборка собирается и загружается; граф ссылок проверяет Architecture.Tests (R5), реализации — T1.x.</summary>
public class InfrastructureScaffoldTests
{
    [Fact]
    public void Assembly_Loads()
    {
        Assembly assembly = Assembly.Load("PenForLang.Infrastructure");

        Assert.Equal("PenForLang.Infrastructure", assembly.GetName().Name);
    }
}
