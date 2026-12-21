using System.Collections.Immutable;
using System.CommandLine;
using System.Globalization;
using PenForLang.Core.Config;
using PenForLang.Evaluation.Config;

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

        var source = new DirectoryContentSource(root);
        ConfigValidationReport report = ConfigValidator.Validate(source);
        ImmutableArray<ConfigIssue> extra = CheckScoringLoads(source);
        report = report with { Issues = report.Issues.AddRange(extra) };
        foreach ((string file, int count) in report.KeyCounts)
        {
            string hash = report.Snapshot is { } snap && count > 0 ? "  " + snap.HashOf(file) : string.Empty;
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {file + ".json",-22} {count,4} keys{hash}"));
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

    /// <summary>
    /// Прогоняет строгий загрузчик оценщика (<see cref="ScoringConfigLoader"/>): «config OK» должно значить, что оценщик загрузится
    /// (общий валидатор допускает комментарии, загрузчик оценщика — нет).
    /// </summary>
    private static ImmutableArray<ConfigIssue> CheckScoringLoads(DirectoryContentSource source)
    {
        if (!source.Exists(ScoringConfig.DefaultPath))
        {
            return [];
        }

        try
        {
            _ = ScoringConfigLoader.Load(source);
            return [];
        }
        catch (ScoringConfigException ex)
        {
            return [.. ex.Issues.Select(i => new ConfigIssue(ConfigIssueSeverity.Error, "scoring", null, "ScoringConfigLoader: " + i))];
        }
    }
}
