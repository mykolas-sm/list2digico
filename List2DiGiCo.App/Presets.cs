using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace List2DiGiCo.App
{
    /// <summary>New mic preset or role, saved as a line in the rule files (mics.txt / instruments.txt).</summary>
    public class PresetDialog : Dialog
    {
        public string Line { get; private set; }
        readonly bool _role;
        readonly TextBox _name, _match, _hpf, _eq, _gain;
        readonly ToggleButton _48;
        readonly TextBlock _err;

        static TextBox Field(string text, string wm) { return new TextBox { Text = text, Watermark = wm, MinWidth = 260 }; }

        public PresetDialog(bool role, string suggestName, Library lib, RoleRule like, MicRule edit = null) : base(role ? "New role" : edit != null ? "Edit mic preset" : "New mic preset", 520, 480)
        {
            _role = role;
            SizeToContent = SizeToContent.Height; Height = double.NaN; CanResize = false;
            Background = Ui.Bg;
            _name = Field(suggestName, role ? "e.g. harmonica" : "e.g. Shure SM7B");
            _match = Field(suggestName, role ? "words in the channel name, comma separated" : "words in the list's mic column, comma separated");
            _gain = Field(Num.Fmt(like != null ? like.DefaultGain : 30), "dB");
            _48 = Ui.Toggle("48V", "red"); _48.IsChecked = like != null && like.DefaultPhantom; _48.Width = 70;
            _hpf = Field(like != null && like.Hpf > 0 ? Num.Fmt(like.Hpf) : "80", "Hz, 0 = off");
            _eq = Field(like != null ? like.Eq : "", "freq/gain/Q per band, e.g. 200/-2/1 5000/2/1");
            _err = new TextBlock { Foreground = Ui.Red, TextWrapping = TextWrapping.Wrap, IsVisible = false };
            if (edit != null)
            {
                _match.Text = Words(edit.Pattern.ToString());
                _gain.Text = Num.Fmt(edit.Gain);
                _48.IsChecked = edit.Phantom;
            }

            var rows = new List<Control>
            {
                Pair(role ? "Role name" : "Mic name (shown in the list)", _name),
                Pair("Matches", _match),
            };
            if (role)
            {
                var copy = new ComboBox { ItemsSource = lib.Roles.Select(r => r.Role).Distinct().ToList(), PlaceholderText = "start from an existing role", HorizontalAlignment = HorizontalAlignment.Stretch };
                copy.SelectionChanged += (s, e) =>
                {
                    var r = lib.Role(copy.SelectedItem as string);
                    if (r == null) return;
                    _hpf.Text = Num.Fmt(r.Hpf); _eq.Text = r.Eq; _gain.Text = Num.Fmt(r.DefaultGain); _48.IsChecked = r.DefaultPhantom;
                };
                rows.Insert(0, Pair("Copy settings from", copy));
                rows.Add(Pair("HPF Hz", _hpf));
                rows.Add(Pair("EQ", _eq));
                rows.Add(Pair("Gain dB when no mic is given", Ui.Row(10, _gain, _48)));
            }
            else rows.Add(Pair("Analog gain dB", Ui.Row(10, _gain, _48)));
            rows.Add(new TextBlock
            {
                Text = role ? "Saved to instruments.txt, before the catch-all default. Channels whose name contains one of the words get this role."
                            : "Saved at the top of mics.txt, so it wins over older presets. Lists naming this mic get its gain and 48V.",
                Foreground = Ui.Dim, FontSize = 12, TextWrapping = TextWrapping.Wrap
            });
            rows.Add(_err);
            var body = Ui.Col(14, rows.ToArray());
            body.Margin = new Thickness(22, 20);
            Content = Ui.Dock(null, body, Footer(Ui.Key("Cancel", () => Close(false)), Ui.Key(role ? "Add role" : edit != null ? "Save changes" : "Add mic preset", Ok, null, "lav")));
            Opened += (s, e) => { _name.Focus(); _name.SelectAll(); };
        }

        static Control Pair(string label, Control c) { return Ui.Col(6, Ui.Text(label, "label"), c); }

        public string PresetName { get { return (_name.Text ?? "").Trim().Replace("|", "/"); } }

        /// <summary>Comma-separated match words to the rule-file pattern.</summary>
        public static string Rx(string words)
        {
            // whole words, like the built-in presets: "c1" must not catch "C1000", nor "57" "Beta 57A"'s neighbour "e570".
            // Regex.Escape already escapes '|' (escaping it again made "\\|": a backslash, then an alternation)
            var parts = (words ?? "").Split(',').Select(w => Library.Norm(w)).Where(w => w.Length > 0)
                .Select(w => (char.IsLetterOrDigit(w[0]) ? "\\b" : "") + Regex.Escape(w).Replace("\\ ", " ?") + (char.IsDigit(w[w.Length - 1]) ? "(?!\\d)" : ""));
            return string.Join("|", parts);
        }

        void Ok()
        {
            double gain, hpf = 0;
            var rx = Rx(_match.Text);
            if (PresetName.Length == 0) { Fail("Give it a name."); return; }
            if (rx.Length == 0) { Fail("Add at least one word to match."); return; }
            if (!Num.Parse(_gain.Text, out gain) || gain < -20 || gain > 60) { Fail("Gain must be a number from -20 to 60."); return; }
            if (_role && !(Num.Parse(_hpf.Text, out hpf) && hpf >= 0 && hpf <= 1000)) { Fail("HPF must be 0 (off) to 1000 Hz."); return; }
            var ph = _48.IsChecked == true ? "1" : "0";
            if (_role)
            {
                var eq = (_eq.Text ?? "").Trim();
                if (eq.Length > 0 && EqState.Parse(eq).ToString().Length == 0 && eq != "-") { Fail("EQ format: freq/gain/Q per band, separated by spaces."); return; }
                Line = string.Join(" | ", PresetName.ToLowerInvariant().Replace(" ", "-"), rx, Num.Fmt(hpf), eq.Length == 0 ? "-" : eq, Num.Fmt(gain), ph);
            }
            else Line = string.Join(" | ", rx, Num.Fmt(gain), ph, PresetName);
            Close(true);
        }

        void Fail(string s) { _err.Text = s; _err.IsVisible = true; }

        /// <summary>Writes the line into the rule file: mics on top (first match wins), roles before the catch-all default.</summary>
        /// <summary>A mic rule's pattern as the comma-separated words the dialog takes (anchors and escapes dropped).</summary>
        public static string Words(string rx)
        {
            // lookarounds dropped; an optional separator reads as nothing between letters and digits ("d112") and as a space elsewhere ("c414 xlii")
            Func<string, string> plain = w =>
            {
                w = System.Text.RegularExpressions.Regex.Replace(w, @"\(\?<?[!=][^)]*\)", "");
                w = System.Text.RegularExpressions.Regex.Replace(w, @"(?<=[a-z])\[ -\]\?(?=\d)|(?<=\d)\[ -\]\?(?=[a-z])", "");
                w = w.Replace("[ -]?", " ").Replace("^", "").Replace("$", "").Replace(" ??", " ").Replace(" ?", " ").Replace("\\b", "");
                return System.Text.RegularExpressions.Regex.Replace(w, @"\\(.)", "$1").Trim();
            };
            // split on alternations only: an escaped "\|" is part of a word ("a|b" typed as one word)
            return string.Join(", ", System.Text.RegularExpressions.Regex.Split(rx ?? "", @"(?<!\\)\|").Select(plain).Where(w => w.Length > 0).Distinct());
        }

        /// <summary>Replaces (or with null deletes) the index-th mic rule in mics.txt, counting rule lines the way the library reads them.</summary>
        public static void ReplaceMic(string dir, int index, string line)
        {
            var path = Path.Combine(dir, "mics.txt");
            var lines = File.ReadAllLines(path).ToList();
            int n = -1;
            for (int i = 0; i < lines.Count; i++)
            {
                var t = lines[i].Trim();
                var parts = t.Split('|');
                if (t.Length == 0 || t.StartsWith("#") || parts.Length < 4) continue;
                // the library skips a line whose pattern isn't a valid regex: count it the same way, or edits would hit the wrong line
                try { new Regex(string.Join("|", parts, 0, parts.Length - 3).Trim(), RegexOptions.IgnoreCase); }
                catch (ArgumentException) { continue; }
                if (++n != index) continue;
                if (line == null) lines.RemoveAt(i); else lines[i] = line;
                TableReader.WriteLinesSafe(path, lines);
                return;
            }
            throw new InvalidOperationException("mics.txt changed on disk; reopen the database.");
        }

        public static void Save(string dir, bool role, string line)
        {
            var path = Path.Combine(dir, role ? "instruments.txt" : "mics.txt");
            var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
            int at;
            if (role)
            {
                at = lines.FindIndex(l => Regex.IsMatch(l, @"^\s*default\s*\|"));
                if (at < 0) at = lines.Count;
            }
            else
            {
                at = lines.FindIndex(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith("#"));
                if (at < 0) at = lines.Count;
            }
            lines.Insert(at, line);
            TableReader.WriteLinesSafe(path, lines);
        }
    }

    public partial class MainWindow
    {
        static DataGridTemplateColumn PickCol(string header, double width, Func<Control> make)
        {
            var c = new DataGridTemplateColumn { Header = Head(header, false), CellTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<object>((r, ns) => make()) };
            c.Width = width > 0 ? new DataGridLength(width) : new DataGridLength(1, DataGridLengthUnitType.Star);
            return c;
        }

        void PickOut(OutRow row, int leg, SockItem s)
        {
            if (leg == 0) row.OutL = s; else row.OutR = s;
            if (leg == 0 && row.Stereo && s.Name.Length > 0 && (row.R.Sockets.Count < 2 || row.R.Sockets[1] == ""))
            {
                var next = SocketInfo.RightOf(s.Name);
                bool free = !_outputs.Any(o => o.Sockets.Contains(next));
                var item = SockItem.Out.FirstOrDefault(x => x.Name == next);
                if (item != null && free) { row.OutR = item; Status(row.Name + ": R set to " + item.Text + " (the socket after L)."); }
            }
            BuildPatch();
        }

        /// <summary>Socket list with who already uses each socket.</summary>
        IEnumerable<PickItem> SocketItems(List<SockItem> items, bool inputs)
        {
            var used = new Dictionary<string, string>();
            if (inputs) foreach (var r in _inputs)
            {
                if (r.Socket.Length > 0 && !used.ContainsKey(r.Socket)) used[r.Socket] = "Ch " + r.Ch + "  " + r.Name + (r.Stereo ? " L" : "");
                var rn = r.Stereo ? SocketInfo.RightOf(r.Socket) : "";
                if (rn.Length > 0 && !used.ContainsKey(rn)) used[rn] = "Ch " + r.Ch + "  " + r.Name + " R";
            }
            else
            {
                foreach (var o in _outputs) for (int k = 0; k < (o.Stereo ? 2 : 1) && k < o.Sockets.Count; k++) if (o.Sockets[k].Length > 0 && !used.ContainsKey(o.Sockets[k])) used[o.Sockets[k]] = o.Name + (o.Stereo ? (k == 0 ? " L" : " R") : "");
                foreach (var g in _groups) for (int k = 0; k < g.Legs() && k < g.Sockets.Count; k++) if (g.Sockets[k].Length > 0 && !used.ContainsKey(g.Sockets[k])) used[g.Sockets[k]] = "Group " + g.Name + (g.Legs() > 1 ? " #" + (k + 1) : "");
                foreach (var m in _matrix.Outputs) if (!string.IsNullOrEmpty(m.Socket) && !used.ContainsKey(m.Socket)) used[m.Socket] = "Matrix " + m.Name;
            }
            foreach (var s in items)
            {
                string u;
                yield return SockPick(s, s.Name.Length > 0 && used.TryGetValue(s.Name, out u) ? "used by " + u : null);
            }
        }

        /// <summary>A socket as a pick entry, grouped by rack and kind: "Rack 1 · Mic 6" is "Mic 6" under "Rack 1 · Mic".</summary>
        internal static PickItem SockPick(SockItem s, string sub = null)
        {
            var it = new PickItem { Text = s.Text, Value = s, Sub = sub };
            if (s.Name.Length == 0) return it;
            int dot = s.Text.IndexOf(" · ", StringComparison.Ordinal);
            var rack = dot > 0 ? s.Text.Substring(0, dot) : "";
            var rest = dot > 0 ? s.Text.Substring(dot + 3) : s.Text;
            var kind = System.Text.RegularExpressions.Regex.Replace(rest, @"\s*\d+(\s*[LR])?\s*$", "").Trim();
            it.Group = (rack.Length > 0 ? rack + " · " : "") + (kind.Length > 0 ? kind : rest);
            it.Short = rest;
            return it;
        }

        internal static IEnumerable<PickItem> SockPicks(List<SockItem> items) { return items.Select(s => SockPick(s)); }

        void RoleChosen(InRow row, string role)
        {
            var rule = _lib.Role(role);
            row.R.Role = role;
            if (rule != null)
            {
                row.R.Hpf = rule.Hpf; row.R.Eq = rule.Eq;
                if (_lib.MatchMic(row.R.Mic) == null) { row.R.Gain = rule.DefaultGain; row.R.Phantom = rule.DefaultPhantom; }
            }
            row.Refresh();
            InputEdited(row, "Role");
            Status("Ch " + row.Ch + " is now '" + role + "': HPF and EQ from that role.");
        }

        async void AddMicPreset(InRow row)
        {
            var d = new PresetDialog(false, row == null ? "" : row.Mic, _lib, null);
            if (!await d.ShowDialog<bool>(this)) return;
            try
            {
                PresetDialog.Save(_configDir, false, d.Line);
                ReloadLib();
                var m = _lib.Mics.FirstOrDefault(x => x.Desc == d.PresetName);
                if (row != null && m != null) { row.R.Gain = m.Gain; row.R.Phantom = m.Phantom; row.Mic = m.Desc; row.Refresh(); }
                Status("Mic preset '" + d.PresetName + "' added to mics.txt" + (row != null ? " and set on Ch " + row.Ch : "") + ".");
            }
            catch (Exception ex) { await Error(ex); }
        }

        async void AddRole(InRow row)
        {
            var d = new PresetDialog(true, row == null ? "" : row.Name, _lib, row == null ? null : _lib.Role(row.R.Role));
            if (!await d.ShowDialog<bool>(this)) return;
            try
            {
                PresetDialog.Save(_configDir, true, d.Line);
                ReloadLib();
                var role = d.Line.Split('|')[0].Trim();
                if (row != null) RoleChosen(row, role);
                Status("Role '" + role + "' added to instruments.txt" + (row != null ? " and set on Ch " + row.Ch : "") + ".");
            }
            catch (Exception ex) { await Error(ex); }
        }
    }
}
