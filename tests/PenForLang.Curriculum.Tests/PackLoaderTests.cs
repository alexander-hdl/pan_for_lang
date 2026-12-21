using PenForLang.Core;
using PenForLang.Curriculum.Pack;
using PenForLang.Curriculum.Tests.Support;

namespace PenForLang.Curriculum.Tests;

/// <summary>Загрузка фикстуры <c>tests/fixtures/pack-mini</c> (3 блока, 30 слов).</summary>
public sealed class PackLoaderTests
{
    [Fact]
    public void PackMini_LoadsWithoutIssues()
    {
        PackLoadResult result = PackFixture.Create().Load();

        Assert.Empty(result.Issues);
        ContentPack pack = Assert.IsType<ContentPack>(result.Pack);
        Assert.Equal("pack-mini", pack.Manifest.Id);
        Assert.Equal(3, pack.Blocks.Blocks.Length);
        Assert.Equal(30, pack.Words.Count());
        Assert.NotNull(pack.Audio);
    }

    [Fact]
    public void PackMini_WordsKeepV13Fields()
    {
        ContentPack pack = PackFixture.Create().Load().Pack!;

        PackWord cat = pack.Words.Single(w => w.Id == "cat");

        Assert.Equal("CVC", cat.Complexity);
        Assert.Equal(2, cat.Images.Length);
        Assert.Equal(3, cat.Examples.Length);
        Assert.NotNull(cat.Mnemonic);
        Assert.Null(pack.Words.Single(w => w.Id == "map").Mnemonic);
    }

    [Fact]
    public void PackMini_BlockLettersFollowMethodologyOrder()
    {
        ContentPack pack = PackFixture.Create().Load().Pack!;

        PackBlock[] blocks = [.. pack.Blocks.Blocks.OrderBy(b => b.NominalWeek)];

        // М прил. A.1–A.3: блок 1 — a i t n d s; блок 2 — o c k m p (+ графема ck); блок 3 — e h u r.
        Assert.Equal(["B1", "B2", "B3"], blocks.Select(b => b.Id));
        Assert.Equal("aitnds", string.Concat(blocks[0].Letters.Select(l => l.Letter)));
        Assert.Equal("ockmp", string.Concat(blocks[1].Letters.Select(l => l.Letter)));
        Assert.Contains("ck", blocks[1].Graphemes);
        Assert.Equal("ehur", string.Concat(blocks[2].Letters.Select(l => l.Letter)));
    }

    [Fact]
    public void PackMini_CoversTheVarietyOfTheWordTrack()
    {
        ContentPack pack = PackFixture.Create().Load().Pack!;
        PackWord[] words = [.. pack.Words];

        Assert.Contains(words, w => w.Images.Length == 2);
        Assert.Contains(words, w => w.Images.IsEmpty);
        Assert.Contains(words, w => w.Examples.Length is 2 or 3);
        Assert.Contains(words, w => !w.MinimalPairs.IsEmpty);
        Assert.Equal(3, words.Count(w => w.Heart));
        Assert.Contains(words, w => !w.Dictation);
        Assert.Contains(words, w => w.Complexity == "VCC");
        Assert.Equal(2, words.Count(w => w.Mnemonic is not null));
        Assert.Equal(2, pack.SoundCards.Cards.Length);
        Assert.NotNull(pack.Phrases);
    }

    [Fact]
    public void MissingPackJson_IsReportedWithPath()
    {
        PackFixture fixture = PackFixture.Create().Remove(PackFixture.Manifest);

        PackLoadResult result = fixture.Load();

        Assert.Null(result.Pack);
        PackIssue issue = Assert.Single(result.Errors);
        Assert.Equal("file.missing", issue.Code);
        Assert.Equal(PackFixture.Manifest, issue.File);
    }

    [Fact]
    public void TooLargeFile_IsRejected()
    {
        PackFixture fixture = PackFixture.Create().Write(PackFixture.Blocks, new byte[PackLoader.MaxFileBytes + 1]);

        PackLoadResult result = fixture.Load();

        Assert.Contains(result.Errors, i => i.Code == "file.tooLarge");
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("42")]
    [InlineData("null")]
    [InlineData("\"text\"")]
    public void WrongRoot_InAnyPackFile_IsADiagnosticNotAnException(string root)
    {
        string[] files =
        [
            PackFixture.Manifest, PackFixture.Blocks, PackFixture.Words1, PackFixture.Traps, PackFixture.Media,
            PackFixture.Cards, PackFixture.Phrases, PackFixture.Audio, PackFixture.Exercises,
        ];
        foreach (string file in files)
        {
            PackLoadResult result = PackFixture.Create().Write(file, root).Load();

            Assert.Null(result.Pack);
            Assert.Contains(result.Errors, i => i.Code == "json.invalid" && i.File == file);
        }
    }

    [Fact]
    public void UnreadableFile_IsADiagnosticWithoutStackTrace()
    {
        InMemoryContentSource inner = PackFixture.Create().Build();
        var source = new ThrowingSource(inner, PackFixture.Blocks, new IOException("disk gone"));

        PackLoadResult result = PackLoader.Load(source, PackFixture.PackDirectory);

        Assert.Null(result.Pack);
        PackIssue issue = Assert.Single(result.Errors, i => i.Code == "file.unreadable");
        Assert.Equal(PackFixture.Blocks, issue.File);
        Assert.DoesNotContain(" at ", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UnauthorizedMediaFile_IsADiagnostic()
    {
        InMemoryContentSource inner = PackFixture.Create().Build();
        var source = new ThrowingSource(inner, "media/words/at.svg", new UnauthorizedAccessException("denied"));

        PackLoadResult result = PackLoader.Load(source, PackFixture.PackDirectory);

        Assert.Contains(result.Errors, i => i.Code == "file.unreadable");
    }

    private sealed class ThrowingSource(IContentSource inner, string failing, Exception exception) : IContentSource
    {
        public bool Exists(string relativePath) => inner.Exists(relativePath);

        public IReadOnlyList<string> List(string relativeDirectory) => inner.List(relativeDirectory);

        public Stream Open(string relativePath) =>
            relativePath == failing ? throw exception : inner.Open(relativePath);
    }
}
