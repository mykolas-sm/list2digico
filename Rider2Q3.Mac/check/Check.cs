using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Rider2Q3;
using Rider2Q3.Mac;

static class Check
{
    // args: <Rider2Q3 dir (samples/)> <out dir> [reference.ses written by the Windows app for the same samples]
    static int Main(string[] args)
    {
        if (args.Length < 2) { Console.Error.WriteLine("usage: check <Rider2Q3 dir> <out dir> [reference.ses]"); return 2; }
        var src = args[0]; var outDir = args[1];
        Directory.CreateDirectory(outDir);
        AppBuilder.Configure<App>().UseSkia().WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();

        int fails = 0;
        var w = new MainWindow();
        w.Show();
        w.LoadInputs(TableReader.Read(Path.Combine(src, "samples", "inputs.tsv")));
        w.LoadOutputs(TableReader.Read(Path.Combine(src, "samples", "outputs.tsv")));
        Pump();

        var tabs = w.GetVisualDescendants().OfType<TabControl>().First();
        string[] shots = { "1-inputs", "2-outputs", "3-mixes", "4-patch", "5-build" };
        for (int i = 0; i < shots.Length; i++) { tabs.SelectedIndex = i; Pump(); Shot(w, Path.Combine(outDir, shots[i] + ".png")); }

        var p = w.CurrentPlan();
        Console.WriteLine("plan: {0} in, {1}m+{2}s aux, {3}m+{4}s grp", p.Inputs, p.MonoAux, p.StereoAux, p.GroupMono, p.GroupStereo);

        var ui = Path.Combine(outDir, "ui.ses");
        w.WriteShowfile(ui);
        Q3Session.Load(ui);
        Console.WriteLine("ui.ses  " + Hash(ui));
        if (args.Length > 2)
        {
            Console.WriteLine("ref.ses " + Hash(args[2]));
            var a = File.ReadAllBytes(ui); var b = File.ReadAllBytes(args[2]);
            int diff = 0, first = -1;
            for (int i = 0; i < Math.Min(a.Length, b.Length); i++) if (a[i] != b[i]) { diff++; if (first < 0) first = i; }
            Console.WriteLine(a.Length == b.Length && diff == 0 ? "UI save == reference: IDENTICAL" : string.Format("UI save differs: len {0} vs {1}, {2} bytes differ, first at 0x{3:X}", a.Length, b.Length, diff, first));
            if (a.Length != b.Length || diff != 0) fails++;
        }

        var dlg = new SessionStructureWindow(p, p, "default.ses");
        dlg.Show(); Pump();
        Shot(dlg, Path.Combine(outDir, "session-structure.png"));
        dlg.Close();
        w.Close();
        return fails;
    }

    static void Pump() { for (int i = 0; i < 3; i++) Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs(); }

    static void Shot(Window w, string path)
    {
        var bmp = w.CaptureRenderedFrame();
        if (bmp == null) { Console.WriteLine("no frame for " + path); return; }
        bmp.Save(path);
        Console.WriteLine("shot " + path);
    }

    static string Hash(string f) { using (var s = SHA256.Create()) return BitConverter.ToString(s.ComputeHash(File.ReadAllBytes(f))).Replace("-", "").Substring(0, 16); }
}
