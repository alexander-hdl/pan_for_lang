using System.Collections.Immutable;
using PenForLang.Application.Assets;
using PenForLang.Core;
using PenForLang.Curriculum.Pack;
using PenForLang.Lesson.Exercises;

namespace PenForLang.Application.Tests;

public class AssetTests
{
    private static readonly ContentPack Real = LessonTestSupport.Pack();
    private static readonly AudioKey Cat = new("word/cat");
    private static readonly string[] ImageFiles = ["media/words/a.png", "media/words/b.png"];

    private static AssetResolver Resolver(params string[] clips) => new(LessonTestSupport.WithClips(Real, clips), LessonTestSupport.Config());

    [Fact]
    public void Real_manifests_are_empty_so_nothing_resolves()
    {
        var resolver = new AssetResolver(Real, LessonTestSupport.Config());
        Assert.Null(resolver.ResolveAudio(Cat, VoicePolicy.Fixed, new Pcg32(1)));
        Assert.Null(resolver.ResolveAudio(Cat, VoicePolicy.Rotate, new Pcg32(1)));
    }

    [Fact]
    public void Fixed_voice_is_the_configured_one_even_when_several_voices_exist()
    {
        AssetResolver resolver = Resolver("word/cat#v2", "word/cat#v1", "word/cat#v3");
        for (ulong seed = 0; seed < 40; seed++)
        {
            AudioClipRef? clip = resolver.ResolveAudio(Cat, VoicePolicy.Fixed, new Pcg32(seed));
            Assert.Equal("word/cat#v1", clip!.ClipKey.Value);
            Assert.Equal("v1", clip.Voice);
        }
    }

    [Fact]
    public void Fixed_voice_missing_gives_null_not_another_voice()
    {
        Assert.Null(Resolver("word/cat#v2").ResolveAudio(Cat, VoicePolicy.Fixed, new Pcg32(1)));
    }

    [Fact]
    public void Rotate_is_deterministic_by_seed_and_uses_every_voice()
    {
        AssetResolver resolver = Resolver("word/cat#v1", "word/cat#v2", "word/cat#v3", "word/dog#v1");
        string Pick(ulong seed) => resolver.ResolveAudio(Cat, VoicePolicy.Rotate, new Pcg32(seed))!.ClipKey.Value;

        Assert.Equal(Pick(7), Pick(7));
        var seen = new HashSet<string>(Enumerable.Range(0, 60).Select(i => Pick((ulong)i)));
        Assert.Equal(["word/cat#v1", "word/cat#v2", "word/cat#v3"], seen.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Unknown_key_gives_null()
    {
        Assert.Null(Resolver("word/cat#v1").ResolveAudio(new AudioKey("word/dog"), VoicePolicy.Rotate, new Pcg32(1)));
    }

    [Fact]
    public void Image_comes_from_the_word_images_and_is_null_when_there_are_none()
    {
        string text = Real.Words.First().Text;
        var plain = new AssetResolver(Real, LessonTestSupport.Config());
        Assert.Null(plain.ResolveImage(new ItemRef(ItemKind.Word, text, null), new Pcg32(1)));

        ContentPack withImages = LessonTestSupport.WithImages(Real, text, "media/words/b.png", "media/words/a.png");
        var resolver = new AssetResolver(withImages, LessonTestSupport.Config());
        string? first = resolver.ResolveImage(new ItemRef(ItemKind.Word, text, null), new Pcg32(5));
        Assert.Contains(first, ImageFiles);
        Assert.Equal(first, resolver.ResolveImage(new ItemRef(ItemKind.Word, text, null), new Pcg32(5)));
        Assert.Null(resolver.ResolveImage(new ItemRef(ItemKind.Word, "no-such-word", null), new Pcg32(5)));
    }

    [Fact]
    public async Task Playback_plays_found_clips_and_logs_missing_without_throwing()
    {
        var audio = new RecordingAudioService();
        var log = new ListAssetLog();
        var playback = new AudioPlayback(Resolver("word/cat#v1"), audio, log);
        var stimulus = new PlayAudio([Cat, new AudioKey("word/dog")], VoicePolicy.Fixed);

        PlaybackResult result = await playback.PlayAsync(stimulus, 3, CancellationToken.None);

        Assert.Equal([new AudioKey("word/cat#v1")], result.Played);
        Assert.Equal([new MissingAsset(MissingAssetKinds.Audio, "word/dog")], result.Missing);
        Assert.Equal(result.Missing, log.Items);
        Assert.Equal([(new AudioKey("word/cat#v1"), AudioChannel.Speech)], audio.Played);
    }

    [Fact]
    public async Task Playback_with_empty_manifest_reports_every_key_and_plays_nothing()
    {
        var audio = new RecordingAudioService();
        var playback = new AudioPlayback(new AssetResolver(Real, LessonTestSupport.Config()), audio);
        PlaybackResult result = await playback.PlayAsync(new PlayAudio([Cat]), 1, CancellationToken.None);
        Assert.Empty(result.Played);
        Assert.Single(result.Missing);
        Assert.Empty(audio.Played);
    }

    [Fact]
    public async Task Playback_treats_a_failing_player_as_missing_but_honours_cancellation()
    {
        var audio = new RecordingAudioService();
        audio.FailOn.Add("word/cat#v1");
        var playback = new AudioPlayback(Resolver("word/cat#v1"), audio);
        PlaybackResult result = await playback.PlayAsync(new PlayAudio([Cat], VoicePolicy.Fixed), 1, CancellationToken.None);
        Assert.Single(result.Missing);

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => playback.PlayAsync(new PlayAudio([Cat], VoicePolicy.Fixed), 1, cts.Token));
    }

    [Fact]
    public void Image_presenter_logs_missing_image_but_still_gives_the_translation()
    {
        string text = Real.Words.First(w => w.Translation.ContainsKey("ru")).Text;
        var log = new ListAssetLog();
        var presenter = new ImagePresenter(new AssetResolver(Real, LessonTestSupport.Config()), "ru", log);

        ResolvedImage image = presenter.Resolve(new ShowImage(new ItemRef(ItemKind.Word, text, null), ImageTiming.AsPrompt, ShowTranslation: true), 1);

        Assert.Null(image.Path);
        Assert.False(string.IsNullOrEmpty(image.Translation));
        Assert.Equal([new MissingAsset(MissingAssetKinds.Image, text)], log.Items);
    }

    [Fact]
    public void Image_presenter_finds_a_present_image_without_logging()
    {
        string text = Real.Words.First().Text;
        var log = new ListAssetLog();
        var resolver = new AssetResolver(LessonTestSupport.WithImages(Real, text, "media/words/x.png"), LessonTestSupport.Config());
        ResolvedImage image = new ImagePresenter(resolver, "ru", log).Resolve(new ShowImage(new ItemRef(ItemKind.Word, text, null), ImageTiming.AfterAnswer), 1);
        Assert.Equal("media/words/x.png", image.Path);
        Assert.Null(image.Translation);
        Assert.Empty(log.Items);
    }

    [Fact]
    public void Collecting_log_keeps_each_asset_once_and_forwards_only_new_ones()
    {
        var inner = new ListAssetLog();
        var log = new CollectingAssetLog(inner);
        var a = new MissingAsset(MissingAssetKinds.Audio, "word/cat");
        log.Missing(a);
        log.Missing(a);
        log.Missing(new MissingAsset(MissingAssetKinds.Image, "cat"));
        Assert.Equal(2, log.Items.Count);
        Assert.Equal(2, inner.Items.Count);
    }
}
