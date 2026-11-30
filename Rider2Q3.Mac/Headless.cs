using System;
using System.IO;

namespace Rider2Q3.Mac
{
    /// <summary>Command-line showfile writer; same arguments and result as the Windows app's --write.</summary>
    static class Headless
    {
        /// <summary>--write template.ses out.ses inputs.tsv outputs.tsv [IN MONO STEREO]. Log goes to stdout and out.ses.txt.</summary>
        public static int Write(string[] a)
        {
            if (a.Length < 5)
            {
                Console.Error.WriteLine("usage: Rider2Q3 --write template.ses out.ses inputs.(tsv|csv|xlsx) outputs.(tsv|csv|xlsx) [IN MONO STEREO]");
                return 2;
            }
            try
            {
                var lib = Library.Load(Paths.ConfigDir);
                var ins = ListParser.ParseInputs(TableReader.Read(a[3]));
                foreach (var r in ins) Analyzer.Apply(r, lib);
                var outs = ListParser.ParseOutputs(TableReader.Read(a[4]));
                var s = Q3Session.Load(a[1]);
                var plan = SessionPlan.Suggest(ins, outs, ShowfileWriter.PlanOf(s));
                if (a.Length > 7) { plan.Inputs = int.Parse(a[5]); plan.MonoAux = int.Parse(a[6]); plan.StereoAux = int.Parse(a[7]); }
                var log = ShowfileWriter.Apply(s, plan, ins, outs, MixEngine.Generate(ins, outs, lib), new WriteOptions());
                s.Save(a[2]);
                var text = "OK" + Environment.NewLine + string.Join(Environment.NewLine, log);
                File.WriteAllText(a[2] + ".txt", text);
                Console.WriteLine(text);
                return 0;
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(a[2] + ".txt", ex.ToString()); } catch { }
                Console.Error.WriteLine(ex);
                return 1;
            }
        }
    }

    static class Paths
    {
        // In a macOS .app bundle this is Contents/MacOS/, where publish puts config/ and templates/.
        public static string BaseDir { get { return AppContext.BaseDirectory; } }
        public static string ConfigDir { get { return Path.Combine(BaseDir, "config"); } }
        public static string TemplatePath { get { return Path.Combine(BaseDir, "templates", "default.ses"); } }

        /// <summary>
        /// Rule files the user may edit. On macOS the bundle is read-only (and signed), so the bundled config/
        /// is seeded once into ~/Library/Application Support/Rider2Q3/config; elsewhere the bundled folder is used.
        /// </summary>
        public static string UserConfigDir()
        {
            if (!OperatingSystem.IsMacOS()) return ConfigDir;
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "Rider2Q3", "config");
            try
            {
                Directory.CreateDirectory(dir);
                foreach (var f in Directory.GetFiles(ConfigDir, "*.txt"))
                {
                    var dst = Path.Combine(dir, Path.GetFileName(f));
                    if (!File.Exists(dst)) File.Copy(f, dst);
                }
                return dir;
            }
            catch { return ConfigDir; }   // fall back to the bundled rules
        }
    }
}
