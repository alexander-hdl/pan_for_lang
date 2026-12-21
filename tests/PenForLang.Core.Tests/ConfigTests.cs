using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using PenForLang.Core.Config;

namespace PenForLang.Core.Tests;

/// <summary>T1.17: проверка и снимок конфигурации (ARCHITECTURE.md §3.6) на настоящих файлах <c>content/config</c> и их порче.</summary>
public class ConfigTests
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

    /// <summary>Настоящие файлы <c>content/config</c> в памяти: их можно портить, не трогая диск.</summary>
    private static InMemoryContentSource RealConfig()
    {
        var source = new InMemoryContentSource();
        foreach (string file in Directory.GetFiles(Path.Combine(RepoRoot(), "content", "config"), "*.json"))
        {
            source.Add("config/" + Path.GetFileName(file), File.ReadAllText(file));
        }

        return source;
    }

    private static string Text(InMemoryContentSource source, string file)
    {
        using var reader = new StreamReader(source.Open("config/" + file + ".json"));
        return reader.ReadToEnd();
    }

    /// <summary>Вставляет свойство(а) сразу после поля <c>schema</c> файла.</summary>
    private static InMemoryContentSource Inject(InMemoryContentSource source, string file, string properties)
    {
        string text = Text(source, file);
        int at = text.IndexOf("\"schema\"", StringComparison.Ordinal);
        int lineEnd = text.IndexOf('\n', at);
        return source.Add("config/" + file + ".json", text.Insert(lineEnd, "\n  " + properties + ","));
    }

    private static InMemoryContentSource Replace(InMemoryContentSource source, string file, string from, string to)
    {
        string text = Text(source, file);
        Assert.Contains(from, text, StringComparison.Ordinal);
        return source.Add("config/" + file + ".json", text.Replace(from, to, StringComparison.Ordinal));
    }

    private static IEnumerable<string> Errors(ConfigValidationReport report) =>
        report.Issues.Where(i => i.Severity == ConfigIssueSeverity.Error).Select(i => i.ToString());

    [Fact]
    public void Real_config_is_valid_and_loads_into_a_snapshot()
    {
        ConfigValidationReport report = ConfigValidator.Validate(RealConfig());

        Assert.Empty(Errors(report));
        Assert.NotNull(report.Snapshot);
        Assert.Equal(64, report.Snapshot.ConfigHash.Length);
        Assert.Equal(report.Snapshot.ConfigHash, ConfigLoader.Load(RealConfig()).ConfigHash);
    }

    [Fact]
    public void Every_schema_key_exists_in_its_file_and_every_new_file_key_is_in_the_schema()
    {
        // Схема и файлы не расходятся: это страхует от опечатки в таблице схемы.
        ConfigValidationReport report = ConfigValidator.Validate(RealConfig());
        Assert.DoesNotContain(report.Issues, i => i.Message.StartsWith("required key", StringComparison.Ordinal) || i.Message == "unknown key");
        Assert.Equal(ConfigSchema.Entries.Count(e => e.File == "learner"), report.KeyCounts["learner"]);
    }

    [Fact]
    public void Key_defined_in_two_files_is_caught()
    {
        InMemoryContentSource source = Inject(RealConfig(), "course", "\"slowBand\": 0.10");

        ConfigValidationReport report = ConfigValidator.Validate(source);

        Assert.False(report.IsValid);
        Assert.Null(report.Snapshot);
        Assert.Contains(Errors(report), e => e.Contains("slowBand", StringComparison.Ordinal) && e.Contains("more than one file", StringComparison.Ordinal)
            && e.Contains("course.json", StringComparison.Ordinal) && e.Contains("thresholds.json", StringComparison.Ordinal));
        Assert.Throws<ConfigException>(() => ConfigLoader.Load(source));
    }

    [Fact]
    public void Key_that_is_a_value_in_one_file_and_a_section_in_another_is_caught()
    {
        // scoring.json: joins — раздел; thresholds.json получает значение с тем же путём.
        InMemoryContentSource source = Inject(RealConfig(), "thresholds", "\"joins\": 5");

        Assert.Contains(Errors(ConfigValidator.Validate(source)), e => e.Contains("is a value in", StringComparison.Ordinal) && e.Contains("joins", StringComparison.Ordinal));
    }

    [Fact]
    public void Owner_key_in_another_file_is_caught()
    {
        // Число «до 2 новых слов» принадлежит thresholds.json; копия в learner.json — нарушение владельца (и неизвестный ключ).
        InMemoryContentSource source = Inject(RealConfig(), "learner", "\"activeWords\": { \"newPerSessionMax\": 2 }");

        IEnumerable<string> errors = Errors(ConfigValidator.Validate(source)).ToList();

        Assert.Contains(errors, e => e.Contains("the owner of this key is thresholds.json", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("more than one file", StringComparison.Ordinal));
    }

    [Fact]
    public void Unknown_key_is_caught()
    {
        InMemoryContentSource source = Inject(RealConfig(), "learner", "\"vocab\": { \"newPerWeekMaxx\": 10 }");

        Assert.Contains(Errors(ConfigValidator.Validate(source)), e => e.Contains("vocab.newPerWeekMaxx", StringComparison.Ordinal) && e.Contains("unknown key", StringComparison.Ordinal));
    }

    [Fact]
    public void Unknown_file_and_missing_file_are_caught()
    {
        InMemoryContentSource unknown = RealConfig().Add("config/extra.json", "{ \"schema\": \"pfl.config.extra/1\" }");
        Assert.Contains(Errors(ConfigValidator.Validate(unknown)), e => e.Contains("unknown config file", StringComparison.Ordinal));

        var missing = new InMemoryContentSource();
        Assert.Contains(Errors(ConfigValidator.Validate(missing)), e => e.Contains("file is missing", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("thresholds", "\"slowBand\": 0.10", "\"slowBand\": \"0.1\"", "slowBand")]
    [InlineData("thresholds", "\"letter\": 3000", "\"letter\": 3000.5", "latencyMs.letter")]
    [InlineData("thresholds", "\"processErrorsHard\": false", "\"processErrorsHard\": 0", "processErrorsHard")]
    [InlineData("thresholds", "\"memoryDelaysMs\": [1000, 3000, 6000, 10000]", "\"memoryDelaysMs\": [1000, \"3000\"]", "support.memoryDelaysMs")]
    [InlineData("learner", "\"box1\": \"nextSession\"", "\"box1\": 1", "leitner.box1")]
    [InlineData("course", "\"required\": [\"I\"", "\"required\": [1", "capitals.reducedTrack.required")]
    public void Wrong_value_type_is_caught(string file, string from, string to, string key)
    {
        InMemoryContentSource source = Replace(RealConfig(), file, from, to);

        Assert.Contains(Errors(ConfigValidator.Validate(source)), e => e.Contains(key, StringComparison.Ordinal) && e.Contains("expected", StringComparison.Ordinal));
    }

    [Fact]
    public void Missing_required_key_and_wrong_schema_name_are_caught()
    {
        InMemoryContentSource source = Replace(RealConfig(), "course", "\"maxLeadWeeks\": 1", "\"maxLeadWeeksX\": 1");
        Assert.Contains(Errors(ConfigValidator.Validate(source)), e => e.Contains("maxLeadWeeks", StringComparison.Ordinal) && e.Contains("required key is missing", StringComparison.Ordinal));

        source = Replace(RealConfig(), "course", "pfl.config.course/1", "pfl.config.learner/1");
        Assert.Contains(Errors(ConfigValidator.Validate(source)), e => e.Contains("schema", StringComparison.Ordinal));
    }

    [Fact]
    public void Hash_is_stable_under_key_order_whitespace_and_comments_and_changes_with_a_value()
    {
        ConfigSnapshot baseline = ConfigLoader.Load(RealConfig());

        // Переписываем thresholds.json: ключи в обратном порядке, без комментариев, с другими пробелами.
        InMemoryContentSource source = RealConfig();
        JsonNode node = JsonNode.Parse(Text(source, "thresholds"), null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip })!;
        source.Add("config/thresholds.json", Reverse(node).ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        Assert.Equal(baseline.ConfigHash, ConfigLoader.Load(source).ConfigHash);

        // Служебные поля (version, meta) в хеш не входят.
        InMemoryContentSource bumped = Replace(RealConfig(), "learner", "\"version\": \"1.0.0\"", "\"version\": \"9.9.9\"");
        Assert.Equal(baseline.ConfigHash, ConfigLoader.Load(bumped).ConfigHash);

        // Одно число поменялось — хеш другой.
        InMemoryContentSource changed = Replace(RealConfig(), "thresholds", "\"slowBand\": 0.10", "\"slowBand\": 0.11");
        Assert.NotEqual(baseline.ConfigHash, ConfigLoader.Load(changed).ConfigHash);
    }

    [Fact]
    public void Hash_does_not_depend_on_which_file_holds_a_key_only_on_the_keys()
    {
        var a = ConfigSnapshot.FromRawValues(new Dictionary<string, string> { ["x.b"] = "1", ["x.a"] = "[1, 2]" });
        var b = ConfigSnapshot.FromRawValues(new Dictionary<string, string> { ["x.a"] = "[1,2]", ["x.b"] = "1" });
        var c = ConfigSnapshot.FromRawValues(new Dictionary<string, string> { ["x.a"] = "[2,1]", ["x.b"] = "1" });

        Assert.Equal(a.ConfigHash, b.ConfigHash);
        Assert.NotEqual(a.ConfigHash, c.ConfigHash);
    }

    [Fact]
    public void Typed_getters_read_values_and_reject_wrong_types()
    {
        ConfigSnapshot s = ConfigLoader.Load(RealConfig());

        Assert.Equal(2, s.GetInt(ConfigKeys.ActiveWordsNewPerSessionMax));
        Assert.False(s.GetBool(ConfigKeys.ProcessErrorsHard));
        Assert.Equal(0.10, s.GetDouble("slowBand"), 9);
        Assert.Equal("nextSession", s.GetString("leitner.box1"));
        Assert.Equal(ImmutableArray.Create(1000, 3000, 6000, 10000), s.GetIntArray("support.memoryDelaysMs"));
        Assert.Equal(ImmutableArray.Create("selection", "execution"), s.GetStringArray("implicitCredit.dictationAxes"));
        Assert.Equal(0.70, s.GetDouble(ConfigKeys.JoinsHighMinHeight), 9);
        Assert.Throws<KeyNotFoundException>(() => s.GetInt("no.such.key"));
        Assert.Throws<InvalidOperationException>(() => s.GetInt("slowBand"));
        Assert.Throws<InvalidOperationException>(() => s.GetString("slowBand"));
    }

    [Fact]
    public void Overlay_replaces_values_recomputes_the_hash_and_keeps_the_original()
    {
        ConfigSnapshot s = ConfigLoader.Load(RealConfig());

        ConfigSnapshot over = s.Overlay(new Dictionary<string, string> { ["slowBand"] = "0.2", ["feedback.instantCues"] = "true" });

        Assert.Equal(0.10, s.GetDouble("slowBand"), 9);
        Assert.Equal(0.2, over.GetDouble("slowBand"), 9);
        Assert.True(over.GetBool("feedback.instantCues"));
        Assert.NotEqual(s.ConfigHash, over.ConfigHash);
        Assert.Same(s, s.Overlay(new Dictionary<string, string>()));
        Assert.Throws<ConfigException>(() => s.Overlay(new Dictionary<string, string> { ["slowBand"] = "\"fast\"" }));
        Assert.Throws<ConfigException>(() => s.Overlay(new Dictionary<string, string> { ["slowBand"] = "{}" }));
    }

    [Fact]
    public void Experiment_conditions_are_validated_against_the_configuration()
    {
        const string Conditions = "\"conditions\": [ { \"id\": \"C1\", \"overrides\": { \"slowBand\": 0.2 } } ]";
        const string Assignments = "\"assignments\": [ { \"profile\": \"*\", \"items\": [\"letter/zaner-bloser/t\"], \"condition\": \"C1\", \"from\": \"2026-11-02\" } ]";
        string ok = Conditions + ", " + Assignments;
        InMemoryContentSource source = Replace(RealConfig(), "experiments", "\"conditions\": [],\n  \"assignments\": []", ok);
        Assert.Empty(Errors(ConfigValidator.Validate(source)));
        Assert.Equal(["C1"], ExperimentResolver.FromSnapshot(ConfigLoader.Load(source)).ConditionIds);

        // Ключа с таким именем в конфигурации нет.
        InMemoryContentSource unknownKey = Replace(RealConfig(), "experiments", "\"conditions\": [],\n  \"assignments\": []", ok.Replace("slowBand", "slowBandX", StringComparison.Ordinal));
        Assert.Contains(Errors(ConfigValidator.Validate(unknownKey)), e => e.Contains("no such configuration key", StringComparison.Ordinal));

        // Тип значения не совпадает с типом ключа.
        InMemoryContentSource wrongType = Replace(RealConfig(), "experiments", "\"conditions\": [],\n  \"assignments\": []", ok.Replace("0.2", "\"fast\"", StringComparison.Ordinal));
        Assert.Contains(Errors(ConfigValidator.Validate(wrongType)), e => e.Contains("does not match type", StringComparison.Ordinal));
    }

    private static JsonObject Reverse(JsonNode node)
    {
        var result = new JsonObject();
        foreach ((string name, JsonNode? value) in ((JsonObject)node).Reverse().ToList())
        {
            JsonNode? child = value;
            ((JsonObject)node).Remove(name);
            result.Add(name, child is JsonObject o ? Reverse(o) : child);
        }

        return result;
    }
}
