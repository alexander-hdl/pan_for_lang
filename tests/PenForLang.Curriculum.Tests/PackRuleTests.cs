using System.Text;
using System.Text.Json.Nodes;
using PenForLang.Curriculum.Pack;
using PenForLang.Curriculum.Tests.Support;

namespace PenForLang.Curriculum.Tests;

/// <summary>
/// Правила валидатора контент-пакета (T1.12). Главное здесь — пакеты-нарушители: каждый портит фикстуру <c>pack-mini</c>
/// ровно в одном месте, и проверка обязана поймать именно это нарушение (код замечания), а пакет — не загрузиться.
/// </summary>
public sealed class PackRuleTests
{
    private sealed record Case(string Code, Action<PackFixture> Break);

    private static JsonNode Word(JsonNode root, int index) => root["words"]![index]!;

    private static void RemoveClips(PackFixture f, Func<string, bool> predicate) =>
        f.Edit(PackFixture.Audio, n =>
        {
            JsonArray clips = n["clips"]!.AsArray();
            foreach (JsonNode? clip in clips.Where(c => predicate(c!["key"]!.GetValue<string>())).ToList())
            {
                clips.Remove(clip);
            }
        });

    private static JsonNode MediaEntry(JsonNode root, int index) => root["files"]![index]!;

