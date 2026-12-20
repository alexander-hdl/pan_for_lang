using System.Collections.Immutable;
using PenForLang.Core;
using PenForLang.Curriculum;

namespace PenForLang.Curriculum.Tests;

/// <summary>
/// Контракт <see cref="WordAnalysis"/>: инвариант согласованности длин, который обязан соблюдать любой <see cref="IWordAnalyzer"/>.
/// Тест доказывает, что проверка ловит нарушение (реализация T1.13 подключит её к <c>StyleWordAnalyzer</c>).
/// </summary>
public class WordAnalyzerContractTests
{
    private static bool IsConsistent(WordAnalysis a) =>
        a.Pairs.Length == Math.Max(a.Letters.Length - 1, 0)
        && a.JoinFamilies.Length == a.Pairs.Length
        && a.ExpectedBreaks.All(i => i >= 0 && i < a.Pairs.Length);

    private static WordAnalysis Cat(ImmutableArray<int> breaks, ImmutableArray<string?> families) =>
        new("cat", new StyleId("zaner-bloser"), ["c", "a", "t"], ["ca", "at"], families, breaks);

    [Fact]
    public void ConsistentAnalysis_Passes() =>
        Assert.True(IsConsistent(Cat([1], ["JF1", null])));

    [Fact]
    public void BreakIndexOutsidePairs_IsCaught() =>
        Assert.False(IsConsistent(Cat([2], ["JF1", null])));

    [Fact]
    public void FamiliesNotMatchingPairs_AreCaught() =>
        Assert.False(IsConsistent(Cat([], ["JF1"])));
}
