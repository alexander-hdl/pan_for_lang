using System.Text;
using System.Text.Json.Nodes;
using PenForLang.Curriculum.Pack;
using PenForLang.Curriculum.Tests.Support;

namespace PenForLang.Curriculum.Tests;

/// <summary>
/// Правила валидатора контент-пакета (T1.12). Главное здесь — пакеты-нарушители: каждый портит фикстуру <c>pack-mini</c>
/// ровно в одном месте, и проверка обязана поймать именно это нарушение: ожидаемый код встречается ровно столько раз,
/// сколько указано (по умолчанию один), а других ошибок нет, кроме явно перечисленных следствий (<c>Also</c>).
/// </summary>
public sealed class PackRuleTests
{
    /// <param name="Code">Ожидаемый код ошибки.</param>
    /// <param name="Break">Порча фикстуры.</param>
    /// <param name="Count">Сколько раз код встречается; 0 — «хотя бы раз».</param>
    /// <param name="Also">Коды ошибок-следствий, допустимые для этой порчи.</param>
    private sealed record Case(string Code, Action<PackFixture> Break, int Count = 1, params string[] Also);

    // Индексы слов фикстуры: block-01 — at it in an tin sit sad and ant stand; block-02 — cat map mop pot kick is to Nick camp stop;
    // block-03 — hen hat red sun cup nest step drum I Pam.
    private static readonly string[] DuplicateNames = ["zz", "mm", "aa"];

    private static JsonNode Word(JsonNode root, int index) => root["words"]![index]!;

    private static JsonNode MediaEntry(JsonNode root, int index) => root["files"]![index]!;

    private static void RemoveClips(PackFixture f, Func<string, bool> predicate) =>
        f.Edit(PackFixture.Audio, n =>
        {
            JsonArray clips = n["clips"]!.AsArray();
            foreach (JsonNode? clip in clips.Where(c => predicate(c!["key"]!.GetValue<string>())).ToList())
            {
                clips.Remove(clip);
            }
        });

    private static void RemoveListed(PackFixture f, string file) =>
        f.Edit(PackFixture.Manifest, n =>
        {
            JsonArray files = n["files"]!.AsArray();
            files.Remove(files.First(x => x!.GetValue<string>() == file));
        });

    // «I» есть и в functionalCapitals, и в группе Overcurve (§3.3); чтобы проверить одно правило, убираем её из группы.
    private static void RemoveIFromGroups(PackFixture f) =>
        f.Edit(PackFixture.Blocks, n =>
        {
            JsonArray chars = n["capitalGroups"]!.AsArray().First(g => g!["id"]!.GetValue<string>() == "Overcurve")!["chars"]!.AsArray();
            chars.Remove(chars.First(c => c!.GetValue<string>() == "I"));
        });

    private static void SetImage(PackFixture f, string path) =>
        f.Edit(PackFixture.Words1, n => Word(n, 0)["images"] = new JsonArray(path));

