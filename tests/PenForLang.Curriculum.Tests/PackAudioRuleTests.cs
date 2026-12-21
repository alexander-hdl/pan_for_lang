using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using PenForLang.Curriculum.Pack;
using PenForLang.Curriculum.Tests.Support;

namespace PenForLang.Curriculum.Tests;

/// <summary>
/// Рассогласования «слово ↔ манифест аудио ↔ файл» и «картинка ↔ media.json» (R3): неполный пакет (<c>audioCompleteness = partial</c>),
/// сверка файлов звука с манифестом, служебные слова без картинок.
/// </summary>
public sealed class PackAudioRuleTests
{
    private const string AtClipFile = "audio/ogg/en-GB/word-at.v1.ogg";

    private static JsonNode FirstWord(JsonNode root) => root["words"]![0]!;

    private static PackFixture Partial()
    {
        PackFixture f = PackFixture.Create();
        f.Edit(PackFixture.Manifest, n => n["audioCompleteness"] = "partial");
        return f;
    }

    private static string[] Codes(PackLoadResult r, PackIssueSeverity severity) =>
        [.. r.Issues.Where(i => i.Severity == severity).Select(i => i.Code)];

    private static string Sha(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    [Fact]
    public void AudioCompleteness_UnknownValue_IsAnError()
    {
        PackFixture f = PackFixture.Create();
        f.Edit(PackFixture.Manifest, n => n["audioCompleteness"] = "mostly");

        Assert.Contains("pack.audioCompleteness.unknown", Codes(f.Load(), PackIssueSeverity.Error));
    }

    [Fact]
    public void FullPack_WordWithoutAudio_StillFails()
    {
        PackFixture f = PackFixture.Create();
        f.Edit(PackFixture.Words1, n => FirstWord(n)["audio"] = new JsonArray());

        Assert.Contains("word.audio.missing", Codes(f.Load(), PackIssueSeverity.Error));
    }

    [Fact]
    public void PartialPack_WordWithoutAudio_IsOnlyAWarning()
    {
        PackFixture f = Partial();
        f.Edit(PackFixture.Words1, n => FirstWord(n)["audio"] = new JsonArray());

        PackLoadResult r = f.Load();

        Assert.NotNull(r.Pack);
        Assert.Contains("word.audio.empty", Codes(r, PackIssueSeverity.Warning));
    }

    [Fact]
    public void PartialPack_WordAudioKeyWithoutManifestEntry_IsStillAnError()
    {
        PackFixture f = Partial();
        f.Edit(PackFixture.Audio, n =>
        {
            JsonArray clips = n["clips"]!.AsArray();
            foreach (JsonNode? clip in clips.Where(c => c!["key"]!.GetValue<string>() == "word/at#v1").ToList())
            {
                clips.Remove(clip);
            }
        });

        PackLoadResult r = f.Load();

        Assert.Null(r.Pack);
        Assert.Contains(r.Errors, i => i.Code == "audio.clip.missing" && i.Message.Contains("word/at#v1", StringComparison.Ordinal));
    }

    [Fact]
    public void PartialPack_MissingPhraseAndPhonemeClips_AreWarnings()
    {
        PackFixture f = Partial();
        f.Edit(PackFixture.Audio, n =>
        {
            JsonArray clips = n["clips"]!.AsArray();
            foreach (JsonNode? clip in clips.Where(c => !c!["key"]!.GetValue<string>().StartsWith("word/", StringComparison.Ordinal)).ToList())
            {
                clips.Remove(clip);
            }
        });

        PackLoadResult r = f.Load();

        Assert.NotNull(r.Pack);
        Assert.Contains("audio.clip.pending", Codes(r, PackIssueSeverity.Warning));
    }

    [Fact]
    public void ManifestEntryWithoutFile_IsCaught_WhenFilesAreVerified()
    {
        PackLoadResult r = PackFixture.Create().Load(new PackLoadOptions { VerifyAudioFiles = true });

        Assert.Null(r.Pack);
        Assert.Contains(r.Errors, i => i.Code == "audio.file.missing" && i.Message.Contains("word/at#v1", StringComparison.Ordinal));
    }

    [Fact]
    public void ManifestEntryWithoutFile_IsIgnored_ByDefault()
    {
        Assert.NotNull(PackFixture.Create().Load().Pack);
    }

    [Fact]
    public void FileWithAnotherSha256_IsCaught()
    {
        PackFixture f = PackFixture.Create();
        f.Write(AtClipFile, "not the recorded audio");

        PackLoadResult r = f.Load(new PackLoadOptions { VerifyAudioFiles = true });

        Assert.Contains(r.Errors, i => i.Code == "audio.sha256.mismatch" && i.Message.Contains("word/at#v1", StringComparison.Ordinal));
        Assert.DoesNotContain(r.Errors, i => i.Code == "audio.file.missing" && i.Message.Contains("word/at#v1", StringComparison.Ordinal));
    }

    [Fact]
    public void FileMatchingItsSha256_IsAccepted()
    {
        PackFixture f = PackFixture.Create();
        f.Write(AtClipFile, "recorded audio");
        f.Edit(PackFixture.Audio, n =>
        {
            foreach (JsonNode? clip in n["clips"]!.AsArray().Where(c => c!["key"]!.GetValue<string>() == "word/at#v1"))
            {
                clip!["sha256"] = Sha("recorded audio");
            }
        });

        PackLoadResult r = f.Load(new PackLoadOptions { VerifyAudioFiles = true });

        Assert.DoesNotContain(r.Errors, i => i.Message.Contains("word/at#v1", StringComparison.Ordinal));
    }

    [Fact]
    public void ClipSha256_WithBadFormat_IsAlwaysAnError()
    {
        PackFixture f = PackFixture.Create();
        f.Edit(PackFixture.Audio, n => n["clips"]![0]!["sha256"] = "XYZ");

        Assert.Contains("audio.sha256.format", Codes(f.Load(), PackIssueSeverity.Error));
    }

    [Fact]
    public void ClipWithoutDurationAndLoudness_IsAllowed()
    {
        PackFixture f = PackFixture.Create();
        f.Edit(PackFixture.Audio, n =>
        {
            JsonObject clip = n["clips"]![0]!.AsObject();
            clip.Remove("durationMs");
            clip.Remove("lufs");
        });

        Assert.NotNull(f.Load().Pack);
    }

    [Fact]
    public void WordImageWithoutMediaEntry_IsCaught()
    {
        PackFixture f = PackFixture.Create();
        f.Edit(PackFixture.Media, n => n["files"]!.AsArray().RemoveAt(0));

        PackLoadResult r = f.Load();

        Assert.Null(r.Pack);
        Assert.Contains(r.Errors, i => i.Code == "media.entry.missing");
    }

    [Fact]
    public void NotImageableWord_WithAnImage_IsAnError()
    {
        PackFixture f = PackFixture.Create();
        f.Edit(PackFixture.Words1, n => FirstWord(n)["imageable"] = false);

        PackLoadResult r = f.Load();

        Assert.Contains("word.images.notImageable", Codes(r, PackIssueSeverity.Error));
    }

    [Fact]
    public void NotImageableWord_WithoutImages_IsFine()
    {
        PackFixture f = PackFixture.Create();
        f.Edit(PackFixture.Words1, n =>
        {
            JsonNode w = FirstWord(n);
            w["imageable"] = false;
            w["images"] = new JsonArray();
        });
        f.Edit(PackFixture.Media, n => n["files"]!.AsArray().RemoveAt(0));

        Assert.NotNull(f.Load().Pack);
    }
}
