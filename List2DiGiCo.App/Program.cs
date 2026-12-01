using System;
using Avalonia;
using Avalonia.Media.Fonts;

namespace List2DiGiCo.App
{
    /// <summary>Registers all fonts embedded in Assets/Fonts under the fonts:App scheme.</summary>
    sealed class AppFontCollection : EmbeddedFontCollection
    {
        public AppFontCollection() : base(
            new Uri("fonts:App", UriKind.Absolute),
            new Uri("avares://List2DiGiCo/Assets/Fonts", UriKind.Absolute))
        { }
    }

    static class Program
    {
        /// <summary>Optional first argument: a list file (PDF / XLSX / CSV) to import on start.</summary>
        public static string StartFile;

        [STAThread]
        public static void Main(string[] args)
        {
            AppLog.Init(args);
            // legacy code pages (Excel ANSI CSV, Baltic 1257) referenced directly, so a trimmed Mac / Windows build always keeps them
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            if (args.Length > 0) StartFile = args[0];
            try { BuildAvaloniaApp().StartWithClassicDesktopLifetime(args); }
            catch (Exception ex) { AppLog.Crash("startup / main loop", ex, true); throw; }
        }

        public static AppBuilder BuildAvaloniaApp()
        {
            return AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .ConfigureFonts(fm => fm.AddFontCollection(new AppFontCollection()))
                .AfterSetup(_ => AppLog.HookDispatcher());   // replaces LogToTrace: Avalonia errors go to the app log
        }
    }
}
