using System;
using Avalonia;

namespace Rider2Q3.App
{
    static class Program
    {
        /// <summary>Optional first argument: a list file (PDF / XLSX / CSV) to import on start.</summary>
        public static string StartFile;

        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Length > 0) StartFile = args[0];
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }

        public static AppBuilder BuildAvaloniaApp()
        {
            return AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
        }
    }
}
