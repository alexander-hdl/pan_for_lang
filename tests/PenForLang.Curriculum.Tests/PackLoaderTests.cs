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
        Assert.Equal(10, pack.WordFiles.Select(f => f.File.Words.Length).Distinct().Single());
        Assert.NotNull(pack.Audio);
        Assert.Single(pack.SoundCards.Cards);
    }

    [Fact]
    public void PackMini_WordsKeepV13Fields()
    {
        ContentPack pack = PackFixture.Create().Load().Pack!;

        PackWord cat = pack.Words.Single(w => w.Id == "cat");

        Assert.Equal("CVC", cat.Complexity);
        Assert.Single(cat.Images);
        Assert.Single(cat.Examples);
        Assert.NotNull(cat.Mnemonic);
        Assert.Null(pack.Words.Single(w => w.Id == "dog").Mnemonic);
    }

    [Fact]
    public void PackMini_EveryBlockAndWordIsConsistentWithLetterOrder()
    {
        ContentPack pack = PackFixture.Create().Load().Pack!;

        string[] weeks = [.. pack.Blocks.Blocks.OrderBy(b => b.NominalWeek).Select(b => b.Id)];

        Assert.Equal(["B1", "B2", "B3"], weeks);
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
}