    private static readonly Dictionary<string, Case> Violators = new(StringComparer.Ordinal)
    {
        // --- файлы и формат ---
        ["unknown property"] = new("json.invalid", f => f.Edit(PackFixture.Words1, n => Word(n, 0)["bogus"] = 1)),
        ["missing required property"] = new("json.invalid", f => f.Edit(PackFixture.Words1, n => ((JsonObject)Word(n, 0)).Remove("images"))),
        ["null in non-null field"] = new("json.invalid", f => f.Edit(PackFixture.Words1, n => Word(n, 0)["id"] = null)),
        ["duplicate json key"] = new("json.invalid", f => f.ReplaceText(PackFixture.Blocks, "\"nominalWeek\": 1,", "\"nominalWeek\": 1, \"nominalWeek\": 2,")),
        ["broken json"] = new("json.invalid", f => f.Write(PackFixture.Blocks, "{ \"schema\": ")),
        ["null as audio element"] = new("json.null", f => f.Edit(PackFixture.Words1, n => Word(n, 0)["audio"] = new JsonArray(JsonValue.Create<string?>(null)))),
        ["null as letter"] = new("json.null", f => f.Edit(PackFixture.Blocks, n => n["blocks"]![0]!["letters"] = new JsonArray(JsonValue.Create<string?>(null)))),
        ["null as word"] = new("json.null", f => f.Edit(PackFixture.Words1, n => n["words"] = new JsonArray(JsonValue.Create<string?>(null)))),
        ["null as support language"] = new("json.null", f => f.Edit(PackFixture.Manifest, n => n["supportLanguages"] = new JsonArray(JsonValue.Create<string?>(null)))),
        ["null as listed file"] = new("json.null", f => f.Edit(PackFixture.Manifest, n => n["files"]!.AsArray().Add(null))),
        ["wrong schema"] = new("schema.mismatch", f => f.Edit(PackFixture.Blocks, n => n["schema"] = "pfl.blocks/2")),
        ["listed file missing"] = new("pack.file.missing", f => f.Remove(PackFixture.Traps), 1, "pack.file.notListed"),
        ["required file not listed"] = new("pack.file.notListed", f => RemoveListed(f, "traps.json")),
        ["no word files"] = new("pack.words.none", f => RemoveListed(f, "words/*.json")),
        ["wildcard in the pack root"] = new("pack.file.path", f => f.Edit(PackFixture.Manifest, n => n["files"]!.AsArray().Add("*.json"))),
        ["absolute listed path"] = new("pack.file.path", f => f.Edit(PackFixture.Manifest, n => n["files"]!.AsArray().Add("/x"))),
        ["two wildcards"] = new("pack.file.path", f => f.Edit(PackFixture.Manifest, n => n["files"]!.AsArray().Add("words/*/*.json"))),
        ["listed json file with broken syntax"] = new("json.invalid", f =>
        {
            f.Write(PackFixture.PackDirectory + "/themes.json", "{ not json");
            f.Edit(PackFixture.Manifest, n => n["files"]!.AsArray().Add("themes.json"));
        }),

        // --- pack.json ---
        ["pack id differs from directory"] = new("pack.id.mismatch", f => f.Edit(PackFixture.Manifest, n => n["id"] = "other")),
        ["pack id invalid"] = new("pack.id.invalid", f => f.Edit(PackFixture.Manifest, n => n["id"] = "Bad_Id"), 1, "pack.id.mismatch"),
        ["pack version invalid"] = new("pack.version.invalid", f => f.Edit(PackFixture.Manifest, n => n["version"] = "1.3")),
        ["pack accent not in audioAccents"] = new("pack.accent.notAvailable", f => f.Edit(PackFixture.Manifest, n => n["accent"] = "en-US")),
        ["pack without audio accents"] = new("pack.accent.none", f => f.Edit(PackFixture.Manifest, n => n["audioAccents"] = new JsonArray())),
        ["pack style id invalid"] = new("pack.style.invalid", f => f.Edit(PackFixture.Manifest, n => n["styles"]!["teach"] = "Bad Id")),
        ["complexity class malformed"] = new("pack.complexity.invalid", f => f.Edit(PackFixture.Manifest, n => n["complexityClasses"]!.AsArray().Add("xx"))),

        // --- блоки ---
        ["block id duplicate"] = new("block.duplicate", f => f.Edit(PackFixture.Blocks, n => n["blocks"]![1]!["id"] = "B1"), 1, "word.block.unknown"),
        ["block week duplicate"] = new("block.week.duplicate", f => f.Edit(PackFixture.Blocks, n => n["blocks"]![1]!["nominalWeek"] = 1)),
        ["block kind unknown"] = new("block.kind.unknown", f => f.Edit(PackFixture.Blocks, n => n["blocks"]![0]!["kind"] = "words")),
        ["block letters empty"] = new("block.letters.empty", f => f.Edit(PackFixture.Blocks, n => n["blocks"]![2]!["letters"] = new JsonArray()), 1, "word.letter.notIntroduced", "audio.clip.missing"),
        ["letter introduced twice"] = new("block.letter.duplicate", f => f.Edit(PackFixture.Blocks, n =>
            n["blocks"]![1]!["letters"]!.AsArray().Add(new JsonObject { ["char"] = "a" }))),
        ["letter is not one character"] = new("block.letter.format", f => f.Edit(PackFixture.Blocks, n =>
            n["blocks"]![1]!["letters"]!.AsArray().Add(new JsonObject { ["char"] = "ab" })), 1, "audio.clip.missing"),
        ["letter tag unknown"] = new("block.letter.tag", f => f.Edit(PackFixture.Blocks, n => n["blocks"]![0]!["letters"]![0]!["tag"] = "enemy")),

        // --- слова: буквы по блоку, графемы, сложность, заглавные ---
        ["word uses letters of a later block"] = new("word.letter.notIntroduced", f => f.Edit(PackFixture.Words3, n => Word(n, 0)["block"] = "B1")),
        ["word in unknown block"] = new("word.block.unknown", f => f.Edit(PackFixture.Words1, n => Word(n, 0)["block"] = "B9")),
        ["multi-letter grapheme not introduced"] = new("word.grapheme.notIntroduced", f => f.Edit(PackFixture.Words1, n =>
        {
            Word(n, 6)["graphemes"] = new JsonArray(
                new JsonObject { ["g"] = "s", ["at"] = new JsonArray(0), ["ph"] = "s" },
                new JsonObject { ["g"] = "ad", ["at"] = new JsonArray(1, 2), ["ph"] = "æd" });
        }), 1, "word.complexity.mismatch", "audio.clip.missing"),
        ["grapheme does not match letters"] = new("word.grapheme.mismatch", f => f.Edit(PackFixture.Words1, n => Word(n, 6)["graphemes"]![0]!["g"] = "x")),
        ["graphemes do not cover the word"] = new("word.grapheme.coverage", f => f.Edit(PackFixture.Words1, n => Word(n, 6)["graphemes"]!.AsArray().RemoveAt(2))),
        ["word text has foreign characters"] = new("word.text.format", f => f.Edit(PackFixture.Words1, n => Word(n, 6)["text"] = "s4d")),
        ["word id duplicate"] = new("word.duplicate", f => f.Edit(PackFixture.Words1, n => Word(n, 1)["id"] = "at"), 1, "media.entry.target", "word.minimalPair.unknown"),
        ["capital not in functionalCapitals"] = new("word.capital.notIntroduced", f =>
        {
            RemoveIFromGroups(f);
            f.Edit(PackFixture.Blocks, n => n["functionalCapitals"] = new JsonArray());
        }),
        ["functional capital introduced later"] = new("word.capital.notIntroduced", f =>
        {
            RemoveIFromGroups(f);
            f.Edit(PackFixture.Blocks, n => n["functionalCapitals"]![0]!["nominalWeek"] = 5);
        }),
        ["names without capital groups"] = new("word.capital.notIntroduced", f => f.Edit(PackFixture.Blocks, n => n["capitalGroups"] = new JsonArray()), 2),
        ["complexity contradicts graphemes"] = new("word.complexity.mismatch", f => f.Edit(PackFixture.Words3, n => Word(n, 1)["complexity"] = "VC")),
        ["complexity class not in pack data"] = new("word.complexity.unknown", f => f.Edit(PackFixture.Words3, n => Word(n, 1)["complexity"] = "XYZ")),
        ["VCC removed from pack classes"] = new("word.complexity.unknown", f => f.Edit(PackFixture.Manifest, n =>
        {
            JsonArray classes = n["complexityClasses"]!.AsArray();
            classes.Remove(classes.First(x => x!.GetValue<string>() == "VCC"));
        }), 2),
        ["dictation word without complexity"] = new("word.complexity.missing", f => f.Edit(PackFixture.Words3, n => ((JsonObject)Word(n, 1)).Remove("complexity"))),
        ["translation missing"] = new("word.translation.missing", f => f.Edit(PackFixture.Words1, n => Word(n, 0)["translation"] = new JsonObject())),
        ["word without audio"] = new("word.audio.missing", f => f.Edit(PackFixture.Words1, n => Word(n, 0)["audio"] = new JsonArray())),
        ["word audio key malformed"] = new("audio.key.format", f => f.Edit(PackFixture.Words1, n => Word(n, 0)["audio"] = new JsonArray("cat.ogg")), 1, "audio.clip.missing"),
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

        // --- карточки звука и фразы ---
        ["sound card id duplicate"] = new("soundCard.duplicate", f => f.Edit(PackFixture.Cards, n => n["cards"]!.AsArray().Add(n["cards"]![0]!.DeepClone()))),
        ["sound card without graphemes"] = new("soundCard.graphemes.empty", f => f.Edit(PackFixture.Cards, n => n["cards"]![0]!["graphemes"] = new JsonArray())),
        ["phrase id duplicate"] = new("phrase.duplicate", f => f.Edit(PackFixture.Phrases, n => n["phrases"]![1]!["id"] = n["phrases"]![0]!["id"]!.GetValue<string>())),
        ["phrase clip missing"] = new("audio.clip.missing", f => RemoveClips(f, k => k == "phrase/i-can-sit#v1")),
        ["phrase audio key malformed"] = new("audio.key.format", f => f.Edit(PackFixture.Phrases, n => n["phrases"]![0]!["audio"] = "bad"), 1, "audio.clip.missing"),

        // --- аудио: полнота по каждому audioAccents ---
        ["audio manifest absent"] = new("audio.manifest.missing", f => f.Remove(PackFixture.Audio)),
        ["word clip missing"] = new("audio.clip.missing", f => RemoveClips(f, k => k == "word/at#v1")),
        ["example clip missing"] = new("audio.clip.missing", f => RemoveClips(f, k => k == "phrase/at-1#v1")),
        ["phoneme clip missing"] = new("audio.clip.missing", f => RemoveClips(f, k => k.StartsWith("phoneme/ɪ#v", StringComparison.Ordinal))),
        ["letter name clip missing"] = new("audio.clip.missing", f => RemoveClips(f, k => k.StartsWith("letterName/p#v", StringComparison.Ordinal))),
        ["sound card clip missing"] = new("audio.clip.missing", f => RemoveClips(f, k => k == "phoneme/h#v1"), 2),
        ["second accent has no clips"] = new("audio.clip.missing", f => f.Edit(PackFixture.Manifest, n => n["audioAccents"]!.AsArray().Add("en-US")), 0),
        ["clip listed twice"] = new("audio.clip.duplicate", f => f.Edit(PackFixture.Audio, n => n["clips"]!.AsArray().Add(n["clips"]![0]!.DeepClone()))),

        // --- картинки и media.json (§3.3.1) ---
        ["image not described"] = new("media.entry.missing", f => f.Edit(PackFixture.Media, n => n["files"]!.AsArray().RemoveAt(0))),
        ["mnemonic image not described"] = new("media.entry.missing", f => f.Edit(PackFixture.Words2, n => Word(n, 0)["mnemonic"]!["image"] = "media/mnemonic/other.svg")),
        ["sound card illustration not described"] = new("media.entry.missing", f => f.Edit(PackFixture.Cards, n => n["cards"]![0]!["illustration"] = "media/sound-cards/zzz.svg")),
        ["file described twice"] = new("media.entry.duplicate", f => f.Edit(PackFixture.Media, n => n["files"]!.AsArray().Add(MediaEntry(n, 0).DeepClone()))),
        ["file described twice differing in case"] = new("media.entry.duplicate", f => f.Edit(PackFixture.Media, n =>
        {
            JsonNode copy = MediaEntry(n, 0).DeepClone();
            copy["file"] = "media/words/AT.svg";
            n["files"]!.AsArray().Add(copy);
        }), 1, "media.file.missing"),
        ["reference differs from entry in case"] = new("media.entry.missing", f => SetImage(f, "media/words/AT.svg")),
        ["image path escapes root"] = new("media.path.invalid", f => SetImage(f, "../x.svg")),
        ["image path is absolute"] = new("media.path.invalid", f => SetImage(f, "/x")),
        ["image path has a drive"] = new("media.path.invalid", f => SetImage(f, "C:/x")),
        ["image path has a backslash"] = new("media.path.invalid", f => SetImage(f, @"a\b")),
        ["image outside media directory"] = new("media.path.invalid", f => SetImage(f, "other/at.svg")),
        ["image extension not allowed"] = new("media.extension.unsupported", f => SetImage(f, "media/words/at.exe")),
        ["entry file outside media directory"] = new("media.path.invalid", f => f.Edit(PackFixture.Media, n => MediaEntry(n, 0)["file"] = "audio/at.svg"), 1, "media.entry.missing"),
        ["image file absent"] = new("media.file.missing", f => f.Remove("media/words/at.svg")),
        ["image content differs from sha256"] = new("media.sha256.mismatch", f => f.Write("media/words/at.svg", Encoding.UTF8.GetBytes("<svg/>"))),
        ["sha256 malformed"] = new("media.sha256.format", f => f.Edit(PackFixture.Media, n => MediaEntry(n, 0)["sha256"] = "ABC")),
        ["origin unknown"] = new("media.origin.unknown", f => f.Edit(PackFixture.Media, n => MediaEntry(n, 0)["origin"] = "web")),
        ["search result without source page"] = new("media.sourcePage.missing", f => f.Edit(PackFixture.Media, n => MediaEntry(n, 0)["origin"] = "perplexity-search")),
        ["retrievedOn not a date"] = new("media.retrievedOn.format", f => f.Edit(PackFixture.Media, n => MediaEntry(n, 0)["retrievedOn"] = "21.12.2026")),
        ["license empty"] = new("media.license.missing", f => f.Edit(PackFixture.Media, n => MediaEntry(n, 0)["license"] = "")),
        ["role unknown"] = new("media.role.unknown", f => f.Edit(PackFixture.Media, n => MediaEntry(n, 0)["role"] = "photo"), 1, "media.entry.role"),
        ["role differs from use"] = new("media.entry.role", f => f.Edit(PackFixture.Media, n => MediaEntry(n, 0)["role"] = "mnemonic")),
        ["entry names another word"] = new("media.entry.target", f => f.Edit(PackFixture.Media, n => MediaEntry(n, 0)["word"] = "zzz")),

        // --- каталог E-кодов ---
        ["exercise code malformed"] = new("exercises.code.format", f => f.Edit(PackFixture.Exercises, n => n["codes"]!.AsArray().Add("X1"))),
        ["exercise code duplicate"] = new("exercises.code.duplicate", f => f.Edit(PackFixture.Exercises, n => n["codes"]!.AsArray().Add("E01"))),
        ["exercise catalog has wrong schema"] = new("schema.mismatch", f => f.Edit(PackFixture.Exercises, n => n["schema"] = "pfl.exercises/1")),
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
        ["exercise catalog absent"] = new("exercises.catalog.absent", f => f.Remove(PackFixture.Exercises)),
        ["listed file is not validated"] = new("pack.file.unchecked", f =>
        {
            f.Write(PackFixture.PackDirectory + "/themes.json", "{}");
            f.Edit(PackFixture.Manifest, n => n["files"]!.AsArray().Add("themes.json"));
        }),
    };

