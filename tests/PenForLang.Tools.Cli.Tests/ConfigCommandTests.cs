namespace PenForLang.Tools.Cli.Tests;

public class ConfigCommandTests
{
    private static string ContentRoot()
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

    [Fact]
    public void Validate_config_accepts_the_real_config_and_prints_the_hash()
    {
        var output = new StringWriter();

        int exit = PflApp.Run(["validate-config", "--content", ContentRoot()], output, new StringWriter());

        Assert.Equal(ConfigCommands.ExitOk, exit);
        Assert.Matches("config OK: \\d+ keys, config_hash [0-9a-f]{64}", output.ToString());
        Assert.Contains("thresholds.json", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_config_reports_an_owner_key_in_a_foreign_file_with_exit_code_1()
    {
        string root = Path.Combine(Path.GetTempPath(), "pfl-config-" + Guid.NewGuid().ToString("N"));
        try
        {
            string config = Path.Combine(root, "config");
            Directory.CreateDirectory(config);
            foreach (string file in Directory.GetFiles(Path.Combine(ContentRoot(), "config"), "*.json"))
            {
                File.Copy(file, Path.Combine(config, Path.GetFileName(file)));
            }

            string course = Path.Combine(config, "course.json");
            File.WriteAllText(course, File.ReadAllText(course).Replace("\"nominalWeeks\": 12,", "\"nominalWeeks\": 12, \"processErrorsHard\": false,", StringComparison.Ordinal));
            var output = new StringWriter();

            int exit = PflApp.Run(["validate-config", "--content", root], output, new StringWriter());

            Assert.Equal(ConfigCommands.ExitInvalid, exit);
            Assert.Contains("the owner of this key is thresholds.json", output.ToString(), StringComparison.Ordinal);
            Assert.Contains("config INVALID", output.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Validate_config_without_a_config_directory_is_a_usage_error()
    {
        string root = Path.Combine(Path.GetTempPath(), "pfl-config-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var error = new StringWriter();

            int exit = PflApp.Run(["validate-config", "--content", root], new StringWriter(), error);

            Assert.Equal(ConfigCommands.ExitUsage, exit);
            Assert.NotEqual(string.Empty, error.ToString());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Validate_config_runs_the_scoring_loader_so_that_OK_means_the_evaluator_loads()
    {
        string root = Path.Combine(Path.GetTempPath(), "pfl-config-" + Guid.NewGuid().ToString("N"));
        try
        {
            string config = Path.Combine(root, "config");
            Directory.CreateDirectory(config);
            foreach (string file in Directory.GetFiles(Path.Combine(ContentRoot(), "config"), "*.json"))
            {
                File.Copy(file, Path.Combine(config, Path.GetFileName(file)));
            }

            // Комментарий общий валидатор пропускает, а загрузчик оценщика запрещает.
            string scoring = Path.Combine(config, "scoring.json");
            File.WriteAllText(scoring, File.ReadAllText(scoring).Replace("\"version\"", "// comment\n  \"version\"", StringComparison.Ordinal));
            var output = new StringWriter();

            int exit = PflApp.Run(["validate-config", "--content", root], output, new StringWriter());

            Assert.Equal(ConfigCommands.ExitInvalid, exit);
            Assert.Contains("ScoringConfigLoader", output.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
