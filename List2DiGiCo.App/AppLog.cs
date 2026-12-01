using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Logging;
using Avalonia.Threading;

namespace List2DiGiCo.App
{
    /// <summary>File log for support: one file per day in the user's log folder, the last <see cref="KeepFiles"/> days kept.
    /// Catches unhandled exceptions (UI thread, background tasks, process) and writes a crash report with an emergency
    /// copy of the open project. Logging never throws.</summary>
    static class AppLog
    {
        const int KeepFiles = 14;
        const long MaxBytes = 4 * 1024 * 1024;
        static readonly object Gate = new object();
        static string _file;
        static bool _installed;

        /// <summary>Returns the open project as JSON, for the crash copy. Set by the main window.</summary>
        public static Func<string> Snapshot;
        /// <summary>Shows a crash message; set by the main window once it is up.</summary>
        public static Action<string> ShowCrash;

        public static string Dir
        {
            get
            {
                string root;
                if (OperatingSystem.IsMacOS()) root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Logs");
                else root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(root)) root = Path.GetTempPath();
                return Path.Combine(root, "List2DiGiCo", "logs");
            }
        }

        /// <summary>Opens today's log, prunes old ones and hooks the crash handlers. Safe to call more than once.</summary>
        public static void Init(string[] args)
        {
            lock (Gate)
            {
                if (_installed) return;
                _installed = true;
            }
            try
            {
                Directory.CreateDirectory(Dir);
                _file = Path.Combine(Dir, "app-" + DateTime.Now.ToString("yyyyMMdd") + ".log");
                foreach (var old in new DirectoryInfo(Dir).GetFiles("app-*.log").OrderByDescending(f => f.Name).Skip(KeepFiles)) TryDelete(old.FullName);
                foreach (var old in new DirectoryInfo(Dir).GetFiles("crash-*").OrderByDescending(f => f.Name).Skip(KeepFiles)) TryDelete(old.FullName);
            }
            catch { _file = null; }

            var asm = typeof(AppLog).Assembly.GetName();
            Info("---- start " + asm.Name + " " + asm.Version + " | " + (OperatingSystem.IsMacOS() ? "macOS " + Environment.OSVersion.Version : Environment.OSVersion.ToString()) + " | .NET " + Environment.Version
                 + " | " + System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant() + (args != null && args.Length > 0 ? " | args: " + string.Join(" ", args) : ""));

            AppDomain.CurrentDomain.UnhandledException += (s, e) => Crash("process", e.ExceptionObject as Exception, true);
            TaskScheduler.UnobservedTaskException += (s, e) => { Error("background task", e.Exception); e.SetObserved(); };
            AppDomain.CurrentDomain.ProcessExit += (s, e) => Info("---- exit");
        }

        /// <summary>UI-thread exceptions: logged with a crash report; the app keeps running when it can.</summary>
        public static void HookDispatcher()
        {
            Dispatcher.UIThread.UnhandledException += (s, e) =>
            {
                Crash("UI", e.Exception, false);
                e.Handled = true;
            };
            Logger.Sink = new Sink();
        }

        public static void Info(string msg) { Write("INFO ", msg); }
        public static void Warn(string msg) { Write("WARN ", msg); }
        public static void Error(string where, Exception ex) { Write("ERROR", where + ": " + Describe(ex)); }

        /// <summary>Logs the exception, writes crash-*.txt with the open project beside it, and tells the user where.</summary>
        public static void Crash(string where, Exception ex, bool fatal)
        {
            Write(fatal ? "FATAL" : "CRASH", where + ": " + Describe(ex));
            string report = null;
            try
            {
                var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                report = Path.Combine(Dir, "crash-" + stamp + ".txt");
                var sb = new StringBuilder();
                sb.AppendLine("List2DiGiCo crash report " + DateTime.Now.ToString("u"));
                sb.AppendLine("Where: " + where + (fatal ? " (fatal)" : ""));
                sb.AppendLine("OS: " + Environment.OSVersion + "  .NET " + Environment.Version);
                sb.AppendLine();
                sb.AppendLine(ex == null ? "(no exception object)" : ex.ToString());
                File.WriteAllText(report, sb.ToString());
                var snap = Snapshot;
                if (snap != null)
                {
                    string json = null;
                    try { json = snap(); } catch (Exception e2) { Write("WARN ", "project copy failed: " + e2.Message); }
                    if (!string.IsNullOrEmpty(json)) File.WriteAllText(Path.Combine(Dir, "crash-" + stamp + ".l2dg"), json);
                }
            }
            catch { report = null; }

            var show = ShowCrash;
            if (show == null || fatal) return;
            var text = "Something went wrong" + (ex != null ? ": " + ex.Message : ".") + "\n\nThe app kept running, but check your last change. "
                       + "A report" + (Snapshot != null ? " and a copy of the project (.l2dg)" : "") + " were saved to:\n" + (report != null ? Dir : "(could not write the log folder)");
            try { Dispatcher.UIThread.Post(() => { try { show(text); } catch { } }); } catch { }
        }

        static string Describe(Exception ex)
        {
            if (ex == null) return "(null)";
            return ex.GetType().Name + ": " + ex.Message + Environment.NewLine + ex.StackTrace
                   + (ex.InnerException != null ? Environment.NewLine + "  inner " + Describe(ex.InnerException) : "");
        }

        static void Write(string level, string msg)
        {
            var f = _file;
            if (f == null) return;
            try
            {
                lock (Gate)
                {
                    var fi = new FileInfo(f);
                    if (fi.Exists && fi.Length > MaxBytes) { TryDelete(f + ".old"); File.Move(f, f + ".old"); }
                    File.AppendAllText(f, DateTime.Now.ToString("HH:mm:ss.fff") + " " + level + " " + msg + Environment.NewLine);
                }
            }
            catch { }
        }

        static void TryDelete(string f) { try { File.Delete(f); } catch { } }

        /// <summary>Avalonia's own errors (not its binding / layout chatter) go to the log too.</summary>
        sealed class Sink : ILogSink
        {
            public bool IsEnabled(LogEventLevel level, string area) { return level >= LogEventLevel.Error; }
            public void Log(LogEventLevel level, string area, object source, string messageTemplate) { Write("AVLN ", area + ": " + messageTemplate); }
            public void Log(LogEventLevel level, string area, object source, string messageTemplate, params object[] propertyValues)
            {
                Write("AVLN ", area + ": " + messageTemplate + (propertyValues != null && propertyValues.Length > 0 ? " | " + string.Join(", ", propertyValues) : ""));
            }
        }
    }
}
