using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PenForLang.Core;
using PenForLang.Curriculum.Pack;

namespace PenForLang.Curriculum.Tests.Support;

/// <summary>
/// Копия фикстуры <c>tests/fixtures/pack-mini</c> в памяти, которую тест портит точечно: каждый тест-нарушитель
/// меняет один файл и проверяет, что валидатор ловит именно это нарушение.
/// </summary>
internal sealed class PackFixture
{
    public const string PackDirectory = "packs/pack-mini";
    public const string Words1 = PackDirectory + "/words/block-01.json";
    public const string Words2 = PackDirectory + "/words/block-02.json";
    public const string Words3 = PackDirectory + "/words/block-03.json";
    public const string Phrases = PackDirectory + "/phrases.json";
    public const string Manifest = PackDirectory + "/pack.json";
    public const string Blocks = PackDirectory + "/blocks.json";
    public const string Traps = PackDirectory + "/traps.json";
    public const string Cards = PackDirectory + "/sound-cards.json";
    public const string Media = PackDirectory + "/media.json";
    public const string Exercises = "exercises/catalog.json";
    public const string Audio = "audio/manifest.json";

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly Dictionary<string, byte[]> _files = new(StringComparer.Ordinal);

    private PackFixture()
    {
    }

    public static string FixtureDirectory => Path.Combine(RepoRoot, "tests", "fixtures", "pack-mini");

    private static string RepoRoot
    {
        get
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "PenForLang.sln")))
                {
                    return dir.FullName;
                }
            }

            throw new InvalidOperationException("PenForLang.sln not found.");
        }
    }

    public static PackFixture Create()
    {
        var fixture = new PackFixture();
        string root = FixtureDirectory;
        foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            fixture._files[Path.GetRelativePath(root, file).Replace('\\', '/')] = File.ReadAllBytes(file);
        }

        return fixture;
    }

    public PackFixture Edit(string path, Action<JsonNode> edit)
    {
        JsonNode node = JsonNode.Parse(_files[path])!;
        edit(node);
        _files[path] = Encoding.UTF8.GetBytes(node.ToJsonString(WriteOptions));
        return this;
    }

    public PackFixture Remove(string path)
    {
        Assert.True(_files.Remove(path), $"fixture file '{path}' not found");
        return this;
    }

    public PackFixture ReplaceText(string path, string oldText, string newText)
    {
        string text = Encoding.UTF8.GetString(_files[path]);
        Assert.Contains(oldText, text, StringComparison.Ordinal);
        _files[path] = Encoding.UTF8.GetBytes(text.Replace(oldText, newText, StringComparison.Ordinal));
        return this;
    }

    public PackFixture Write(string path, string content) => Write(path, Encoding.UTF8.GetBytes(content));

    public PackFixture Write(string path, byte[] content)
    {
        _files[path] = content;
        return this;
    }

    public InMemoryContentSource Build()
    {
        var source = new InMemoryContentSource();
        foreach ((string path, byte[] content) in _files)
        {
            source.Add(path, content);
        }

        return source;
    }

    public PackLoadResult Load(PackLoadOptions? options = null) => PackLoader.Load(Build(), PackDirectory, options);
}
