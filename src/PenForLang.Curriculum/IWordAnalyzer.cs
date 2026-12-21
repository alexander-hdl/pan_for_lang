using System.Collections.Immutable;
using PenForLang.Core;

namespace PenForLang.Curriculum;

/// <summary>
/// Порт разбора слова по стилю профиля (ARCHITECTURE.md §2.2 и §3.3, A14): буквы, пары, семейства соединений JF
/// и ожидаемые отрывы вычисляет анализатор, а не автор контента. Реализация <c>StyleWordAnalyzer</c> живёт в <c>Glyphs</c> (T1.13).
/// </summary>
public interface IWordAnalyzer
{
    /// <summary>Разбирает слово по правилам стиля.</summary>
    /// <param name="style">Стиль письма профиля.</param>
    /// <param name="word">Слово строчными латинскими буквами.</param>
    WordAnalysis Analyze(StyleId style, string word);
}

/// <summary>Результат разбора слова: производные данные, которые планировщик получает через порт и не задаёт вручную.</summary>
/// <param name="Word">Слово, как оно было передано.</param>
/// <param name="Style">Стиль, по которому выполнен разбор.</param>
/// <param name="Letters">Буквы слова по позициям.</param>
/// <param name="Pairs">Пары соседних букв (<c>Letters.Length − 1</c> элементов).</param>
/// <param name="JoinFamilies">Семейство соединения для каждой пары (<c>JF1</c>…<c>JF9</c>); <c>null</c> — слитного соединения нет.</param>
/// <param name="ExpectedBreaks">Индексы пар, где по правилам стиля ожидается отрыв пера.</param>
public sealed record WordAnalysis(
    string Word,
    StyleId Style,
    ImmutableArray<string> Letters,
    ImmutableArray<string> Pairs,
    ImmutableArray<string?> JoinFamilies,
    ImmutableArray<int> ExpectedBreaks);
