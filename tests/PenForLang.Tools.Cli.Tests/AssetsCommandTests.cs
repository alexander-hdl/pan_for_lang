using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using PenForLang.Core;
using PenForLang.Curriculum.Pack;
using PenForLang.Tools.Cli.Assets;

namespace PenForLang.Tools.Cli.Tests;

/// <summary><c>pfl assets import</c> и <c>pfl assets status</c>: образцы файлов собираются байтами во временной папке, в репозиторий ничего не кладётся.</summary>
public sealed class AssetsCommandTests : IDisposable
{
    private static readonly string[] AllWords = ["ant", "ants", "dad", "sad", "sit", "stand", "sand", "tin", "tan", "at", "it", "in", "an", "and", "did"];
    private static readonly string[] PicturedWords = ["ant", "ants", "dad", "sad", "sit", "stand", "sand", "tin", "tan"];

    private readonly string _temp = Path.Combine(Path.GetTempPath(), "pfl-assets-tests-" + Guid.NewGuid().ToString("N"));

    public AssetsCommandTests()
    {
        Directory.CreateDirectory(_temp);
        // Контент в том виде, в каком он лежит в репозитории: конфигурация, пакет блока 1 и пустой манифест аудио.
        CopyDirectory(Path.Combine(RepoContent, "config"), Path.Combine(Content, "config"));
        CopyDirectory(Path.Combine(RepoContent, "packs"), Path.Combine(Content, "packs"));
        Directory.CreateDirectory(Path.Combine(Content, "audio"));
        File.Copy(Path.Combine(RepoContent, "audio", "manifest.json"), Path.Combine(Content, "audio", "manifest.json"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_temp))
        {
            Directory.Delete(_temp, recursive: true);
        }
    }

