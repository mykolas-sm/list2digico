using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace List2DiGiCo.App
{
    public class App : Application
    {
        public override void Initialize() { AvaloniaXamlLoader.Load(this); A11yNames.Hook(); if (OperatingSystem.IsMacOS()) MacMenu.AppMenu(this); }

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
                HookFileOpen(desktop);
            }
            base.OnFrameworkInitializationCompleted();
        }

        /// <summary>macOS opens documents (Finder double-click, drop on the Dock icon) with an Apple event, not a command-line
        /// argument: before the main window exists the file waits in Program.StartFile, afterwards it is imported directly.</summary>
        void HookFileOpen(IClassicDesktopStyleApplicationLifetime desktop)
        {
            var act = TryGetFeature(typeof(IActivatableLifetime)) as IActivatableLifetime;
            if (act == null) return;
            act.Activated += (s, e) =>
            {
                var fe = e as FileActivatedEventArgs;
                if (fe == null) return;
                foreach (var item in fe.Files)
                {
                    var path = item.TryGetLocalPath();
                    if (string.IsNullOrEmpty(path)) continue;
                    var main = desktop.MainWindow as MainWindow;
                    if (main != null) main.OpenFromSystem(path); else Program.StartFile = path;
                    break;   // one document at a time: the app holds one project
                }
            };
        }
    }
}