    private static readonly Dictionary<string, Case> Violators = new(StringComparer.Ordinal)
    {
        // --- файлы и формат ---
        ["unknown property"] = new("json.invalid", f => f.Edit(PackFixture.Words1, n => Word(n, 0)["bogus"] = 1)),
        ["missing required property"] = new("json.invalid", f => f.Edit(PackFixture.Words1, n => ((JsonObject)Word(n, 0)).Remove("images"))),
        ["null in non-null field"] = new("json.invalid", f => f.Edit(PackFixture.Words1, n => Word(n, 0)["id"] = null)),
        ["wrong schema"] = new("schema.mismatch", f => f.Edit(PackFixture.Blocks, n => n["schema"] = "pfl.blocks/2")),
        ["listed file missing"] = new("pack.file.missing", f => f.Remove(PackFixture.Traps)),
        ["required file not listed"] = new("pack.file.notListed", f => f.Edit(PackFixture.Manifest, n =>
        {
            JsonArray files = n["files"]!.AsArray();
            files.Remove(files.First(x => x!.GetValue<string>() == "traps.json"));
        })),
        ["no word files"] = new("pack.words.none", f => f.Edit(PackFixture.Manifest, n =>
        {
            JsonArray files = n["files"]!.AsArray();
            files.Remove(files.First(x => x!.GetValue<string>() == "words/*.json"));
        })),

        // --- pack.json ---
        ["pack id differs from directory"] = new("pack.id.mismatch", f => f.Edit(PackFixture.Manifest, n => n["id"] = "other")),
        ["pack id invalid"] = new("pack.id.invalid", f => f.Edit(PackFixture.Manifest, n => n["id"] = "Bad_Id")),
        ["pack version invalid"] = new("pack.version.invalid", f => f.Edit(PackFixture.Manifest, n => n["version"] = "1.3")),
        ["pack accent not in audioAccents"] = new("pack.accent.notAvailable", f => f.Edit(PackFixture.Manifest, n => n["accent"] = "en-US")),
        ["pack style id invalid"] = new("pack.style.invalid", f => f.Edit(PackFixture.Manifest, n => n["styles"]!["teach"] = "Bad Id")),

        // --- блоки ---
        ["block id duplicate"] = new("block.duplicate", f => f.Edit(PackFixture.Blocks, n => n["blocks"]![1]!["id"] = "B1")),
        ["block week duplicate"] = new("block.week.duplicate", f => f.Edit(PackFixture.Blocks, n => n["blocks"]![1]!["nominalWeek"] = 1)),
        ["block kind unknown"] = new("block.kind.unknown", f => f.Edit(PackFixture.Blocks, n => n["blocks"]![0]!["kind"] = "words")),
        ["block letters empty"] = new("block.letters.empty", f => f.Edit(PackFixture.Blocks, n => n["blocks"]![0]!["letters"] = new JsonArray())),
        ["letter introduced twice"] = new("block.letter.duplicate", f => f.Edit(PackFixture.Blocks, n =>
            n["blocks"]![1]!["letters"]!.AsArray().Add(new JsonObject { ["char"] = "a" }))),
        ["letter tag unknown"] = new("block.letter.tag", f => f.Edit(PackFixture.Blocks, n => n["blocks"]![0]!["letters"]![0]!["tag"] = "enemy")),

        // --- слова: буквы по блоку, графемы, сложность ---
        ["word uses letters of a later block"] = new("word.letter.notIntroduced", f => f.Edit(PackFixture.Words3, n => Word(n, 0)["block"] = "B1")),
        ["word in unknown block"] = new("word.block.unknown", f => f.Edit(PackFixture.Words1, n => Word(n, 0)["block"] = "B9")),
        ["multi-letter grapheme not introduced"] = new("word.grapheme.notIntroduced", f => f.Edit(PackFixture.Words1, n =>
        {
            Word(n, 4)["graphemes"] = new JsonArray(
                new JsonObject { ["g"] = "s", ["at"] = new JsonArray(0), ["ph"] = "s" },
                new JsonObject { ["g"] = "at", ["at"] = new JsonArray(1, 2), ["ph"] = "æt" });
        })),
        ["grapheme does not match letters"] = new("word.grapheme.mismatch", f => f.Edit(PackFixture.Words1, n => Word(n, 4)["graphemes"]![0]!["g"] = "x")),
        ["graphemes do not cover the word"] = new("word.grapheme.coverage", f => f.Edit(PackFixture.Words1, n => Word(n, 4)["graphemes"]!.AsArray().RemoveAt(2))),
        ["word text not lowercase latin"] = new("word.text.format", f => f.Edit(PackFixture.Words1, n => Word(n, 4)["text"] = "SAT")),
        ["word id duplicate"] = new("word.duplicate", f => f.Edit(PackFixture.Words1, n => Word(n, 1)["id"] = "at")),
        ["complexity contradicts graphemes"] = new("word.complexity.mismatch", f => f.Edit(PackFixture.Words3, n => Word(n, 1)["complexity"] = "VC")),
        ["complexity unknown"] = new("word.complexity.unknown", f => f.Edit(PackFixture.Words3, n => Word(n, 1)["complexity"] = "XYZ")),
        ["translation missing"] = new("word.translation.missing", f => f.Edit(PackFixture.Words1, n => Word(n, 0)["translation"] = new JsonObject())),
        ["word without audio"] = new("word.audio.missing", f => f.Edit(PackFixture.Words1, n => Word(n, 0)["audio"] = new JsonArray())),
        ["word audio key malformed"] = new("audio.key.format", f => f.Edit(PackFixture.Words1, n => Word(n, 0)["audio"] = new JsonArray("cat.ogg"))),
        ["example audio key malformed"] = new("audio.key.format", f => f.Edit(PackFixture.Words1, n => Word(n, 0)["examples"]![0]!["audio"] = "word/at#v1")),
        ["too many images"] = new("word.images.limit", f => f.Edit(PackFixture.Words1, n =>
            Word(n, 0)["images"] = new JsonArray("media/words/at.svg", "media/words/at.svg", "media/words/at.svg", "media/words/at.svg"))),
        ["too many examples"] = new("word.examples.limit", f => f.Edit(PackFixture.Words1, n =>
        {
            JsonArray examples = Word(n, 0)["examples"]!.AsArray();
            for (int i = 0; i < 3; i++)
            {
                examples.Add(new JsonObject { ["en"] = "x", ["audio"] = "phrase/at-1#v1" });
            }
        })),
        ["minimal pair names unknown word"] = new("word.minimalPair.unknown", f => f.Edit(PackFixture.Words1, n => Word(n, 0)["minimalPairs"] = new JsonArray("zzz"))),

        // --- ловушки ---
        ["trap pair introduced in one block"] = new("traps.pair.sameBlock", f => f.Edit(PackFixture.Traps, n => n["pairsNotInOneBlock"]!.AsArray().Add(new JsonArray("a", "i")))),
        ["trap pair malformed"] = new("traps.pair.malformed", f => f.Edit(PackFixture.Traps, n => n["pairsNotInOneBlock"]!.AsArray().Add(new JsonArray("a")))),

        // --- карточки звука ---
        ["sound card id duplicate"] = new("soundCard.duplicate", f => f.Edit(PackFixture.Cards, n => n["cards"]!.AsArray().Add(n["cards"]![0]!.DeepClone()))),
        ["sound card without graphemes"] = new("soundCard.graphemes.empty", f => f.Edit(PackFixture.Cards, n => n["cards"]![0]!["graphemes"] = new JsonArray())),

        // --- аудио: полнота по каждому audioAccents ---
        ["audio manifest absent"] = new("audio.manifest.missing", f => f.Remove(PackFixture.Audio)),
        ["word clip missing"] = new("audio.clip.missing", f => RemoveClips(f, k => k == "word/at#v1")),
        ["phrase clip missing"] = new("audio.clip.missing", f => RemoveClips(f, k => k == "phrase/at-1#v1")),
        ["phoneme clip missing"] = new("audio.clip.missing", f => RemoveClips(f, k => k.StartsWith("phoneme/ɪ#v", StringComparison.Ordinal))),
        ["letter name clip missing"] = new("audio.clip.missing", f => RemoveClips(f, k => k.StartsWith("letterName/p#v", StringComparison.Ordinal))),
        ["sound card clip missing"] = new("audio.clip.missing", f => RemoveClips(f, k => k == "phoneme/h#v1")),
        ["second accent has no clips"] = new("audio.clip.missing", f => f.Edit(PackFixture.Manifest, n => n["audioAccents"]!.AsArray().Add("en-US"))),
        ["clip listed twice"] = new("audio.clip.duplicate", f => f.Edit(PackFixture.Audio, n => n["clips"]!.AsArray().Add(n["clips"]![0]!.DeepClone()))),

        // --- картинки и media.json (§3.3.1) ---
        ["image not described"] = new("media.entry.missing", f => f.Edit(PackFixture.Media, n => n["files"]!.AsArray().RemoveAt(0))),
        ["mnemonic image not described"] = new("media.entry.missing", f => f.Edit(PackFixture.Words3, n => Word(n, 1)["mnemonic"]!["image"] = "media/mnemonic/other.svg")),
        ["sound card illustration not described"] = new("media.entry.missing", f => f.Edit(PackFixture.Cards, n => n["cards"]![0]!["illustration"] = "media/sound-cards/zzz.svg")),
        ["file described twice"] = new("media.entry.duplicate", f => f.Edit(PackFixture.Media, n => n["files"]!.AsArray().Add(MediaEntry(n, 0).DeepClone()))),
        ["image path escapes root"] = new("media.path.invalid", f => f.Edit(PackFixture.Words1, n => Word(n, 0)["images"] = new JsonArray("../x.svg"))),
        ["image file absent"] = new("media.file.missing", f => f.Remove("media/words/at.svg")),
        ["image content differs from sha256"] = new("media.sha256.mismatch", f => f.Write("media/words/at.svg", Encoding.UTF8.GetBytes("<svg/>"))),
        ["sha256 malformed"] = new("media.sha256.format", f => f.Edit(PackFixture.Media, n => MediaEntry(n, 0)["sha256"] = "ABC")),
        ["origin unknown"] = new("media.origin.unknown", f => f.Edit(PackFixture.Media, n => MediaEntry(n, 0)["origin"] = "web")),
        ["search result without source page"] = new("media.sourcePage.missing", f => f.Edit(PackFixture.Media, n => MediaEntry(n, 0)["origin"] = "perplexity-search")),
        ["retrievedOn not a date"] = new("media.retrievedOn.format", f => f.Edit(PackFixture.Media, n => MediaEntry(n, 0)["retrievedOn"] = "21.12.2026")),
        ["license empty"] = new("media.license.missing", f => f.Edit(PackFixture.Media, n => MediaEntry(n, 0)["license"] = "")),
        ["role unknown"] = new("media.role.unknown", f => f.Edit(PackFixture.Media, n => MediaEntry(n, 0)["role"] = "photo")),
        ["role differs from use"] = new("media.entry.role", f => f.Edit(PackFixture.Media, n => MediaEntry(n, 0)["role"] = "mnemonic")),
        ["entry names another word"] = new("media.entry.target", f => f.Edit(PackFixture.Media, n => MediaEntry(n, 0)["word"] = "zzz")),

        // --- каталог E-кодов ---
        ["exercise code malformed"] = new("exercises.code.format", f => f.Edit(PackFixture.Exercises, n => n["codes"]!.AsArray().Add("X1"))),
        ["exercise code duplicate"] = new("exercises.code.duplicate", f => f.Edit(PackFixture.Exercises, n => n["codes"]!.AsArray().Add("E01"))),
    };

