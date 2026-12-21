using PenForLang.Core;
using PenForLang.Core.Config;
using PenForLang.Lesson.Exercises;

namespace PenForLang.Lesson.Tests;

/// <summary>Адаптер «ConfigSnapshot → CompletionConfig»: значения настоящего <c>thresholds.json</c> и понятные ошибки.</summary>
public class CompletionConfigReaderTests
{
    private static string RepoRoot()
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

    private static InMemoryContentSource RealConfig()
    {
        var source = new InMemoryContentSource();
        foreach (string file in Directory.GetFiles(Path.Combine(RepoRoot(), "content", "config"), "*.json"))
        {
            source.Add("config/" + Path.GetFileName(file), File.ReadAllText(file));
        }

        return source;
    }

    private static ConfigSnapshot Real() => ConfigLoader.Load(RealConfig());

    private static ConfigSnapshot Without(params string[] keys) =>
        ConfigSnapshot.FromRawValues(Real().Values.Where(kv => !keys.Contains(kv.Key)));

    [Fact]
    public void RealThresholds_FillEveryField_MillisecondsBecomeTimeSpan()
    {
        CompletionConfig c = CompletionConfigReader.FromSnapshot(Real());

        Assert.Equal(TimeSpan.FromMilliseconds(2500), c.Word.TEndMin);
        Assert.Equal(3.0, c.Word.TEndMedianFactor);
        Assert.Equal(TimeSpan.FromMilliseconds(6000), c.Word.TEndMax);
        Assert.Equal(0.90, c.Word.MinProgress);
        Assert.True(c.Word.RequireRightOfEnd);
        Assert.Equal(TimeSpan.FromMilliseconds(6000), c.Word.AskAfter);

        Assert.Equal(TimeSpan.FromMilliseconds(1200), c.Letter.TEndMin);
        Assert.Equal(3.0, c.Letter.TEndMedianFactor);
        Assert.Equal(TimeSpan.FromMilliseconds(6000), c.Letter.TEndMax);
        Assert.Equal(0.95, c.Letter.MinProgress);
        Assert.False(c.Letter.RequireRightOfEnd);
        Assert.Equal(TimeSpan.FromMilliseconds(6000), c.Letter.AskAfter);

        Assert.Equal(10, c.PauseStatsMinSamples);
    }

    [Fact]
    public void ChangedSnapshot_ChangesResult()
    {
        ConfigSnapshot changed = Real().Overlay(new Dictionary<string, string>
        {
            ["thresholds.completion.letter.tEndMinMs"] = "1500",
            ["thresholds.completion.word.requireRightOfEnd"] = "false",
            ["thresholds.completion.pauseStatsMinSamples"] = "7",
        });
        CompletionConfig c = CompletionConfigReader.FromSnapshot(changed);
        Assert.Equal(TimeSpan.FromMilliseconds(1500), c.Letter.TEndMin);
        Assert.False(c.Word.RequireRightOfEnd);
        Assert.Equal(7, c.PauseStatsMinSamples);
    }

    [Fact]
    public void MissingKeys_AreAllNamedInOneError()
    {
        var ex = Assert.Throws<ConfigException>(() => CompletionConfigReader.FromSnapshot(
            Without("thresholds.completion.word.askAfterMs", "thresholds.completion.pauseStatsMinSamples")));
        Assert.Contains("thresholds.completion.word.askAfterMs", ex.Message, StringComparison.Ordinal);
        Assert.Contains("thresholds.completion.pauseStatsMinSamples", ex.Message, StringComparison.Ordinal);
        Assert.Contains("missing", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WrongType_IsReportedWithKey()
    {
        ConfigSnapshot bad = ConfigSnapshot.FromRawValues(Real().Values.Select(kv =>
            kv.Key == "thresholds.completion.letter.minProgress" ? new KeyValuePair<string, string>(kv.Key, "\"high\"") : kv));
        var ex = Assert.Throws<ConfigException>(() => CompletionConfigReader.FromSnapshot(bad));
        Assert.Contains("thresholds.completion.letter.minProgress", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InconsistentNumbers_AreReportedAsConfigError()
    {
        // AskAfter меньше TEndMax: вопрос «Дописал?» опередил бы автозавершение.
        // Мимо Overlay (он уже сверяет значения): снимок, собранный из сырых значений, адаптер обязан проверить сам.
        ConfigSnapshot bad = ConfigSnapshot.FromRawValues(Real().Values.Select(kv =>
            kv.Key == "thresholds.completion.word.askAfterMs" ? new KeyValuePair<string, string>(kv.Key, "3000") : kv));
        var ex = Assert.Throws<ConfigException>(() => CompletionConfigReader.FromSnapshot(bad));
        Assert.Contains("thresholds.completion.word", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void HugeMilliseconds_AreReportedAsConfigError_NotOverflow()
    {
        ConfigSnapshot bad = ConfigSnapshot.FromRawValues(Real().Values.Select(kv =>
            kv.Key == "thresholds.completion.letter.tEndMaxMs" ? new KeyValuePair<string, string>(kv.Key, "1e30") : kv));
        var ex = Assert.Throws<ConfigException>(() => CompletionConfigReader.FromSnapshot(bad));
        Assert.Contains("thresholds.completion.letter.tEndMaxMs", ex.Message, StringComparison.Ordinal);
    }
}
