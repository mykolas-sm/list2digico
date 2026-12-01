// List2DiGiCo Windows setup / uninstall. Built by build-release.ps1 with the .NET Framework compiler that ships with Windows
// (C# 5). Setup.exe carries the app (payload.zip) and Uninstall.exe (uninstall.bin) as resources; Uninstall.exe is the same
// source built with /define:UNINSTALLER. Per-user install: no admin rights, nothing outside the user's profile and HKCU.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace List2DiGiCoSetup
{
    static class Product
    {
        public const string Name = "List2DiGiCo";
        public const string Exe = "List2DiGiCo.exe";
        /// <summary>The app's file name up to 1.2.0; an update removes it, the uninstaller still recognises it.</summary>
        public const string OldExe = "Rider2Q3.exe";
        public const string Publisher = "List2DiGiCo";
        public const string ProgId = "List2DiGiCo.Project";
        public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\List2DiGiCo";
        public static string Version { get { return Res("version.txt") ?? "0.0.0"; } }

        public static string DefaultDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Name); } }
        public static string StartMenuLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name + ".lnk"); } }
        public static string DesktopLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Name + ".lnk"); } }

        public static Stream ResStream(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }
        static string Res(string name)
        {
            using (var s = ResStream(name)) { if (s == null) return null; using (var r = new StreamReader(s)) return r.ReadToEnd().Trim(); }
        }

        /// <summary>Is the app running from this folder? Files in use can't be replaced or removed.</summary>
        public static bool Running(string dir)
        {
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Exe)).Concat(Process.GetProcessesByName(Path.GetFileNameWithoutExtension(OldExe))))
            {
                try { if (string.Equals(Path.GetDirectoryName(p.MainModule.FileName), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return true; }
                catch { }
            }
            return false;
        }

        [DllImport("shell32.dll")] static extern void SHChangeNotify(int eventId, int flags, IntPtr a, IntPtr b);
        public static void NotifyAssociations() { SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
#if UNINSTALLER
            return Uninstaller.Run(args);
#else
            bool silent = args.Any(a => a.Equals("/S", StringComparison.OrdinalIgnoreCase));
            var d = args.FirstOrDefault(a => a.StartsWith("/D=", StringComparison.OrdinalIgnoreCase));
            string dir = d != null ? d.Substring(3).Trim('"') : (ExistingDir() ?? Product.DefaultDir);
            if (silent)
            {
                try { Installer.Install(dir, true, true, null); return 0; }
                catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
            }
            Application.Run(new SetupForm(dir));
            return 0;
#endif
        }

        /// <summary>Where an earlier version was installed, so an update lands in the same place.</summary>
        static string ExistingDir()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Product.UninstallKey))
            {
                var v = k == null ? null : k.GetValue("InstallLocation") as string;
                return string.IsNullOrEmpty(v) ? null : v;
            }
        }
    }

