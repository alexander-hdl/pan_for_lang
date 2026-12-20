namespace PenForLang.Tools.InkLab;

/// <summary>Точка входа: разбор параметров и настройка переключателя стилуса до первого обращения WPF к нему.</summary>
public static class Program
{
    /// <summary>Имя переключателя WPF, отключающего WISP/стилус (ARCHITECTURE.md §7.1, ADR-003).</summary>
    public const string DisableStylusSwitch = "Switch.System.Windows.Input.Stylus.DisableStylusAndTouchSupport";

    /// <summary>Имя переключателя WPF, включающего стилус на WM_POINTER.</summary>
    public const string EnablePointerSupportSwitch = "Switch.System.Windows.Input.Stylus.EnablePointerSupport";

    /// <summary>Запуск приложения.</summary>
    [STAThread]
    public static int Main(string[] args)
    {
        LabOptions options = LabOptions.Parse(args);

        // В runtimeconfig переключатель уже включён (csproj); здесь он задаётся по выбранному источнику: Win32/мышь — стилус WPF выключен,
        // WPF-источники — включён (wpf-pointer ещё и на WM_POINTER).
        bool wpfStylus = options.Source is LabPenSource.WpfStylus or LabPenSource.WpfPointer;
        AppContext.SetSwitch(DisableStylusSwitch, !wpfStylus);
        if (options.Source == LabPenSource.WpfPointer)
        {
            AppContext.SetSwitch(EnablePointerSupportSwitch, true);
        }

        App.Options = options;
        var app = new App();
        return app.Run();
    }
}
