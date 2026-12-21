using System.Collections.Immutable;
using PenForLang.Core;
using PenForLang.Core.Config;
using PenForLang.Curriculum.Pack;

namespace PenForLang.Application.Tests;

/// <summary>Реальные конфигурация и пакет из <c>content/</c> и тестовые двойники.</summary>
internal static class LessonTestSupport
{
    private static readonly Lazy<InMemoryContentSource> Content = new(LoadContent);

    public static InMemoryContentSource Source => Content.Value;

    public static ConfigSnapshot Config() => ConfigLoader.Load(Source);

    public static ContentPack Pack()
    {
        PackLoadResult result = PackLoader.Load(Source, "packs/core-en-ru");
        return result.Pack ?? throw new InvalidOperationException("The real pack does not load: " + string.Join("; ", result.Errors));
    }

    public static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "PenForLang.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("PenForLang.sln not found above the test binaries.");
    }

    /// <summary>Пакет с заданными клипами в манифесте аудио.</summary>
    public static ContentPack WithClips(ContentPack pack, params string[] keys) => pack with
    {
        Audio = new AudioManifest
        {
            Schema = PackSchemas.AudioManifest,
            Clips =
            [
                .. keys.Select(k => new AudioClip
                {
                    Key = k, File = k.Replace('/', '_').Replace('#', '_') + ".wav", Accent = "en-GB", Lang = "en", Voice = "tts:x", Kind = "word",
                    Sha256 = new string('0', 64), Source = "tts-build", License = "own",
                }),
            ],
        },
    };

    /// <summary>Пакет, в котором у слова заданы картинки.</summary>
    public static ContentPack WithImages(ContentPack pack, string wordText, params string[] images) => pack with
    {
        WordFiles =
        [
            .. pack.WordFiles.Select(f => f with
            {
                File = f.File with { Words = [.. f.File.Words.Select(w => w.Text == wordText ? w with { Images = [.. images] } : w)] },
            }),
        ],
    };

    private static InMemoryContentSource LoadContent()
    {
        string root = Path.Combine(RepoRoot(), "content");
        var source = new InMemoryContentSource();
        foreach (string dir in new[] { "config", "packs", "exercises", "audio" })
        {
            foreach (string file in Directory.GetFiles(Path.Combine(root, dir), "*.json", SearchOption.AllDirectories))
            {
                source.Add(Path.GetRelativePath(root, file).Replace('\\', '/'), File.ReadAllText(file));
            }
        }

        return source;
    }
}

/// <summary>Аудио-плеер, который записывает вызовы; по ключу из <c>FailOn</c> бросает исключение.</summary>
internal sealed class RecordingAudioService : IAudioService
{
    public List<(AudioKey Key, AudioChannel Channel)> Played { get; } = [];

    public HashSet<string> FailOn { get; } = [];

    public Task PlayAsync(AudioKey key, AudioChannel channel, CancellationToken ct)
    {
        if (FailOn.Contains(key.Value))
        {
            throw new IOException("cannot play " + key.Value);
        }

        Played.Add((key, channel));
        return Task.CompletedTask;
    }

    public Task PreloadAsync(IReadOnlyCollection<AudioKey> keys, CancellationToken ct) => Task.CompletedTask;

    public void StopAll()
    {
    }
}
