namespace PenForLang.Tools.Cli.Tests;

/// <summary><c>pfl validate</c> на контент-пакете: фикстура <c>pack-mini</c> и её испорченная копия.</summary>
public sealed class PackCommandTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "pfl-pack-tests-" + Guid.NewGuid().ToString("N"));

    public PackCommandTests()
    {
        Directory.CreateDirectory(_temp);
    }

    public void Dispose()
    {
        if (Directory.Exists(_temp))
        {
            Directory.Delete(_temp, recursive: true);
        }
    }

    private static string FixtureRoot
    {
        get
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "PenForLang.sln")))
                {
                    return Path.Combine(dir.FullName, "tests", "fixtures", "pack-mini");
                }
            }

            throw new InvalidOperationException("PenForLang.sln not found.");
        }
    }

    private static (int Code, string Output, string Error) Run(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        int code = PflApp.Run(args, output, error);
        return (code, output.ToString(), error.ToString());
    }

    private string CopyFixture()
    {
        foreach (string file in Directory.EnumerateFiles(FixtureRoot, "*", SearchOption.AllDirectories))
        {
            string destination = Path.Combine(_temp, Path.GetRelativePath(FixtureRoot, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }

        return Path.Combine(_temp, "packs", "pack-mini");
    }

    [Fact]
    public void Validate_accepts_pack_mini()
    {
        (int code, string output, string error) = Run("validate", Path.Combine(FixtureRoot, "packs", "pack-mini"));

        Assert.Equal(0, code);
        Assert.Equal(string.Empty, error);
        Assert.Contains("OK: pack 'pack-mini' 1.3.0: 3 block(s), 30 word(s), 0 warning(s).", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_fails_on_a_broken_pack_and_names_file_and_code()
    {
        string pack = CopyFixture();
        string words = Path.Combine(pack, "words", "block-01.json");
        File.WriteAllText(words, File.ReadAllText(words).Replace("\"complexity\": \"CVC\"", "\"complexity\": \"VC\"", StringComparison.Ordinal));

        (int code, _, string error) = Run("validate", pack);

        Assert.Equal(1, code);
        Assert.Contains("words/block-01.json", error, StringComparison.Ordinal);
        Assert.Contains("[word.complexity.mismatch]", error, StringComparison.Ordinal);
        Assert.Contains("FAILED:", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_fails_when_a_media_file_is_missing()
    {
        string pack = CopyFixture();
        File.Delete(Path.Combine(_temp, "media", "words", "at.svg"));

        (int code, _, string error) = Run("validate", pack);

        Assert.Equal(1, code);
        Assert.Contains("[media.file.missing]", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_prints_warnings_but_succeeds()
    {
        string pack = CopyFixture();
        string media = Path.Combine(pack, "media.json");
        File.WriteAllText(media, File.ReadAllText(media).Replace("\"license\": \"own\"", "\"license\": \"unknown\"", StringComparison.Ordinal));

        (int code, string output, _) = Run("validate", pack);

        Assert.Equal(0, code);
        Assert.Contains("[media.license.unknown]", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_does_not_crash_on_hostile_input()
    {
        string pack = CopyFixture();
        string words = Path.Combine(pack, "words", "block-01.json");
        File.WriteAllText(words, File.ReadAllText(words).Replace("\"word/at#v1\"", "null", StringComparison.Ordinal));
        string manifest = Path.Combine(pack, "pack.json");
        File.WriteAllText(manifest, File.ReadAllText(manifest).Replace("\"media.json\"", "\"media.json\", \"*.json\"", StringComparison.Ordinal));

        (int code, _, string error) = Run("validate", pack);

        Assert.Equal(1, code);
        Assert.Contains("[json.null]", error, StringComparison.Ordinal);
        Assert.Contains("[pack.file.path]", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_rejects_a_pack_outside_a_packs_directory()
    {
        string stray = Path.Combine(_temp, "stray");
        Directory.CreateDirectory(stray);
        File.Copy(Path.Combine(FixtureRoot, "packs", "pack-mini", "pack.json"), Path.Combine(stray, "pack.json"));

        (int code, _, string error) = Run("validate", stray);

        Assert.Equal(2, code);
        Assert.Contains("packs", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_media_path_with_wrong_case_is_missing_on_any_os()
    {
        string pack = CopyFixture();
        string media = Path.Combine(pack, "media.json");
        File.WriteAllText(media, File.ReadAllText(media).Replace("media/words/at.svg", "media/words/At.svg", StringComparison.Ordinal));
        string words = Path.Combine(pack, "words", "block-01.json");
        File.WriteAllText(words, File.ReadAllText(words).Replace("media/words/at.svg", "media/words/At.svg", StringComparison.Ordinal));

        (int code, _, string error) = Run("validate", pack);

        Assert.Equal(1, code);
        Assert.Contains("[media.file.missing]", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_directory_that_is_neither_pack_nor_style_says_so()
    {
        string empty = Path.Combine(_temp, "empty");
        Directory.CreateDirectory(empty);

        (int code, _, string error) = Run("validate", empty);

        Assert.Equal(2, code);
        Assert.Contains("neither a content pack", error, StringComparison.Ordinal);
    }
}
