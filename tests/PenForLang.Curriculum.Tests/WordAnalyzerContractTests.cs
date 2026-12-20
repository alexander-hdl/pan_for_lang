using System.Collections.Immutable;
using PenForLang.Core;
using PenForLang.Curriculum;

namespace PenForLang.Curriculum.Tests;

/// <summary>Контракт <see cref="IWordAnalyzer"/>: порт реализуем без Glyphs и результат согласован по длинам.</summary>
public class WordAnalyzerContractTests
{
    private sealed class FakeAnalyzer : IWordAnalyzer
    {
        public WordAnalysis Analyze(StyleId style, string word)
        {
            var letters = word.Select(c => c.ToString()).ToImmutableArray();
            var pairs = Enumerable.Range(0, letters.Length - 1).Select(i => letters[i] + letters[i + 1]).ToImmutableArray();
            return new WordAnalysis(word, style, letters, pairs, pairs.Select(_ => (string?)"JF1").ToImmutableArray(), []);
        }
    }

    [Fact]
    public void Analyze_ReturnsLettersAndPairs()
    {
        IWordAnalyzer analyzer = new FakeAnalyzer();
        WordAnalysis result = analyzer.Analyze(new StyleId("zaner-bloser"), "cat");

        Assert.Equal(["c", "a", "t"], result.Letters);
        Assert.Equal(["ca", "at"], result.Pairs);
        Assert.Equal(result.Pairs.Length, result.JoinFamilies.Length);
    }
}
