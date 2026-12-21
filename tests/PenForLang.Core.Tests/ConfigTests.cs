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
    public void Owner_key_in_another_file_is_caught()
    {
        // Число «до 2 новых слов» принадлежит thresholds.json; копия в learner.json — нарушение владельца (и неизвестный ключ).
        InMemoryContentSource source = Inject(RealConfig(), "learner", "\"activeWords\": { \"newPerSessionMax\": 2 }");

        IEnumerable<string> errors = Errors(ConfigValidator.Validate(source)).ToList();

        Assert.Contains(errors, e => e.Contains("the owner of this key is thresholds.json", StringComparison.Ordinal));
    }

    [Fact]
    public void Key_not_in_the_schema_of_its_file_is_caught_even_if_another_file_defines_it()
    {
        InMemoryContentSource source = Inject(RealConfig(), "course", "\"slowBand\": 0.10");

        ConfigValidationReport report = ConfigValidator.Validate(source);

        Assert.False(report.IsValid);
        Assert.Null(report.Snapshot);
        Assert.Contains(Errors(report), e => e.Contains("course.json slowBand", StringComparison.Ordinal) && e.Contains("unknown key", StringComparison.Ordinal));
        Assert.Throws<ConfigException>(() => ConfigLoader.Load(source));
    }

    [Fact]
    public void Pending_owner_key_in_a_foreign_file_is_caught()
    {
        // hyp.localMargin принадлежит scoring.json; в V0 его там ещё нет, но другой файл определять его не вправе.
        InMemoryContentSource source = Inject(RealConfig(), "thresholds", "\"hyp\": { \"localMargin\": 0.1 }");

        Assert.Contains(Errors(ConfigValidator.Validate(source)), e => e.Contains("the owner of this key is scoring.json", StringComparison.Ordinal));
    }

    [Fact]
    public void Duplicate_property_in_one_object_is_caught()
    {
        InMemoryContentSource source = Replace(RealConfig(), "course", "\"maxLeadWeeks\": 1", "\"maxLeadWeeks\": 1, \"maxLeadWeeks\": 2");

        Assert.Contains(Errors(ConfigValidator.Validate(source)), e => e.Contains("duplicate property name", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("word", "\"askAfterMs\": 6000 },   // «Дописал?»", "\"askAfterMs\": 5000 },   // «Дописал?»")]
    [InlineData("letter", "\"requireRightOfEnd\": false, \"askAfterMs\": 6000", "\"requireRightOfEnd\": false, \"askAfterMs\": 1000")]
    public void Ask_after_earlier_than_auto_completion_limit_is_caught(string kind, string from, string to)
    {
        InMemoryContentSource source = Replace(RealConfig(), "thresholds", from, to);

        IEnumerable<string> errors = Errors(ConfigValidator.Validate(source)).ToList();

        // Ошибка ровно у того вида, который правили.
        Assert.Contains(errors, e => e.Contains($"completion.{kind}.askAfterMs", StringComparison.Ordinal) && e.Contains("must not be less than tEndMaxMs", StringComparison.Ordinal));
        string other = kind == "word" ? "letter" : "word";
        Assert.DoesNotContain(errors, e => e.Contains($"completion.{other}.askAfterMs", StringComparison.Ordinal));
    }

    [Fact]
    public void Removed_completion_key_is_unknown_and_lapse_box_is_present()
    {
        InMemoryContentSource source = Replace(RealConfig(), "thresholds", "\"tEndMedianFactor\": 3.0, \"tEndMaxMs\": 6000, \"minProgress\": 0.90,", "\"tEndMedianFactor\": 3.0, \"tEndMaxMs\": 6000, \"askIfProgressBelow\": 0.9, \"minProgress\": 0.90,");
        Assert.Contains(Errors(ConfigValidator.Validate(source)), e => e.Contains("askIfProgressBelow", StringComparison.Ordinal));

        ConfigSnapshot s = ConfigLoader.Load(RealConfig());
        Assert.Equal(1, s.GetInt("learner.leitner.lapseBox.default"));
        Assert.Equal(4, s.GetInt("learner.leitner.lapseBox.fromBoxAtLeast"));
        Assert.Equal(2, s.GetInt("learner.leitner.lapseBox.toBox"));
        Assert.False(s.GetBool("thresholds.completion.letter.requireRightOfEnd"));
        Assert.Equal(6000, s.GetInt("thresholds.completion.letter.askAfterMs"));
        Assert.True(s.Contains("learner.leitner.meaningLapseBox.toBox"));
    }

    [Fact]
    public void Key_with_a_dot_in_its_name_is_caught()
    {
        InMemoryContentSource source = Replace(RealConfig(), "course", "\"maxLeadWeeks\": 1", "\"maxLeadWeeks\": 1, \"a.b\": 2");

        Assert.Contains(Errors(ConfigValidator.Validate(source)), e => e.Contains("must not contain '.'", StringComparison.Ordinal));
    }

    [Fact]
    public void Same_logical_path_in_different_files_does_not_collide_because_the_file_name_is_part_of_the_key()
    {
        ConfigSnapshot s = ConfigLoader.Load(RealConfig());

        Assert.True(s.Contains("learner.status.capital.processWindow"));
        Assert.True(s.Contains("scoring.joins.highMinHeight"));
        Assert.False(s.Contains("status.capital.processWindow"));
        Assert.True(s.Contains("experiments.conditions"));
    }

    [Fact]
    public void Schema_version_must_match_exactly()
    {
        InMemoryContentSource source = Replace(RealConfig(), "course", "pfl.config.course/1", "pfl.config.course/10");

        Assert.Contains(Errors(ConfigValidator.Validate(source)), e => e.Contains("expected exactly 'pfl.config.course/1'", StringComparison.Ordinal));
    }

    [Fact]
    public void Scheduler_block_replacements_follow_the_methodology_table()
    {
        // М §14.8: блок 3 — копия в E37 вместо E15 и E38 вместо части E14; блок 4 (диктант) — E39 вместо E16, до N слов по ключу.
        ConfigSnapshot s = ConfigLoader.Load(RealConfig());

        Assert.Equal("E15", s.GetString("scheduler.blockReplacements.block3.copyInE37.replaces"));
        Assert.Equal("E14", s.GetString("scheduler.blockReplacements.block3.e38.replacesPartOf"));
        Assert.Equal("E16", s.GetString("scheduler.blockReplacements.block4.e39.replaces"));
        string limitKey = s.GetString("scheduler.blockReplacements.block4.e39.maxWordsKey");
        Assert.Equal("learner.vocab.dictationPictureSlotsMax", limitKey);
        Assert.True(s.Contains(limitKey));
        Assert.False(s.Contains("scheduler.dictationPictureSlotsMax"));
    }

    [Fact]
    public void Every_public_ConfigKeys_constant_exists_in_the_schema_and_in_the_real_configuration()
    {
        ConfigSnapshot s = ConfigLoader.Load(RealConfig());
        string[] keys = [.. typeof(ConfigKeys).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!)];
        Assert.NotEmpty(keys);

        foreach (string key in keys)
        {
            // ключ — лист или раздел с листьями
            Assert.True(s.Contains(key) || s.Values.Keys.Any(k => k.StartsWith(key + ".", StringComparison.Ordinal)), key);
            string file = key[..key.IndexOf('.', StringComparison.Ordinal)];
            if (!ConfigSchema.IsLegacy(file))
            {
                string path = key[(file.Length + 1)..];
                Assert.True(
                    ConfigSchema.Entries.Any(e => e.File == file && (e.Path == path || e.Path.StartsWith(path + ".", StringComparison.Ordinal))),
                    key);
            }
        }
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
    public void File_hash_changes_only_when_that_file_changes()
    {
        ConfigSnapshot baseline = ConfigLoader.Load(RealConfig());

        // Правка learner.json: хеш scoring (его используют оценщик и кеш эталонов, §6.6) остаётся прежним.
        ConfigSnapshot learnerChanged = ConfigLoader.Load(Replace(RealConfig(), "learner", "\"newPerWeekMax\": 10", "\"newPerWeekMax\": 9"));
        Assert.Equal(baseline.HashOf("scoring"), learnerChanged.HashOf("scoring"));
        Assert.Equal(baseline.HashOf("thresholds"), learnerChanged.HashOf("thresholds"));
        Assert.NotEqual(baseline.HashOf("learner"), learnerChanged.HashOf("learner"));
        Assert.NotEqual(baseline.ConfigHash, learnerChanged.ConfigHash);

        // Правка scoring.json — меняет хеш scoring.
        ConfigSnapshot scoringChanged = ConfigLoader.Load(Replace(RealConfig(), "scoring", "\"highMinHeight\": 0.7", "\"highMinHeight\": 0.71"));
        Assert.NotEqual(baseline.HashOf("scoring"), scoringChanged.HashOf("scoring"));
        Assert.Equal(baseline.HashOf("learner"), scoringChanged.HashOf("learner"));
    }

    [Fact]
    public void Hash_is_pinned_on_a_small_fixture_and_numbers_are_taken_as_written()
    {
        var snapshot = ConfigSnapshot.FromRawValues(new Dictionary<string, string>
        {
            ["b.y"] = " [ 1 , 2.50 ] ",
            ["a.x"] = "0.10",
            ["a.z"] = "\"text\"",
        });

        // Закреплённое значение: канонический JSON {"a.x":0.10,"a.z":"text","b.y":[1,2.50]}.
        Assert.Equal("017ea64b44b95ccc21d21cb18cf45c90f1a813dd8281259ed372f3392b5fb97d", snapshot.ConfigHash);
        Assert.Equal("bdc30aef26ce3aecb5595719bc5c1a014ac60fe632bc49027768e711259143e6", snapshot.HashOf("a"));

        // «Как записано»: 0.1 и 0.10 — разные хеши.
        var other = ConfigSnapshot.FromRawValues(new Dictionary<string, string> { ["a.x"] = "0.1", ["a.z"] = "\"text\"", ["b.y"] = "[1,2.50]" });
        Assert.NotEqual(snapshot.ConfigHash, other.ConfigHash);
    }

    [Fact]
    public void Hash_ignores_input_order_but_not_array_order()
    {
        var a = ConfigSnapshot.FromRawValues(new Dictionary<string, string> { ["x.b"] = "1", ["x.a"] = "[1, 2]" });
        var b = ConfigSnapshot.FromRawValues(new Dictionary<string, string> { ["x.a"] = "[1,2]", ["x.b"] = "1" });
        var c = ConfigSnapshot.FromRawValues(new Dictionary<string, string> { ["x.a"] = "[2,1]", ["x.b"] = "1" });

        Assert.Equal(a.ConfigHash, b.ConfigHash);
        Assert.NotEqual(a.ConfigHash, c.ConfigHash);
    }

    [Fact]
    public void FromRawValues_rejects_keys_without_a_file_and_value_versus_section_conflicts()
    {
        Assert.Throws<ArgumentException>(() => ConfigSnapshot.FromRawValues(new Dictionary<string, string> { ["nofile"] = "1" }));
        Assert.Throws<ArgumentException>(() => ConfigSnapshot.FromRawValues(new Dictionary<string, string> { ["a.b"] = "1", ["a.b.c"] = "2" }));
    }

    [Fact]
    public void Typed_getters_read_values_and_reject_wrong_types()
    {
        ConfigSnapshot s = ConfigLoader.Load(RealConfig());

        Assert.Equal(2, s.GetInt(ConfigKeys.ActiveWordsNewPerSessionMax));
        Assert.False(s.GetBool(ConfigKeys.ProcessErrorsHard));
        Assert.Equal(0.10, s.GetDouble("thresholds.slowBand"), 9);
        Assert.Equal("nextSession", s.GetString("learner.leitner.box1"));
        Assert.Equal(ImmutableArray.Create(1000, 3000, 6000, 10000), s.GetIntArray("thresholds.support.memoryDelaysMs"));
        Assert.Equal(ImmutableArray.Create("selection", "execution"), s.GetStringArray("learner.implicitCredit.dictationAxes"));
        Assert.Equal(0.70, s.GetDouble(ConfigKeys.JoinsHighMinHeight), 9);
        Assert.Throws<KeyNotFoundException>(() => s.GetInt("no.such.key"));
        Assert.Throws<InvalidOperationException>(() => s.GetInt("thresholds.slowBand"));
        Assert.Throws<InvalidOperationException>(() => s.GetString("thresholds.slowBand"));
    }

    [Fact]
    public void Overlay_replaces_values_recomputes_the_hashes_and_keeps_the_original()
    {
        ConfigSnapshot s = ConfigLoader.Load(RealConfig());

        ConfigSnapshot over = s.Overlay(new Dictionary<string, string> { ["thresholds.slowBand"] = "0.2", ["learner.vocab.newPerWeekMax"] = "7" });

        Assert.Equal(0.10, s.GetDouble("thresholds.slowBand"), 9);
        Assert.Equal(0.2, over.GetDouble("thresholds.slowBand"), 9);
        Assert.Equal(7, over.GetInt("learner.vocab.newPerWeekMax"));
        Assert.NotEqual(s.ConfigHash, over.ConfigHash);
        Assert.NotEqual(s.HashOf("thresholds"), over.HashOf("thresholds"));
        Assert.Equal(s.HashOf("scoring"), over.HashOf("scoring"));
        Assert.Same(s, s.Overlay(new Dictionary<string, string>()));
    }

    [Theory]
    [InlineData("thresholds.slowBandX", "0.2", "no such configuration key")]        // опечатка в ключе
    [InlineData("feedback.instantCues", "true", "no such configuration key")]       // ключа пока нет в заготовке feedback.json
    [InlineData("thresholds.activeWords", "1", "is a section")]                     // значение против раздела
    [InlineData("thresholds.slowBand.deeper", "1", "conflicts with an existing value")]   // раздел под значением
    [InlineData("thresholds.slowBand", "\"fast\"", "does not match type")]          // тип
    [InlineData("thresholds.slowBand", "{}", "must be a value")]                    // объект
    [InlineData("thresholds.slowBand", "0,2", "not valid JSON")]
    [InlineData("scoring.joins.highMinHeight", "\"x\"", "does not match the kind")]    // у файлов V0 схемы нет: вид как у текущего значения
    [InlineData("scoring.joins.highMinHeight", "[0.7]", "does not match the kind")]
    [InlineData("thresholds.completion.word.askAfterMs", "1000", "must not be less than tEndMaxMs")]   // согласованность — на результате наложения
    [InlineData("thresholds.completion.letter.tEndMaxMs", "9000", "must not be less than tEndMaxMs")]
    public void Overlay_rejects_bad_overrides(string key, string raw, string expected)
    {
        ConfigSnapshot s = ConfigLoader.Load(RealConfig());

        ConfigException ex = Assert.Throws<ConfigException>(() => s.Overlay(new Dictionary<string, string> { [key] = raw }));

        Assert.Contains(ex.Issues, i => i.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void Experiment_conditions_are_validated_against_the_configuration()
    {
        const string Conditions = "\"conditions\": [ { \"id\": \"C1\", \"overrides\": { \"thresholds.slowBand\": 0.2 } } ]";
        const string Assignments = "\"assignments\": [ { \"profile\": \"*\", \"items\": [\"letter/zaner-bloser/t\"], \"condition\": \"C1\", \"from\": \"2026-11-02\" } ]";
        string ok = Conditions + ", " + Assignments;
        InMemoryContentSource source = Replace(RealConfig(), "experiments", "\"conditions\": [],\n  \"assignments\": []", ok);
        Assert.Empty(Errors(ConfigValidator.Validate(source)));
        Assert.Equal(["C1"], ExperimentResolver.FromSnapshot(ConfigLoader.Load(source)).ConditionIds);

        // Ключа с таким именем в конфигурации нет.
        InMemoryContentSource unknownKey = Replace(RealConfig(), "experiments", "\"conditions\": [],\n  \"assignments\": []", ok.Replace("thresholds.slowBand", "thresholds.slowBandX", StringComparison.Ordinal));
        Assert.Contains(Errors(ConfigValidator.Validate(unknownKey)), e => e.Contains("no such configuration key", StringComparison.Ordinal));

        // Тип значения не совпадает с типом ключа.
        InMemoryContentSource wrongType = Replace(RealConfig(), "experiments", "\"conditions\": [],\n  \"assignments\": []", ok.Replace("0.2", "\"fast\"", StringComparison.Ordinal));
        Assert.Contains(Errors(ConfigValidator.Validate(wrongType)), e => e.Contains("does not match type", StringComparison.Ordinal));
    }

    [Fact]
    public void Override_of_a_legacy_key_must_keep_the_kind_of_the_current_value_in_both_overlay_and_experiments()
    {
        ConfigSnapshot s = ConfigLoader.Load(RealConfig());
        Assert.Equal(0.9, s.Overlay(new Dictionary<string, string> { ["scoring.joins.highMinHeight"] = "0.9" }).GetDouble("scoring.joins.highMinHeight"), 9);

        // Булево: true/false — один вид.
        string flag = s.Values.First(kv => kv.Key.StartsWith("lesson.", StringComparison.Ordinal) && (kv.Value is "true" or "false")).Key;
        Assert.Equal(s.GetBool(flag) ? "false" : "true", s.Overlay(new Dictionary<string, string> { [flag] = s.GetBool(flag) ? "false" : "true" }).GetRaw(flag));

        const string Assignments = "\"assignments\": [ { \"profile\": \"*\", \"items\": [\"x\"], \"condition\": \"C1\", \"from\": \"2026-11-02\" } ]";
        InMemoryContentSource source = Replace(RealConfig(), "experiments", "\"conditions\": [],\n  \"assignments\": []",
            "\"conditions\": [ { \"id\": \"C1\", \"overrides\": { \"scoring.joins.highMinHeight\": \"x\" } } ], " + Assignments);

        Assert.Contains(Errors(ConfigValidator.Validate(source)), e => e.Contains("scoring.joins.highMinHeight", StringComparison.Ordinal) && e.Contains("does not match the kind", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("{ \"a\": 1 }")]
    [InlineData("null")]
    public void Experiment_condition_with_an_object_or_null_value_is_an_error_for_the_validator_like_for_overlay(string value)
    {
        const string Assignments = "\"assignments\": [ { \"profile\": \"*\", \"items\": [\"x\"], \"condition\": \"C1\", \"from\": \"2026-11-02\" } ]";
        InMemoryContentSource source = Replace(RealConfig(), "experiments", "\"conditions\": [],\n  \"assignments\": []",
            "\"conditions\": [ { \"id\": \"C1\", \"overrides\": { \"thresholds.slowBand\": " + value + " } } ], " + Assignments);

        Assert.NotEmpty(Errors(ConfigValidator.Validate(source)));
        ConfigSnapshot s = ConfigLoader.Load(RealConfig());
        Assert.Throws<ConfigException>(() => s.Overlay(new Dictionary<string, string> { ["thresholds.slowBand"] = value }));
    }

    [Fact]
    public void Experiment_condition_that_breaks_ask_after_consistency_is_an_error()
    {
        const string Assignments = "\"assignments\": [ { \"profile\": \"*\", \"items\": [\"x\"], \"condition\": \"C1\", \"from\": \"2026-11-02\" } ]";
        InMemoryContentSource source = Replace(RealConfig(), "experiments", "\"conditions\": [],\n  \"assignments\": []",
            "\"conditions\": [ { \"id\": \"C1\", \"overrides\": { \"thresholds.completion.word.askAfterMs\": 1000 } } ], " + Assignments);

        Assert.Contains(Errors(ConfigValidator.Validate(source)), e => e.Contains("condition 'C1'", StringComparison.Ordinal) && e.Contains("must not be less than tEndMaxMs", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("{ \"schema\": \"pfl.config.course/1\", \"maxLeadWeeks\": ", "not valid JSON")]      // обрезанный файл
    [InlineData("{ \"schema\": \"pfl.config.course/1\", \"maxLeadWeeks\": 1, }", "not valid JSON")]   // висячая запятая
    public void Broken_json_in_a_file_is_reported_not_thrown(string content, string expected)
    {
        InMemoryContentSource source = RealConfig().Add("config/course.json", content);

        Assert.Contains(Errors(ConfigValidator.Validate(source)), e => e.Contains("course.json", StringComparison.Ordinal) && e.Contains(expected, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public void Read_failure_of_the_source_is_an_error_in_the_report_without_a_stack(Type exceptionType)
    {
        var source = new FailingSource(RealConfig(), "config/course.json", (Exception)Activator.CreateInstance(exceptionType, "disk is gone")!);

        ConfigValidationReport report = ConfigValidator.Validate(source);

        string error = Assert.Single(Errors(report), e => e.Contains("course.json", StringComparison.Ordinal));
        Assert.Contains("cannot read the file: disk is gone", error, StringComparison.Ordinal);
        Assert.DoesNotContain(" at ", error, StringComparison.Ordinal);
        Assert.False(report.IsValid);
    }

    [Fact]
    public void Process_is_owned_by_scoring_json_and_a_copy_elsewhere_is_caught()
    {
        InMemoryContentSource source = Inject(RealConfig(), "thresholds", "\"process\": { \"x\": 1 }");

        Assert.Contains(Errors(ConfigValidator.Validate(source)), e => e.Contains("the owner of this key is scoring.json", StringComparison.Ordinal));
    }

    [Fact]
    public void Duplicate_field_inside_an_experiment_assignment_or_condition_is_an_error()
    {
        const string Condition = "{ \"id\": \"C1\", \"overrides\": { \"thresholds.slowBand\": 0.2 } }";
        ExperimentResolver.Parse("[" + Condition + "]", "[ { \"profile\": \"*\", \"items\": [\"x\"], \"condition\": \"C1\", \"from\": \"2026-11-02\" } ]");

        ConfigException twoFrom = Assert.Throws<ConfigException>(() => ExperimentResolver.Parse(
            "[" + Condition + "]",
            "[ { \"profile\": \"*\", \"items\": [\"x\"], \"condition\": \"C1\", \"from\": \"2026-11-02\", \"from\": \"2027-01-01\" } ]"));
        Assert.Contains(twoFrom.Issues, i => i.Contains("duplicate field", StringComparison.Ordinal));

        ConfigException twoId = Assert.Throws<ConfigException>(() => ExperimentResolver.Parse("[ { \"id\": \"C1\", \"id\": \"C2\" } ]", "[]"));
        Assert.Contains(twoId.Issues, i => i.Contains("duplicate field", StringComparison.Ordinal));
    }

    /// <summary>Источник, у которого чтение одного файла падает указанным исключением.</summary>
    private sealed class FailingSource(IContentSource inner, string failingPath, Exception failure) : IContentSource
    {
        public bool Exists(string relativePath) => inner.Exists(relativePath);

        public Stream Open(string relativePath) => relativePath == failingPath ? throw failure : inner.Open(relativePath);

        public IReadOnlyList<string> List(string relativeDirectory) => inner.List(relativeDirectory);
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