    private static readonly Dictionary<string, Case> Warnings = new(StringComparer.Ordinal)
    {
        ["license unknown is reported"] = new("media.license.unknown", f => f.Edit(PackFixture.Media, n => MediaEntry(n, 0)["license"] = "unknown")),
        ["described but unused file"] = new("media.entry.orphan", f =>
        {
            f.Write("media/words/extra.svg", File.ReadAllBytes(Path.Combine(PackFixture.FixtureDirectory, "media", "words", "at.svg")));
            f.Edit(PackFixture.Media, n =>
            {
                JsonNode entry = MediaEntry(n, 0).DeepClone();
                entry["file"] = "media/words/extra.svg";
                n["files"]!.AsArray().Add(entry);
            });
        }),
        ["clip of an unlisted accent"] = new("audio.accent.unlisted", f => f.Edit(PackFixture.Audio, n => n["clips"]![0]!["accent"] = "en-US")),
        ["exercise catalog not listed"] = new("exercises.catalog.absent", f => f.Edit(PackFixture.Manifest, n =>
        {
            JsonArray files = n["files"]!.AsArray();
            files.Remove(files.First(x => x!.GetValue<string>() == "exercises.json"));
        })),
    };

    public static TheoryData<string> ViolatorNames => new(Violators.Keys);

