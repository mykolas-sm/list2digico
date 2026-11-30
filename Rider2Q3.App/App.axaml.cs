using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace Rider2Q3.App
{
    public class App : Application
    {
        public override void Initialize() { AvaloniaXamlLoader.Load(this); A11yNames.Hook(); }

        public override void OnFrameworkInitializationCompleted()
        {
            var desktop = ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
            if (desktop != null)
            {
                // Boot screen first; the main window is built once it is on screen, and the boot screen stays at least ~1.2 s.
                var boot = new BootScreen();
                desktop.MainWindow = boot;
                boot.Opened += (s, e) => DispatcherTimer.RunOnce(() =>
                {
                    try
                    {
                        boot.SetStatus("Loading…");
                        var main = new MainWindow();
                        desktop.MainWindow = main;
                        main.Show();
                    }
                    catch (Exception ex) { AppLog.Crash("building the main window", ex, true); throw; }
                    finally { boot.Close(); }
                }, TimeSpan.FromMilliseconds(1200));
            }
            base.OnFrameworkInitializationCompleted();
        }
    }
}
