namespace PenForLang.Architecture.Tests;

/// <summary>
/// Разрешённый граф прямых ссылок между проектами (R5, ARCHITECTURE.md §2.3): V0 плюс педагогическая сторона (T0.9a).
/// Список — верхняя граница: проект вправе ссылаться на подмножество. Новый проект или новая ссылка
/// требуют осознанной правки этого файла (и сверки с §2.3).
/// </summary>
/// <remarks>
/// Остаётся отличие от §2.3, вызванное отсутствием <c>Evaluation.Abstractions</c> (T0.9b, помечено «до T0.9b»):
/// Evaluation ссылается на Ink и Glyphs напрямую, а Learner и Lesson не ссылаются на оценщик вовсе
/// (без Evaluation.Abstractions им нечего импортировать; ссылку на Evaluation R5 не разрешает намеренно).
/// Ссылки Glyphs→Curriculum, Platform.Windows→Application, Testing→Lesson, App.Wpf→Infrastructure по §2.3 разрешены
/// (верхняя граница), но проекты V0 их пока не используют.
/// </remarks>
public static class AllowedGraph
{
    public const string Prefix = "PenForLang.";

    public static readonly IReadOnlyDictionary<string, IReadOnlyCollection<string>> Direct =
        new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.Ordinal)
        {
            [Prefix + "Core"] = [],
            [Prefix + "Ink"] = [Prefix + "Core"],
            [Prefix + "Curriculum"] = [Prefix + "Core"],
            [Prefix + "Glyphs"] = [Prefix + "Core", Prefix + "Curriculum"],
            [Prefix + "Learner"] = [Prefix + "Core", Prefix + "Curriculum"], // до T0.9b: без Evaluation.Abstractions
            [Prefix + "Lesson"] = [Prefix + "Core", Prefix + "Ink", Prefix + "Learner"], // до T0.9b: без Evaluation.Abstractions
            [Prefix + "Reporting"] = [Prefix + "Core", Prefix + "Learner", Prefix + "Glyphs"],
            [Prefix + "Application"] = [Prefix + "Core", Prefix + "Lesson", Prefix + "Reporting"],
            // Порты хранения лежат в Application (R5); типы Learner Infrastructure получает транзитивно (Application → Lesson → Learner).
            [Prefix + "Infrastructure"] = [Prefix + "Core", Prefix + "Application"],
            [Prefix + "Evaluation"] = [Prefix + "Core", Prefix + "Ink", Prefix + "Glyphs"], // v0: без Evaluation.Abstractions
            [Prefix + "Platform.Windows"] = [Prefix + "Core", Prefix + "Ink", Prefix + "Application"],
            [Prefix + "Wpf.Controls"] = [Prefix + "Core", Prefix + "Ink", Prefix + "Glyphs"],
            [Prefix + "App.Wpf"] =
            [
                Prefix + "Core", Prefix + "Ink", Prefix + "Glyphs", Prefix + "Evaluation",
                Prefix + "Platform.Windows", Prefix + "Wpf.Controls", Prefix + "Infrastructure",
            ],
            // Assessment (решение оркестратора): адаптер оценщика к порту IAttemptEvaluator из Application. Application не может
            // ссылаться на Evaluation (граф R5), поэтому адаптер — отдельная продуктовая сборка; потребители: App.Wpf (позже) и тесты/инструменты.
            [Prefix + "Assessment"] = [Prefix + "Core", Prefix + "Ink", Prefix + "Glyphs", Prefix + "Evaluation", Prefix + "Application"],
            // Testing → Application: InMemoryProgressDatabase реализует порты хранения из Application; Testing → Lesson: AutoExerciseHost.
            [Prefix + "Testing"] = [Prefix + "Core", Prefix + "Ink", Prefix + "Glyphs", Prefix + "Evaluation", Prefix + "Lesson", Prefix + "Application"],
            [Prefix + "Tools.Cli"] =
            [
                Prefix + "Core", Prefix + "Ink", Prefix + "Glyphs", Prefix + "Evaluation", Prefix + "Testing",
                Prefix + "Curriculum", // T1.12: pfl validate загружает контент-пакет
            ],
            // InkLab (V0.9) — инструмент разработчика: может ссылаться на продуктовые сборки, продукт на него — нет.
            // Вкладки «Глифы» и «Разбор» (T0.1 и далее) добавят Evaluation; пока он не нужен.
            [Prefix + "Tools.InkLab"] =
            [
                Prefix + "Core", Prefix + "Ink", Prefix + "Glyphs", Prefix + "Platform.Windows", Prefix + "Wpf.Controls",
            ],
        };

    /// <summary>Доменные проекты (R2): ARCHITECTURE.md §2.4. Перечислены и будущие: проверяются те, что уже существуют.</summary>
    public static readonly IReadOnlyCollection<string> DomainProjects =
    [
        Prefix + "Core",
        Prefix + "Ink",
        Prefix + "Glyphs",
        Prefix + "Evaluation",
        Prefix + "Evaluation.Abstractions",
        Prefix + "Curriculum",
        Prefix + "Learner",
        Prefix + "Lesson",
        Prefix + "Reporting",
        Prefix + "Assessment",
    ];

    /// <summary>Проекты с дополнительным запретом SIMD-интринсиков (A19): Evaluation и Core (Core.Geometry).</summary>
    public static readonly IReadOnlyCollection<string> IntrinsicsBannedProjects =
    [
        Prefix + "Core",
        Prefix + "Evaluation",
    ];

    /// <summary>Символы, которые обязаны быть в <c>BannedSymbols.Domain.txt</c> (R2, R3).</summary>
    public static readonly IReadOnlyCollection<string> RequiredDomainBans =
    [
        "P:System.DateTime.Now",
        "P:System.DateTime.UtcNow",
        "P:System.Environment.TickCount",
        "P:System.Environment.TickCount64",
        "T:System.Diagnostics.Stopwatch",
        "T:System.Random",
        "M:System.Guid.NewGuid()",
        "T:System.Threading.Tasks.Parallel",
        "M:System.Threading.Tasks.Task.Run(System.Action)",
        "T:System.IO.File",
        "T:System.IO.Directory",
        "T:System.Console",
        "N:System.Net.Http",
        "N:System.Net.Sockets",
    ];

    /// <summary>Символы, обязательные в <c>BannedSymbols.Numeric.txt</c> (A19).</summary>
    public static readonly IReadOnlyCollection<string> RequiredNumericBans =
    [
        "N:System.Runtime.Intrinsics",
        "T:System.Numerics.Vector`1",
    ];
}
