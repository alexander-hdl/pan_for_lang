using System.CommandLine;
using System.Globalization;
using PenForLang.Core.Config;

namespace PenForLang.Tools.Cli;

/// <summary>Команда <c>pfl validate-config</c>: проверка <c>content/config</c> (ARCHITECTURE.md §3.6, T1.17).</summary>
public static class ConfigCommands
{
    /// <summary>Код завершения: конфигурация корректна (предупреждения допускаются).</summary>
    public const int ExitOk = 0;

    /// <summary>Код завершения: в конфигурации есть ошибки.</summary>
    public const int ExitInvalid = 1;

    /// <summary>Код завершения: ошибка использования (корень контента или каталога <c>config</c> нет).</summary>
    public const int ExitUsage = 2;

    /// <summary>Команда <c>validate-config [--content root]</c>.</summary>
    public static Command CreateValidateConfigCommand()
    {
        var content = new Option<string?>("--content") { Description = "Content root with config/ (default: found upwards from the current directory)." };
        var command = new Command("validate-config", "Validate content/config: every key in exactly one file, known keys and types, key owners, experiment conditions. Prints the config hash.");
        command.Options.Add(content);
        command.SetAction(parseResult =>
            ValidateConfig(parseResult.GetValue(content), parseResult.InvocationConfiguration.Output, parseResult.InvocationConfiguration.Error));
        return command;
    }

    /// <summary>Выполняет <c>validate-config</c>.</summary>
    /// <param name="contentRoot">Корень контента или <c>null</c> — искать вверх от текущего каталога.</param>
    /// <param name="output">Вывод отчёта.</param>
    /// <param name="error">Вывод ошибок использования.</param>
    /// <returns>Код завершения процесса.</returns>
    public static int ValidateConfig(string? contentRoot, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        string? root = contentRoot ?? StyleCommands.FindContentRoot();
        if (root is null || !Directory.Exists(Path.Combine(root, ConfigLoader.DefaultDirectory)))
        {
            error.WriteLine("Content root with a config/ directory not found (use --content).");
            return ExitUsage;
        }

        ConfigValidationReport report = ConfigValidator.Validate(new DirectoryContentSource(root));
        foreach ((string file, int count) in report.KeyCounts)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {file + ".json",-22} {count,4} keys"));
        }

        foreach (ConfigIssue issue in report.Issues.OrderByDescending(i => i.Severity))
        {
            output.WriteLine(issue);
        }

        int errors = report.Issues.Count(i => i.Severity == ConfigIssueSeverity.Error);
        if (report.Snapshot is { } snapshot && errors == 0)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"config OK: {snapshot.Values.Count} keys, config_hash {snapshot.ConfigHash}"));
            return ExitOk;
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"config INVALID: {errors} error(s)"));
        return ExitInvalid;
    }
}