    public static TheoryData<string> ViolatorNames => new(Violators.Keys);

    public static TheoryData<string> WarningNames => new(Warnings.Keys);

    [Theory]
    [MemberData(nameof(ViolatorNames))]
    public void Violator_IsCaught_AndNothingElseIsReported(string name)
    {
        Case violator = Violators[name];
        PackFixture fixture = PackFixture.Create();
        violator.Break(fixture);

        PackLoadResult result = fixture.Load();

        Assert.Null(result.Pack);
        PackIssue[] errors = [.. result.Errors];
        PackIssue[] expected = [.. errors.Where(i => i.Code == violator.Code)];
        if (violator.Count == 0)
        {
            Assert.NotEmpty(expected);
        }
        else
        {
            Assert.True(expected.Length == violator.Count, $"expected {violator.Count} x {violator.Code}, got {expected.Length}:\n{string.Join("\n", errors)}");
        }

        string[] unexpected = [.. errors.Select(i => i.Code).Where(c => c != violator.Code && !violator.Also.Contains(c)).Distinct()];
        Assert.True(unexpected.Length == 0, $"unexpected codes {string.Join(", ", unexpected)}:\n{string.Join("\n", errors)}");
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

    // --- сложность: данные пакета, проверка только у слов для диктанта, не «сердец» ---

    [Fact]
    public void VccWords_And_Ant_PassBecauseVccIsPackData()
    {
        PackLoadResult result = PackFixture.Create().Load();

        Assert.NotNull(result.Pack);
        Assert.Contains("VCC", result.Pack.Manifest.ComplexityClasses);
        Assert.Equal("VCC", result.Pack.Words.Single(w => w.Id == "and").Complexity);
        Assert.Equal("VCC", result.Pack.Words.Single(w => w.Id == "ant").Complexity);
    }

    [Fact]
    public void HeartWord_WithForeignComplexity_Passes()
    {
        PackFixture fixture = PackFixture.Create();
        fixture.Edit(PackFixture.Words2, n => Word(n, 6)["complexity"] = "CCVCC");

        Assert.NotNull(fixture.Load().Pack);
    }

    [Fact]
    public void ReadOnlyWord_WithForeignComplexity_Passes()
    {
        PackFixture fixture = PackFixture.Create();
        fixture.Edit(PackFixture.Words2, n => Word(n, 7)["complexity"] = "CCVCC");

        Assert.NotNull(fixture.Load().Pack);
    }

    [Fact]
    public void CapitalI_AsFunctionalCapital_Passes()
    {
        PackLoadResult result = PackFixture.Create().Load();

        Assert.NotNull(result.Pack);
        Assert.Contains(result.Pack.Words, w => w.Text == "I");
    }

    // --- имена с заглавным диграфом: графема в данных строчная, сверка без учёта регистра ---

    private static PackFixture WithChip(bool chIntroduced)
    {
        PackFixture fixture = PackFixture.Create();
        fixture.Edit(PackFixture.Words3, n => n["words"]!.AsArray().Add(JsonNode.Parse(
            """
            {"id": "chip", "text": "Chip", "graphemes": [{"g": "ch", "at": [0, 1], "ph": "tS"}, {"g": "i", "at": [2], "ph": "I"}, {"g": "p", "at": [3], "ph": "p"}],
             "block": "B3", "translation": {"ru": "x"}, "themes": [], "heart": false, "complexity": "CVC", "audio": ["word/chip#v1"],
             "images": [], "examples": [], "mnemonic": null, "minimalPairs": [], "dictation": true}
            """)));
        if (chIntroduced)
        {
            fixture.Edit(PackFixture.Blocks, n => n["blocks"]![2]!["graphemes"]!.AsArray().Add("ch"));
        }

        return fixture;
    }

    private static string[] ChipLetterErrors(PackLoadResult result)
    {
        // Слово должно дойти до правил букв: иначе пустой список ошибок ничего не доказывает.
        Assert.DoesNotContain(result.Errors, i => i.Code is "json.invalid" or "schema.mismatch");
        return Collect(result);
    }

    private static string[] Collect(PackLoadResult result) =>
        [.. result.Errors.Where(i => i.Code.StartsWith("word.grapheme", StringComparison.Ordinal)
            || i.Code.StartsWith("word.letter", StringComparison.Ordinal)
            || i.Code.StartsWith("word.capital", StringComparison.Ordinal)).Select(i => i.Code)];

    [Fact]
    public void CapitalizedName_WithIntroducedLowercaseDigraph_HasNoLetterErrors()
    {
        Assert.Empty(ChipLetterErrors(WithChip(chIntroduced: true).Load()));
    }

    [Fact]
    public void CapitalizedName_WithoutIntroducedDigraph_IsNotIntroduced()
    {
        Assert.Equal(["word.grapheme.notIntroduced"], ChipLetterErrors(WithChip(chIntroduced: false).Load()));
    }

    // --- враждебный вход и формат ---

    [Fact]
    public void CommentsInJson_AreAllowedAndSkipped()
    {
        PackFixture fixture = PackFixture.Create();
        fixture.ReplaceText(PackFixture.Blocks, "\"blocks\": [", "// comment\n  \"blocks\": [");

        Assert.NotNull(fixture.Load().Pack);
    }

    [Fact]
    public void NullElements_ReportThePlaceOfTheNull()
    {
        PackFixture fixture = PackFixture.Create();
        fixture.Edit(PackFixture.Words1, n => Word(n, 0)["audio"] = new JsonArray(JsonValue.Create<string?>(null)));

        PackIssue issue = Assert.Single(fixture.Load().Errors);

        Assert.Equal(PackFixture.Words1, issue.File);
        Assert.Equal("words[0].audio[0]", issue.Path);
    }

    // --- каталог E-кодов и сценарии ---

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
    public void ExerciseCatalog_WithMatchingScenarioList_Passes()
    {
        PackFixture fixture = PackFixture.Create();
        string[] codes = [.. JsonNode.Parse(File.ReadAllText(Path.Combine(PackFixture.FixtureDirectory, "exercises", "catalog.json")))!["codes"]!.AsArray().Select(c => c!.GetValue<string>())];

        PackLoadResult result = fixture.Load(new PackLoadOptions { ScenarioCodes = new HashSet<string>(codes, StringComparer.Ordinal) });

        Assert.NotNull(result.Pack);
        Assert.Equal(42, codes.Length);
    }

    [Fact]
    public void ExerciseCatalog_PathIsAnOption()
    {
        PackFixture fixture = PackFixture.Create();
        fixture.Edit(PackFixture.Exercises, n => n["codes"]!.AsArray().Add("E01"));

        PackLoadResult result = fixture.Load(new PackLoadOptions { ExerciseCatalogPath = "exercises/other.json" });

        Assert.NotNull(result.Pack);
        Assert.Contains(result.Warnings, i => i.Code == "exercises.catalog.absent");
    }

    // --- детерминизм ---

    [Fact]
    public void Issues_AreStableAndSortedWhereTheyComeFromGroups()
    {
        PackFixture Make() => PackFixture.Create().Edit(PackFixture.Media, n =>
        {
            JsonArray files = n["files"]!.AsArray();
            foreach (string name in DuplicateNames)
            {
                JsonNode entry = MediaEntry(n, 0).DeepClone();
                entry["file"] = $"media/words/{name}.svg";
                files.Add(entry);
                files.Add(entry.DeepClone());
            }
        });

        string[] first = [.. Make().Load().Issues.Select(i => i.ToString())];
        string[] second = [.. Make().Load().Issues.Select(i => i.ToString())];
        string[] duplicates = [.. first.Where(s => s.Contains("media.entry.duplicate", StringComparison.Ordinal))];

        Assert.Equal(first, second);
        Assert.Equal(3, duplicates.Length);
        Assert.Contains("aa.svg", duplicates[0], StringComparison.Ordinal);
        Assert.Contains("mm.svg", duplicates[1], StringComparison.Ordinal);
        Assert.Contains("zz.svg", duplicates[2], StringComparison.Ordinal);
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
