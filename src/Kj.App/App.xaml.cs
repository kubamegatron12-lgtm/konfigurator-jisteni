using System.IO;
using System.Windows;
using System.Windows.Threading;
using Kj.Core;

namespace Kj.App;

public partial class App : Application
{
    /// <summary>Umístění dat uživatele. Přenosná verze (…-portable.exe) ukládá data do složky „Konfigurator-data“ vedle sebe,
    /// pokud je zapisovatelná; jinak a v instalované verzi se používá profil uživatele (%APPDATA%), stejně jako ve verzi 1.x.</summary>
    public static string StorePath { get; } = ResolveStorePath();
    public static bool Portable { get; private set; }
    static string ResolveStorePath()
    {
        try
        {
            if (Environment.GetCommandLineArgs().Contains("--selftest"))
            {
                var t = Path.Combine(Path.GetTempPath(), "kj-selftest-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(t);
                return Path.Combine(t, "db-user.json");
            }
            var exe = Environment.ProcessPath ?? "";
            if (Path.GetFileNameWithoutExtension(exe).EndsWith("portable", StringComparison.OrdinalIgnoreCase))
            {
                var dir = Path.Combine(Path.GetDirectoryName(exe)!, "Konfigurator-data");
                Directory.CreateDirectory(dir);
                var probe = Path.Combine(dir, ".zapis"); File.WriteAllText(probe, ""); File.Delete(probe);
                Portable = true;
                var path = Path.Combine(dir, "db-user.json");
                // první spuštění přenosné verze převezme data z profilu uživatele
                if (!File.Exists(path) && File.Exists(Session.DefaultStorePath())) File.Copy(Session.DefaultStorePath(), path);
                return path;
            }
        }
        catch { }
        return Session.DefaultStorePath();
    }
    public static string LogPath => Path.Combine(Path.GetDirectoryName(StorePath)!, "chyby.log");

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUiError;
        AppDomain.CurrentDomain.UnhandledException += (_, a) => Log(a.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, a) => { Log(a.Exception); a.SetObserved(); };
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("cs-CZ");
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("cs-CZ");
        try { FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(System.Windows.Markup.XmlLanguage.GetLanguage("cs-CZ"))); } catch { }
        base.OnStartup(e);
        try
        {
            var w = new MainWindow(e.Args);
            MainWindow = w;
            w.Show();
        }
        catch (Exception ex)
        {
            Log(ex);
            MessageBox.Show("Aplikaci se nepodařilo spustit:\n\n" + ex.Message + $"\n\nPodrobnosti jsou v souboru:\n{LogPath}", Defs.APP_NAME, MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    void OnUiError(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log(e.Exception);
        e.Handled = true;
        try
        {
            MessageBox.Show(MainWindow, "Nastala neočekávaná chyba. Aplikace pokračuje, rozpracovaná zakázka zůstává zachována.\n\n" + e.Exception.Message +
                $"\n\nPodrobnosti jsou v souboru:\n{LogPath}", Defs.APP_NAME, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch { }
    }

    public static void Log(Exception? ex)
    {
        if (ex == null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {Defs.APP_VER}\n{ex}\n\n");
        }
        catch { }
    }

    /// <summary>Tmavé / světlé prostředí: nativní téma Windows (Fluent) a barvy panelů a výkresu.</summary>
    public static void ApplyTheme(bool dark)
    {
        var app = Current;
#pragma warning disable WPF0001
        app.ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
        Theme.Apply(app.Resources, dark);
        // tlačítka nástrojové lišty odvozená od stylů nativního tématu
        var bs = new Style(typeof(System.Windows.Controls.Button), app.TryFindResource(typeof(System.Windows.Controls.Button)) as Style);
        bs.Setters.Add(new Setter(System.Windows.Controls.Control.PaddingProperty, new Thickness(6, 3, 6, 3)));
        bs.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(1, 0, 1, 0)));
        bs.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 32.0));
        bs.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 30.0));
        bs.Setters.Add(new Setter(System.Windows.Controls.Control.BackgroundProperty, System.Windows.Media.Brushes.Transparent));
        bs.Setters.Add(new Setter(System.Windows.Controls.Control.BorderBrushProperty, System.Windows.Media.Brushes.Transparent));
        bs.Setters.Add(new Setter(UIElement.FocusableProperty, false));
        bs.Setters.Add(new Setter(System.Windows.Controls.ToolTipService.InitialShowDelayProperty, 400));
        app.Resources["KjToolButton"] = bs;
        var ts = new Style(typeof(System.Windows.Controls.Primitives.ToggleButton), app.TryFindResource(typeof(System.Windows.Controls.Primitives.ToggleButton)) as Style);
        ts.Setters.Add(new Setter(System.Windows.Controls.Control.PaddingProperty, new Thickness(6, 3, 6, 3)));
        ts.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(1, 0, 1, 0)));
        ts.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 30.0));
        ts.Setters.Add(new Setter(UIElement.FocusableProperty, false));
        app.Resources["KjToolToggle"] = ts;
    }
}