    private static string RepoContent
    {
        get
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "PenForLang.sln")))
                {
                    return Path.Combine(dir.FullName, "content");
                }
            }

            throw new InvalidOperationException("PenForLang.sln not found.");
        }
    }

    private string Content => Path.Combine(_temp, "content");

    private string Inbox => Path.Combine(_temp, "inbox");

    private static void CopyDirectory(string from, string to)
    {
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string destination = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }
    }

    private static (int Code, string Output, string Error) Run(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        int code = PflApp.Run(args, output, error);
        return (code, output.ToString(), error.ToString());
    }

    private (int Code, string Output, string Error) Import(params string[] extra) =>
        Run([.. new[] { "assets", "import", "--inbox", Inbox, "--content", Content }, .. extra]);

    private (int Code, string Output, string Error) Status(params string[] extra) =>
        Run([.. new[] { "assets", "status", "--content", Content }, .. extra]);

    private void Put(string relative, byte[] bytes)
    {
        string path = Path.Combine(Inbox, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    private JsonNode Json(string relative) => JsonNode.Parse(File.ReadAllBytes(Path.Combine(Content, relative.Replace('/', Path.DirectorySeparatorChar))))!;

    private JsonNode WordNode(string id) =>
        Json("packs/core-en-ru/words/block-01.json")["words"]!.AsArray().Single(w => w!["id"]!.GetValue<string>() == id)!;

    /// <summary>Все файлы контента с их хешами: сравнение «до и после».</summary>
    private static Dictionary<string, string> Snapshot(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .ToDictionary(p => Path.GetRelativePath(root, p), p => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(p))), StringComparer.Ordinal);

    // ---- образцы файлов ----

    private static byte[] Png(int width, int height)
    {
        var bytes = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        byte[] ihdr = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(0), (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4), (uint)height);
        ihdr[8] = 8;
        ihdr[9] = 2;
        AppendChunk(bytes, "IHDR", ihdr);
        AppendChunk(bytes, "IEND", []);
        return [.. bytes];
    }

    private static void AppendChunk(List<byte> bytes, string type, byte[] data)
    {
        byte[] length = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)data.Length);
        byte[] body = [.. Encoding.ASCII.GetBytes(type), .. data];
        byte[] crc = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(body));
        bytes.AddRange(length);
        bytes.AddRange(body);
        bytes.AddRange(crc);
    }

    private static uint Crc32(byte[] data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            crc ^= b;
            for (int k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }

        return ~crc;
    }

    private static byte[] Jpeg(int width, int height) =>
    [
        0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x4A, 0x46,
        0xFF, 0xC0, 0x00, 0x0B, 0x08, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 0x01, 0x01, 0x11, 0x00,
        0xFF, 0xD9,
    ];

    /// <summary>Моно, 16 бит, 8000 Гц: 16 байт на миллисекунду. <paramref name="seed"/> меняет содержимое (хеш), а не длительность.</summary>
    private static byte[] Wav(int durationMs, byte seed = 0)
    {
        int dataSize = durationMs * 16;
        byte[] bytes = new byte[44 + dataSize];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(bytes, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)(36 + dataSize));
        Encoding.ASCII.GetBytes("WAVEfmt ").CopyTo(bytes, 8);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(20), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(22), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(24), 8000);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(28), 16000);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(32), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(34), 16);
        Encoding.ASCII.GetBytes("data").CopyTo(bytes, 36);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(40), (uint)dataSize);
        bytes.AsSpan(44).Fill(seed);
        return bytes;
    }

    // ---- импорт ----

    [Fact]
    public void Import_WordWithThreeVoicesAndPicture_FillsContentManifestsAndWord()
    {
        Put("images/ant.png", Png(512, 512));
        foreach (string v in new[] { "v3", "v1", "v2" })
        {
            Put($"audio/word/ant.{v}.wav", Wav(500, (byte)v[1]));
        }

        (int code, string output, string error) = Import();

        Assert.True(code == 0, error + output);
        Assert.Contains("новых 4", output, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(Content, "media", "words", "ant.png")));
        Assert.True(File.Exists(Path.Combine(Content, "audio", "clips", "en-GB", "word", "ant.v2.wav")));

        JsonArray clips = Json("audio/manifest.json")["clips"]!.AsArray();
        Assert.Equal(["word/ant#v1", "word/ant#v2", "word/ant#v3"], clips.Select(c => c!["key"]!.GetValue<string>()));
        JsonNode first = clips[0]!;
        Assert.Equal("clips/en-GB/word/ant.v1.wav", first["file"]!.GetValue<string>());
        Assert.Equal("en-GB", first["accent"]!.GetValue<string>());
        Assert.Equal("v1", first["voice"]!.GetValue<string>());
        Assert.Equal("word", first["kind"]!.GetValue<string>());
        Assert.Equal(500, first["durationMs"]!.GetValue<int>());
        Assert.Equal("own", first["license"]!.GetValue<string>());
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Wav(500, (byte)'1'))), first["sha256"]!.GetValue<string>());
        Assert.Null(first["lufs"]);

        JsonNode media = Json("packs/core-en-ru/media.json")["files"]![0]!;
        Assert.Equal("media/words/ant.png", media["file"]!.GetValue<string>());
        Assert.Equal("word", media["role"]!.GetValue<string>());
        Assert.Equal("ant", media["word"]!.GetValue<string>());
        Assert.Equal("own", media["license"]!.GetValue<string>());

        JsonNode word = WordNode("ant");
        Assert.Equal(["word/ant#v1", "word/ant#v2", "word/ant#v3"], word["audio"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Equal(["media/words/ant.png"], word["images"]!.AsArray().Select(x => x!.GetValue<string>()));
    }

    [Fact]
    public void Import_Result_PassesPackValidationIncludingFiles()
    {
        Put("images/ant.png", Png(600, 600));
        Put("images/ant-2.png", Png(600, 600));
        Put("audio/word/ant.v1.wav", Wav(500));
        Put("audio/sound/a.v1.wav", Wav(400));
        Put("audio/phrase/a-sad-dad.v1.wav", Wav(1500));
        Assert.Equal(0, Import().Code);

        (int code, string output, string error) = Run("validate", Path.Combine(Content, "packs", "core-en-ru"));

        Assert.True(code == 0, error + output);
        Assert.Equal(["media/words/ant.png", "media/words/ant-2.png"], WordNode("ant")["images"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Contains("phoneme/æ#v1", Json("audio/manifest.json")["clips"]!.AsArray().Select(c => c!["key"]!.GetValue<string>()));
    }

    [Fact]
    public void Validate_CatchesImportedFileChangedBehindTheManifest()
    {
        Put("audio/word/ant.v1.wav", Wav(500));
        Assert.Equal(0, Import().Code);
        File.WriteAllBytes(Path.Combine(Content, "audio", "clips", "en-GB", "word", "ant.v1.wav"), Wav(500, 9));

        (int code, _, string error) = Run("validate", Path.Combine(Content, "packs", "core-en-ru"));

        Assert.Equal(1, code);
        Assert.Contains("audio.sha256.mismatch", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_CatchesManifestEntryWithoutFile()
    {
        Put("audio/word/ant.v1.wav", Wav(500));
        Put("audio/word/dad.v1.wav", Wav(500));
        Assert.Equal(0, Import().Code);
        File.Delete(Path.Combine(Content, "audio", "clips", "en-GB", "word", "dad.v1.wav"));

        (int code, _, string error) = Run("validate", Path.Combine(Content, "packs", "core-en-ru"));

        Assert.Equal(1, code);
        Assert.Contains("audio.file.missing", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Import_Twice_ChangesNothingByteForByte()
    {
        Put("images/sad.jpg", Jpeg(512, 512));
        Put("audio/word/sad.v1.wav", Wav(400));
        Put("audio/word/sad.v2.wav", Wav(400, 1));
        Assert.Equal(0, Import().Code);
        Dictionary<string, string> before = Snapshot(Content);

        (int code, string output, _) = Import();

        Assert.Equal(0, code);
        Assert.Contains("новых 0, заменено 0), без изменений 3", output, StringComparison.Ordinal);
        Assert.Equal(before, Snapshot(Content));
    }

    [Fact]
    public void Import_ChangedFile_ReplacesOldOneAndUpdatesHash()
    {
        Put("audio/word/tin.v1.wav", Wav(400));
        Put("images/tin.png", Png(512, 512));
        Assert.Equal(0, Import().Code);
        string oldHash = Json("audio/manifest.json")["clips"]![0]!["sha256"]!.GetValue<string>();

        Put("audio/word/tin.v1.wav", Wav(600, 7));
        Put("images/tin.png", Png(700, 700));
        (int code, string output, _) = Import();

        Assert.Equal(0, code);
        Assert.Contains("заменено 2", output, StringComparison.Ordinal);
        JsonNode clip = Json("audio/manifest.json")["clips"]![0]!;
        Assert.NotEqual(oldHash, clip["sha256"]!.GetValue<string>());
        Assert.Equal(600, clip["durationMs"]!.GetValue<int>());
        Assert.Equal(Wav(600, 7), File.ReadAllBytes(Path.Combine(Content, "audio", "clips", "en-GB", "word", "tin.v1.wav")));
        Assert.Equal(Png(700, 700), File.ReadAllBytes(Path.Combine(Content, "media", "words", "tin.png")));
        Assert.Single(Json("packs/core-en-ru/media.json")["files"]!.AsArray());
    }

    [Fact]
    public void Import_PictureInAnotherFormat_ReplacesTheOldFile()
    {
        Put("images/tan.png", Png(512, 512));
        Assert.Equal(0, Import().Code);
        File.Delete(Path.Combine(Inbox, "images", "tan.png"));
        Put("images/tan.jpg", Jpeg(512, 512));

        Assert.Equal(0, Import().Code);

        Assert.False(File.Exists(Path.Combine(Content, "media", "words", "tan.png")));
        Assert.True(File.Exists(Path.Combine(Content, "media", "words", "tan.jpg")));
        Assert.Equal(["media/words/tan.jpg"], WordNode("tan")["images"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Equal(0, Run("validate", Path.Combine(Content, "packs", "core-en-ru")).Code);
    }

    [Fact]
    public void Import_DoesNotRemoveContentAbsentFromInbox()
    {
        Put("audio/word/dad.v1.wav", Wav(400));
        Assert.Equal(0, Import().Code);
        File.Delete(Path.Combine(Inbox, "audio", "word", "dad.v1.wav"));
        Put("audio/word/sit.v1.wav", Wav(400));

        Assert.Equal(0, Import().Code);

        Assert.True(File.Exists(Path.Combine(Content, "audio", "clips", "en-GB", "word", "dad.v1.wav")));
        Assert.Equal(["word/dad#v1", "word/sit#v1"], Json("audio/manifest.json")["clips"]!.AsArray().Select(c => c!["key"]!.GetValue<string>()));
        Assert.Equal(["word/dad#v1"], WordNode("dad")["audio"]!.AsArray().Select(x => x!.GetValue<string>()));
    }

    public static TheoryData<string, int, string> Rejected => new()
    {
        { "images/zebra.png", 0, "нет слова «zebra»" },
        { "images/at.png", 0, "служебное слово" },
        { "images/ant.gif", 0, "расширение" },
        { "images/ant-7.png", 0, "номер картинки" },
        { "images/Ant.png", 0, "имя картинки" },
        { "images/ant.png", 1, "не квадратная" },
        { "images/ant.png", 2, "мала" },
        { "images/ant.png", 3, "не похоже на «.png»" },
        { "images/ant.png", 4, "пустой" },
        { "audio/word/ant.v4.wav", 5, "голос v4" },
        { "audio/word/ant.v0.wav", 5, "голос v0" },
        { "audio/word/zebra.v1.wav", 5, "нет слова «zebra»" },
        { "audio/word/ant.wav", 5, "имя звука" },
        { "audio/word/ant.v1.wav.txt", 5, "расширение" },
        { "audio/sound/q.v1.wav", 5, "не буква пакета" },
        { "audio/phrase/no-such-phrase.v1.wav", 5, "нет фразы" },
        { "audio/word/dad.v1.wav", 6, "не похоже на «.wav»" },
        { "audio/word/did.v1.wav", 7, "пустой" },
    };

    [Theory]
    [MemberData(nameof(Rejected))]
    public void Import_RejectsFile_ButStillImportsTheOthers(string relative, int kind, string message)
    {
        // kind подбирает содержимое файла: что именно с ним не так (0 — файл годный, плох только путь).
        byte[] content = kind switch
        {
            1 => Png(600, 512),
            2 => Png(256, 256),
            3 => Wav(300),
            4 or 7 => [],
            6 => Png(512, 512),
            _ => relative.StartsWith("images/", StringComparison.Ordinal) ? Png(512, 512) : Wav(300),
        };
        Put(relative, content);
        Put("audio/word/sit.v1.wav", Wav(300));

        (int code, string output, string error) = Import();

        Assert.Equal(1, code);
        Assert.Contains(message, error, StringComparison.Ordinal);
        Assert.Contains("с ошибками 1", output, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(Content, "audio", "clips", "en-GB", "word", "sit.v1.wav")));
        Assert.Equal(["word/sit#v1"], Json("audio/manifest.json")["clips"]!.AsArray().Select(c => c!["key"]!.GetValue<string>()));
        Assert.Empty(Json("packs/core-en-ru/media.json")["files"]!.AsArray());
    }

    [Fact]
    public void Import_SecondFileForTheSameSlot_IsAnError()
    {
        Put("images/ant.png", Png(512, 512));
        Put("images/ant.jpg", Jpeg(512, 512));

        (int code, _, string error) = Import();

        Assert.Equal(1, code);
        Assert.Contains("второй файл", error, StringComparison.Ordinal);
        Assert.Single(Json("packs/core-en-ru/media.json")["files"]!.AsArray());
    }

    [Fact]
    public void Import_Warnings_DoNotBlockImport()
    {
        Put("images/ant.png", Png(2048, 2048));
        Put("audio/word/ant.v1.wav", Wav(100));
        Put("audio/word/ant.v2.wav", Wav(3500));
        Put("audio/phrase/a-sad-dad.v1.wav", Wav(9000));
        Put("audio/phrase/sit-in-sand.v1.wav", Wav(7000));
        Put("notes.txt", [1]);

        (int code, string output, string error) = Import();

        Assert.True(code == 0, error);
        Assert.Contains("больше 1024", output, StringComparison.Ordinal);
        Assert.Contains("слишком короткий (100", output, StringComparison.Ordinal);
        Assert.Contains("слишком длинный (3500", output, StringComparison.Ordinal);
        Assert.Contains("слишком длинный (9000", output, StringComparison.Ordinal);
        Assert.DoesNotContain("7000", output, StringComparison.Ordinal);
        Assert.Contains("notes.txt", output, StringComparison.Ordinal);
        Assert.Contains("предупреждений 5", output, StringComparison.Ordinal);
        Assert.Equal(5, Json("audio/manifest.json")["clips"]!.AsArray().Count + Json("packs/core-en-ru/media.json")["files"]!.AsArray().Count);
    }

    [Fact]
    public void Import_SoundsAndPhrases_GetPhonemeAndPhraseKeys()
    {
        foreach (string letter in new[] { "a", "i", "t", "n", "d", "s" })
        {
            Put($"audio/sound/{letter}.v1.wav", Wav(400));
        }

        Put("audio/phrase/an-ant-in-sand.v1.wav", Wav(2000));

        Assert.Equal(0, Import().Code);

        string[] keys = [.. Json("audio/manifest.json")["clips"]!.AsArray().Select(c => c!["key"]!.GetValue<string>())];
        Assert.Equal(["phoneme/d#v1", "phoneme/n#v1", "phoneme/s#v1", "phoneme/t#v1", "phoneme/æ#v1", "phoneme/ɪ#v1", "phrase/an-ant-in-sand#v1"], keys);
        Assert.Equal("phoneme", Json("audio/manifest.json")["clips"]![0]!["kind"]!.GetValue<string>());
    }

    [Fact]
    public void Import_Mp3AndOgg_AreAcceptedWithoutDuration()
    {
        Put("audio/word/dad.v1.mp3", [.. "ID3"u8, 4, 0, 0, 0, 0, 0, 0, 0xFF, 0xFB, 0x90, 0]);
        Put("audio/word/sad.v1.ogg", [.. "OggS"u8, 0, 2, 0, 0]);

        (int code, string output, string error) = Import();

        Assert.True(code == 0, error + output);
        JsonNode clip = Json("audio/manifest.json")["clips"]![0]!;
        Assert.Equal("clips/en-GB/word/dad.v1.mp3", clip["file"]!.GetValue<string>());
        Assert.Null(clip["durationMs"]);
        Assert.Equal(0, Run("validate", Path.Combine(Content, "packs", "core-en-ru")).Code);
    }

    [Fact]
    public void Import_DryRun_WritesNothing()
    {
        Put("images/ant.png", Png(512, 512));
        Put("audio/word/ant.v1.wav", Wav(400));
        Dictionary<string, string> before = Snapshot(Content);

        (int code, string output, _) = Import("--dry-run");

        Assert.Equal(0, code);
        Assert.Contains("ничего не записано", output, StringComparison.Ordinal);
        Assert.Contains("новых 2", output, StringComparison.Ordinal);
        Assert.Equal(before, Snapshot(Content));
    }

    [Fact]
    public void Import_MissingInbox_IsAUsageError()
    {
        (int code, _, string error) = Run("assets", "import", "--inbox", Path.Combine(_temp, "nowhere"), "--content", Content);

        Assert.Equal(2, code);
        Assert.Contains("Папки приёма", error, StringComparison.Ordinal);
    }

    // ---- status ----

    [Fact]
    public void Status_OnEmptyContent_ListsEverythingMissing()
    {
        (int code, string output, _) = Status();

        Assert.Equal(0, code);
        Assert.Contains("голос v1 у слов — 0 из 15; картинки у изобразимых слов — 0 из 9", output, StringComparison.Ordinal);
        Assert.Contains("не нужна", output, StringComparison.Ordinal);
        Assert.Contains("/æ/", output, StringComparison.Ordinal);
        Assert.Contains("Минимум пока не набран.", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Status_RequireMinimum_FailsUntilEveryWordHasVoiceAndEveryPicturableWordHasPicture()
    {
        Assert.Equal(1, Status("--require-minimum").Code);

        foreach (string word in AllWords.Take(AllWords.Length - 1))
        {
            Put($"audio/word/{word}.v1.wav", Wav(300));
        }

        foreach (string word in PicturedWords)
        {
            Put($"images/{word}.png", Png(512, 512));
        }

        Assert.Equal(0, Import().Code);
        (int partialCode, string partial, _) = Status("--require-minimum");
        Assert.Equal(1, partialCode);
        Assert.Contains("14 из 15", partial, StringComparison.Ordinal);
        Assert.Contains("Не хватает голоса v1: did.", partial, StringComparison.Ordinal);
        Assert.Equal(0, Status().Code);

        Put("audio/word/did.v1.wav", Wav(300));
        Assert.Equal(0, Import().Code);
        (int fullCode, string full, _) = Status("--require-minimum");
        Assert.Equal(0, fullCode);
        Assert.Contains("Минимум набран.", full, StringComparison.Ordinal);
        Assert.Equal(0, Run("validate", Path.Combine(Content, "packs", "core-en-ru")).Code);
    }

    [Fact]
    public void Status_DoesNotCountAClipWhoseFileIsGone()
    {
        Put("audio/word/ant.v1.wav", Wav(300));
        Assert.Equal(0, Import().Code);
        File.Delete(Path.Combine(Content, "audio", "clips", "en-GB", "word", "ant.v1.wav"));

        Assert.Contains("0 из 15", Status().Output, StringComparison.Ordinal);
    }

    // ---- пакет блока 1 и формат файлов в репозитории ----

    private static readonly (string Id, string Ru)[] ExpectedWords =
    [
        ("ant", "муравей"), ("ants", "муравьи"), ("dad", "папа"), ("sad", "грустный"), ("sit", "сидеть"), ("stand", "стоять"),
        ("sand", "песок"), ("tin", "жестяная банка"), ("tan", "загар"), ("at", "у, в"), ("it", "это"), ("in", "в"),
        ("an", "(артикль)"), ("and", "и"), ("did", "делал"),
    ];

    [Fact]
    public void RepositoryPack_Block1_IsValidWithSixLettersFifteenWordsAndTranslations()
    {
        var source = new DirectoryContentSource(RepoContent);

        PackLoadResult result = PackLoader.Load(source, "packs/core-en-ru", new PackLoadOptions { VerifyAudioFiles = true });

        Assert.True(result.Pack is not null, string.Join("\n", result.Errors));
        ContentPack pack = result.Pack;
        PackBlock block = Assert.Single(pack.Blocks.Blocks);
        Assert.Equal(["a", "i", "t", "n", "d", "s"], block.Letters.Select(l => l.Letter));
        Assert.Equal(ExpectedWords.Select(w => w.Id).Order(), pack.Words.Select(w => w.Id).Order());
        foreach ((string id, string ru) in ExpectedWords)
        {
            Assert.Equal(ru, pack.Words.Single(w => w.Id == id).Translation["ru"]);
        }

        // Каждое слово пишется буквами блока 1.
        HashSet<char> letters = [.. block.Letters.Select(l => l.Letter[0])];
        Assert.All(pack.Words, w => Assert.All(w.Text, c => Assert.Contains(c, letters)));
        Assert.Equal(PicturedWords.Order(), pack.Words.Where(w => w.Imageable).Select(w => w.Id).Order());
    }

    [Fact]
    public void RepositoryPack_Phrases_AreTheFiveFromTheInboxReadme()
    {
        var source = new DirectoryContentSource(RepoContent);
        ContentPack pack = PackLoader.Load(source, "packs/core-en-ru").Pack!;

        Assert.Equal(
            [("a-sad-dad", "a sad dad", "грустный папа"), ("an-ant-in-sand", "an ant in sand", "муравей в песке"), ("an-ant-in-a-tin", "an ant in a tin", "муравей в банке"),
             ("dad-and-an-ant", "dad and an ant", "папа и муравей"), ("sit-in-sand", "sit in sand", "сидеть в песке")],
            pack.Phrases!.Phrases.Select(p => (p.Id, p.En, p.Translation["ru"])));
    }

    [Fact]
    public void RepositoryJsonFiles_AreInTheFormatImportWrites()
    {
        // Иначе первый же импорт молча переформатирует файлы пакета и в git появится шумный diff.
        string[] files = [Path.Combine(RepoContent, "audio", "manifest.json"), Path.Combine(RepoContent, "packs", "core-en-ru", "media.json"),
            .. Directory.EnumerateFiles(Path.Combine(RepoContent, "packs", "core-en-ru", "words"), "*.json")];
        foreach (string file in files)
        {
            Assert.Equal(File.ReadAllText(file), JsonFiles.Serialize(JsonFiles.Read(file)));
        }
    }

    [Fact]
    public void AssetsConfig_ComesFromContentConfig()
    {
        AssetsConfig config = AssetsConfig.Load(RepoContent);

        Assert.Equal(512, config.MinSidePx);
        Assert.Equal(1024, config.WarnSidePx);
        Assert.Equal(3, config.VoicesMax);
        Assert.Equal(150, config.MinDurationMs);
        Assert.Equal(8000, config.MaxPhraseDurationMs);
        Assert.Equal("v1", config.MinimumWordVoice);
    }

    [Fact]
    public void MediaProbe_ReadsSizesAndDurations()
    {
        Assert.True(MediaProbe.TryReadPngSize(Png(640, 480), out int w, out int h));
        Assert.Equal((640, 480), (w, h));
        Assert.True(MediaProbe.TryReadJpegSize(Jpeg(300, 200), out w, out h));
        Assert.Equal((300, 200), (w, h));
        Assert.True(MediaProbe.TryReadWavDurationMs(Wav(1234), out int ms));
        Assert.Equal(1234, ms);
        Assert.False(MediaProbe.TryReadWavDurationMs(Wav(10).AsSpan(0, 30), out _));
    }
}