    public static TheoryData<string> WarningNames => new(Warnings.Keys);

    [Theory]
    [MemberData(nameof(ViolatorNames))]
    public void Violator_IsCaught(string name)
    {
        Case violator = Violators[name];
        PackFixture fixture = PackFixture.Create();
        violator.Break(fixture);

        PackLoadResult result = fixture.Load();

        Assert.Null(result.Pack);
        Assert.Contains(result.Issues, i => i.Severity == PackIssueSeverity.Error && i.Code == violator.Code);
    }

    [Theory]
    [MemberData(nameof(WarningNames))]
    public void Warning_IsReportedButPackStillLoads(string name)
    {
        Case warning = Warnings[name];
        PackFixture fixture = PackFixture.Create();
        warning.Break(fixture);

        PackLoadResult result = fixture.Load();

        Assert.Contains(result.Issues, i => i.Severity == PackIssueSeverity.Warning && i.Code == warning.Code);
        if (warning.Code != "audio.accent.unlisted")
        {
            Assert.NotNull(result.Pack);
        }
    }

    [Fact]
    public void SecondAccent_ReportsMissingClipsOfThatAccentOnly()
    {
        PackFixture fixture = PackFixture.Create();
        fixture.Edit(PackFixture.Manifest, n => n["audioAccents"]!.AsArray().Add("en-US"));

        PackLoadResult result = fixture.Load();

        PackIssue[] missing = [.. result.Errors.Where(i => i.Code == "audio.clip.missing")];
        Assert.NotEmpty(missing);
        Assert.All(missing, i => Assert.Contains("'en-US'", i.Message, StringComparison.Ordinal));
    }

    [Fact]
    public void ExerciseCatalog_AgainstScenarioList_FindsBothDirections()
    {
        PackFixture fixture = PackFixture.Create();
        var scenarios = new HashSet<string>(StringComparer.Ordinal) { "E01", "E02", "E99" };

        PackLoadResult result = fixture.Load(new PackLoadOptions { ScenarioCodes = scenarios });

        Assert.Null(result.Pack);
        Assert.Contains(result.Errors, i => i.Code == "exercises.scenario.missing" && i.Message.Contains("'E03'", StringComparison.Ordinal));
        Assert.Contains(result.Errors, i => i.Code == "exercises.scenario.unknown" && i.Message.Contains("'E99'", StringComparison.Ordinal));
    }

    [Fact]
    public void Issue_CarriesFileAndPlace()
    {
        PackFixture fixture = PackFixture.Create();
        fixture.Edit(PackFixture.Words1, n => Word(n, 0)["translation"] = new JsonObject());

        PackIssue issue = Assert.Single(fixture.Load().Errors, i => i.Code == "word.translation.missing");

        Assert.Equal(PackFixture.Words1, issue.File);
        Assert.Equal("words[0].translation", issue.Path);
    }
}
