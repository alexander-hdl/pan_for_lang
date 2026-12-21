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
    public void Validate_config_reports_a_duplicated_key_with_exit_code_1()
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
            File.WriteAllText(course, File.ReadAllText(course).Replace("\"nominalWeeks\": 12,", "\"nominalWeeks\": 12, \"slowBand\": 0.1,", StringComparison.Ordinal));
            var output = new StringWriter();

            int exit = PflApp.Run(["validate-config", "--content", root], output, new StringWriter());

            Assert.Equal(ConfigCommands.ExitInvalid, exit);
            Assert.Contains("slowBand", output.ToString(), StringComparison.Ordinal);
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
}