#if !UNINSTALLER
    static class Installer
    {
        /// <summary>Copies the app into dir, keeping rule files the user edited, then registers shortcuts, the uninstaller and .l2dg.</summary>
        public static void Install(string dir, bool desktop, bool associate, Action<int, string> progress)
        {
            if (progress == null) progress = (p, t) => { };
            dir = Path.GetFullPath(dir);
            if (Product.Running(dir)) throw new InvalidOperationException(Product.Name + " is running from this folder. Close it and try again.");
            Directory.CreateDirectory(dir);

            using (var s = Product.ResStream("payload.zip"))
            using (var zip = new ZipArchive(s, ZipArchiveMode.Read))
            {
                var files = zip.Entries.Where(e => e.Name.Length > 0).ToList();
                for (int i = 0; i < files.Count; i++)
                {
                    var e = files[i];
                    progress(5 + 80 * i / Math.Max(1, files.Count), e.FullName);
                    var target = Path.GetFullPath(Path.Combine(dir, e.FullName));
                    if (!target.StartsWith(dir, StringComparison.OrdinalIgnoreCase)) continue;   // never outside the install folder
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    if (IsRuleFile(e.FullName)) InstallRuleFile(e, target, dir);
                    else e.ExtractToFile(target, true);
                }
            }

            var old = Path.Combine(dir, Product.OldExe);
            if (File.Exists(old)) File.Delete(old);

            progress(88, "Uninstaller");
            using (var s = Product.ResStream("uninstall.bin"))
            using (var f = File.Create(Path.Combine(dir, "Uninstall.exe"))) s.CopyTo(f);

            progress(92, "Shortcuts");
            var exe = Path.Combine(dir, Product.Exe);
            Shortcut(Product.StartMenuLink, exe, dir);
            if (desktop) Shortcut(Product.DesktopLink, exe, dir);
            else if (File.Exists(Product.DesktopLink)) File.Delete(Product.DesktopLink);

            progress(96, "Registering");
            Register(dir, exe, desktop, associate);
            progress(100, "Done");
        }

        static bool IsRuleFile(string entry)
        {
            entry = entry.Replace('\\', '/');
            return entry.StartsWith("config/", StringComparison.OrdinalIgnoreCase) && entry.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>A rule file the user never edited follows the update; an edited one stays (the new one is put next to it as .new).
        /// config\.shipped keeps what setup last installed, to tell the two apart.</summary>
        static void InstallRuleFile(ZipArchiveEntry e, string target, string dir)
        {
            var shipped = Path.Combine(dir, "config", ".shipped");
            Directory.CreateDirectory(shipped);
            var last = Path.Combine(shipped, e.Name);
            bool untouched = !File.Exists(target) || (File.Exists(last) && Same(target, last));
            if (untouched) e.ExtractToFile(target, true);
            else e.ExtractToFile(target + ".new", true);
            e.ExtractToFile(last, true);
        }

        static bool Same(string a, string b)
        {
            var x = File.ReadAllBytes(a); var y = File.ReadAllBytes(b);
            return x.Length == y.Length && x.SequenceEqual(y);
        }

        /// <summary>A .lnk through the Windows Script Host (late bound: no interop assembly needed).</summary>
        static void Shortcut(string lnk, string target, string workDir)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(lnk));
            var t = Type.GetTypeFromProgID("WScript.Shell");
            object sh = Activator.CreateInstance(t);
            try
            {
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
                var st = sc.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workDir });
                st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { target + ",0" });
                st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { "Input / output list to DiGiCo Quantum showfile" });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
                Marshal.FinalReleaseComObject(sc);
            }
            finally { Marshal.FinalReleaseComObject(sh); }
        }

        static void Register(string dir, string exe, bool desktop, bool associate)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Product.UninstallKey))
            {
                var un = Path.Combine(dir, "Uninstall.exe");
                k.SetValue("DisplayName", Product.Name);
                k.SetValue("DisplayVersion", Product.Version);
                k.SetValue("Publisher", Product.Publisher);
                k.SetValue("DisplayIcon", exe + ",0");
                k.SetValue("InstallLocation", dir);
                k.SetValue("UninstallString", "\"" + un + "\"");
                k.SetValue("QuietUninstallString", "\"" + un + "\" /S");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                k.SetValue("EstimatedSize", (int)(DirSize(dir) / 1024), RegistryValueKind.DWord);
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                k.SetValue("DesktopShortcut", desktop ? 1 : 0, RegistryValueKind.DWord);
                k.SetValue("Associated", associate ? 1 : 0, RegistryValueKind.DWord);
            }
            if (associate)
            {
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\.l2dg")) k.SetValue("", Product.ProgId);
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + Product.ProgId))
                {
                    k.SetValue("", Product.Name + " project");
                    using (var i = k.CreateSubKey("DefaultIcon")) i.SetValue("", exe + ",0");
                    using (var c = k.CreateSubKey(@"shell\open\command")) c.SetValue("", "\"" + exe + "\" \"%1\"");
                }
                Product.NotifyAssociations();
            }
        }

        static long DirSize(string dir) { return new DirectoryInfo(dir).GetFiles("*", SearchOption.AllDirectories).Sum(f => f.Length); }
    }

    sealed class SetupForm : Form
    {
        readonly TextBox _dir;
        readonly CheckBox _desktop, _assoc, _launch;
        readonly Button _install, _cancel, _browse;
        readonly ProgressBar _bar;
        readonly Label _status;
        static readonly Color Bg = Color.FromArgb(0x12, 0x14, 0x1C), Panel = Color.FromArgb(0x1C, 0x1F, 0x2B), Ink = Color.FromArgb(0xE6, 0xE8, 0xF2),
            Dim = Color.FromArgb(0x9A, 0xA0, 0xB8), Lav = Color.FromArgb(0xB9, 0xB9, 0xF2), Navy = Color.FromArgb(0x15, 0x15, 0x5C);

        public SetupForm(string dir)
        {
            Text = Product.Name + " " + Product.Version + " setup";
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96, 96);
            ClientSize = new Size(560, 330);
            BackColor = Bg; ForeColor = Ink; Font = new Font("Segoe UI", 9.75f);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var title = new Label { Text = Product.Name, Font = new Font("Segoe UI Semibold", 20f), ForeColor = Lav, AutoSize = true, Location = new Point(28, 22) };
            var sub = new Label { Text = "Version " + Product.Version + ": from a band's input / output list to a DiGiCo Quantum showfile.", ForeColor = Dim, AutoSize = true, Location = new Point(31, 64) };
            var lbl = new Label { Text = "Install folder", ForeColor = Dim, AutoSize = true, Location = new Point(31, 104) };
            _dir = new TextBox { Text = dir, Location = new Point(32, 126), Width = 400, BackColor = Panel, ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle };
            _browse = Btn("Browse…", new Point(442, 124), 86, false);
            _browse.Click += (s, e) =>
            {
                using (var f = new FolderBrowserDialog { Description = "Install " + Product.Name + " in", SelectedPath = _dir.Text })
                    if (f.ShowDialog(this) == DialogResult.OK) _dir.Text = Path.Combine(f.SelectedPath, Product.Name);
            };
            _desktop = Check("Desktop shortcut", 166, true);
            _assoc = Check("Open .l2dg projects with " + Product.Name, 192, true);
            _launch = Check("Start " + Product.Name + " when setup is done", 218, true);
            _bar = new ProgressBar { Location = new Point(32, 256), Width = 496, Height = 6, Visible = false };
            _status = new Label { ForeColor = Dim, AutoSize = false, Location = new Point(31, 266), Size = new Size(300, 40) };
            _cancel = Btn("Cancel", new Point(342, 278), 86, false);
            _install = Btn("Install", new Point(438, 278), 90, true);
            _cancel.Click += (s, e) => Close();
            _install.Click += (s, e) => DoInstall();
            AcceptButton = _install; CancelButton = _cancel;
            Shown += (s, e) => _install.Focus();   // not the folder box: its text would open selected
            Controls.AddRange(new Control[] { title, sub, lbl, _dir, _browse, _desktop, _assoc, _launch, _bar, _status, _cancel, _install });

            using (var k = Registry.CurrentUser.OpenSubKey(Product.UninstallKey))
            {
                if (k != null)
                {
                    _install.Text = "Update";
                    _status.Text = "Version " + (k.GetValue("DisplayVersion") ?? "?") + " is installed. Rule files you edited are kept.";
                    var ds = k.GetValue("DesktopShortcut"); if (ds is int) _desktop.Checked = (int)ds == 1;
                }
            }
        }

        Button Btn(string text, Point at, int w, bool primary)
        {
            var b = new Button { Text = text, Location = at, Size = new Size(w, 32), FlatStyle = FlatStyle.Flat, BackColor = primary ? Lav : Panel, ForeColor = primary ? Navy : Ink, Cursor = Cursors.Hand };
            b.FlatAppearance.BorderColor = primary ? Lav : Color.FromArgb(0x34, 0x3A, 0x50);
            if (primary) b.Font = new Font("Segoe UI Semibold", 9.75f);
            return b;
        }

        CheckBox Check(string text, int y, bool on)
        {
            return new CheckBox { Text = text, Checked = on, AutoSize = true, Location = new Point(32, y), ForeColor = Ink };
        }

        void DoInstall()
        {
            var dir = _dir.Text.Trim();
            if (dir.Length == 0 || dir.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || !Path.IsPathRooted(dir))
            {
                MessageBox.Show(this, "Choose a full folder path, like " + Product.DefaultDir + ".", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            bool desktop = _desktop.Checked, assoc = _assoc.Checked, launch = _launch.Checked;
            foreach (Control c in Controls) if (c is Button || c is CheckBox || c is TextBox) c.Enabled = false;
            _bar.Visible = true;
            var ui = SynchronizationContext.Current;
            var th = new Thread(() =>
            {
                Exception err = null;
                try
                {
                    Installer.Install(dir, desktop, assoc, (p, t) => ui.Post(_ => { _bar.Value = Math.Min(100, p); _status.Text = t; }, null));
                }
                catch (Exception ex) { err = ex; }
                ui.Post(_ => Finished(dir, launch, err), null);
            });
            th.IsBackground = true;
            th.Start();
        }

        void Finished(string dir, bool launch, Exception err)
        {
            if (err != null)
            {
                MessageBox.Show(this, "Setup could not finish: " + err.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                foreach (Control c in Controls) c.Enabled = true;
                _bar.Visible = false; _status.Text = "";
                return;
            }
            if (launch)
            {
                try { Process.Start(new ProcessStartInfo(Path.Combine(dir, Product.Exe)) { WorkingDirectory = dir, UseShellExecute = true }); }
                catch { }
            }
            else MessageBox.Show(this, Product.Name + " " + Product.Version + " is installed. Find it in the Start menu.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            Close();
        }
    }
#endif

#if UNINSTALLER
    static class Uninstaller
    {
        /// <summary>Uninstall.exe sits in the folder it removes, so it first copies itself to %TEMP% and runs from there.</summary>
        public static int Run(string[] args)
        {
            bool silent = args.Any(a => a.Equals("/S", StringComparison.OrdinalIgnoreCase));
            var from = args.FirstOrDefault(a => a.StartsWith("/FROM=", StringComparison.OrdinalIgnoreCase));
            string self = Application.ExecutablePath;
            if (from == null)
            {
                string dir = Path.GetDirectoryName(self);
                if (!silent && MessageBox.Show("Remove " + Product.Name + " from this computer?\n\nThe program folder goes, including rule files you edited in it (" + Path.Combine(dir, "config") + "). Your projects and showfiles are not touched.",
                        Product.Name + " uninstall", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return 1;
                var tmp = Path.Combine(Path.GetTempPath(), "List2DiGiCo-uninstall-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");
                File.Copy(self, tmp, true);
                Process.Start(new ProcessStartInfo(tmp, "/FROM=\"" + dir + "\"" + (silent ? " /S" : "")) { UseShellExecute = false });
                return 0;
            }
            string target = from.Substring(6).Trim('"');
            Thread.Sleep(800);   // let the copy in the folder exit
            for (int i = 0; i < 20 && Product.Running(target); i++)
            {
                if (silent || MessageBox.Show(Product.Name + " is still running. Close it, then press Retry.", Product.Name + " uninstall", MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning) != DialogResult.Retry) return 1;
            }
            Remove(target);
            if (!silent) MessageBox.Show(Product.Name + " was removed.", Product.Name + " uninstall", MessageBoxButtons.OK, MessageBoxIcon.Information);
            // this temp copy deletes itself once it has exited
            Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & del /q \"" + self + "\"") { CreateNoWindow = true, UseShellExecute = false });
            return 0;
        }

        static void Remove(string dir)
        {
            foreach (var l in new[] { Product.StartMenuLink, Product.DesktopLink }) { try { if (File.Exists(l)) File.Delete(l); } catch { } }
            // only the association this app made
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\.l2dg"))
            {
                bool ours = k != null && Product.ProgId.Equals(k.GetValue("") as string);
                if (ours) { k.Close(); try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\.l2dg"); } catch { } }
            }
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + Product.ProgId); } catch { }
            Product.NotifyAssociations();
            try { Registry.CurrentUser.DeleteSubKeyTree(Product.UninstallKey); } catch { }
            // the folder, but only if it really is our install (never a wrong /FROM path)
            if (Directory.Exists(dir) && (File.Exists(Path.Combine(dir, Product.Exe)) || File.Exists(Path.Combine(dir, Product.OldExe))))
            {
                for (int i = 0; i < 5; i++)
                {
                    try { Directory.Delete(dir, true); break; }
                    catch { Thread.Sleep(500); }
                }
            }
        }
    }
#endif
}
