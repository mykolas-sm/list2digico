using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace List2DiGiCo.App
{
    /// <summary>One line of an order list. Src indexes the caller's list; -1 = a line added in the dialog.</summary>
    public class StructItem
    {
        public readonly int Src; public readonly string Name; public bool Stereo;
        public StructItem(int src, string name, bool stereo) { Src = src; Name = name ?? ""; Stereo = stereo; }
        public static StructItem Blank(bool stereo) { return new StructItem(-1, "", stereo); }
    }

    /// <summary>
    /// The Quantum3 Session Structure window: same layout, colours, keys and key logic
    /// (mapped in docs/Q3_SES_FORMAT.md, "Session Structure dialog behaviour").
    /// Written to the file: counts, session title, sample rate, channel order and aux order.
    /// The initial-state keys (clear all, auto-route, fx, ...) behave as on the console but leave the file as built from the list.
    /// </summary>
    public class StructureDialog : Window
    {
        static IBrush C(string h) { return new SolidColorBrush(Color.Parse(h)); }
        static readonly IBrush Face = C("#808080"), Shade = C("#6C6C6C"), Strip = C("#494949"), StripKey = C("#2A2A2A"), KeyFace = C("#494949"),
            Lit = C("#800000"), RateOn = C("#B33535"), RateOff = C("#876361"), Dim = C("#9A9A9A"), EtchDark = C("#606060"), EtchLight = C("#A0A0A0"),
            PadBg = C("#636363"), RowBg = C("#D4D4D4"), ListBg = C("#6F6F6F"), PopBg = C("#9A9A9A"), PopKey = C("#606060"), ListBlue = C("#1E5A8C"),
            Neg = C("#C00000"), Black = Brushes.Black, White = Brushes.White;
        internal static readonly FontFamily Arial = new FontFamily("Arial, Helvetica, Liberation Sans");
        const double OX = 1, OY = 6;   // positions are taken from a Quantum3 screenshot; this is where its dialog starts
        const string NoFile = "Works as on the console. List2DiGiCo builds every channel and buss from your list, so this key does not change the file.";

        readonly Canvas _c = new Canvas { Width = 654, Height = 592, Background = Face, ClipToBounds = true };
        readonly TextBox _title;
        readonly QCount _in, _am, _as, _gm, _gs, _lcr, _lcrs, _five;
        readonly QCount[] _tab;
        readonly Dictionary<string, QKey> _tog = new Dictionary<string, QKey>();
        readonly HashSet<string> _lit = new HashSet<string>();
        HashSet<string> _beforeDefault;
        readonly QKey _k48, _k96, _auxSends, _directSends, _chOrder, _rebH, _rebV, _def;
        readonly TextBlock _spareCh, _spareBus;
        int _rate, _rebuild;   // rebuild: 0 none, 1 horizontally, 2 vertically

        readonly SessionPlan _start, _suggested;
        readonly string _title0; readonly int _rate0;
        readonly List<StructItem> _ch0, _mono0, _st0;
        List<StructItem> _ch, _mono, _st;   // full lists; the first <count> lines are in use, the rest is kept until the window closes

        public SessionPlan Plan { get; private set; }
        public string SessionTitle { get { return (_title.Text ?? "").Trim(); } }
        public int SampleRate { get { return _rate; } }
        /// <summary>The aux sends Pre/Post key when it was in use (aux clear all lit); null = leave the Monitor mixes setting alone.</summary>
        public bool? AuxSendsPre { get { return _lit.Contains("aux.clear") ? _lit.Contains("auxpre") : (bool?)null; } }
        /// <summary>Input channels 1..Inputs in order (Src -1 = empty channel).
        /// With input "clear all" lit, Quantum3 resets every channel to mono and to its original order.</summary>
        public List<StructItem> Channels { get { return ClearInputs ? Take(_ch0, _in.Value, false).Select(c => new StructItem(c.Src, c.Name, false)).ToList() : Take(_ch, _in.Value, false); } }
        bool ClearInputs { get { return _lit.Contains("in.clear"); } }
        /// <summary>Auxes in console order: mono first, then stereo.</summary>
        public List<StructItem> Auxes { get { return Take(_mono, _am.Value, false).Concat(Take(_st, _as.Value, true)).ToList(); } }

        /// <summary>The lit initial-state keys (aux.auto, grp.auto, mi.auto, mo.auto, directpre, ...), passed back in when the window reopens.</summary>
        public HashSet<string> Keys { get { return new HashSet<string>(_lit); } }

        public StructureDialog(SessionPlan current, SessionPlan suggested, string title, int rate, List<StructItem> channels, List<StructItem> auxes,
            IEnumerable<string> lit = null)
        {
            Icon = Ui.AppIcon();
            if (lit != null) foreach (var k in lit) _lit.Add(k);
            _start = current; _suggested = suggested;
            _title0 = title ?? ""; _rate0 = rate == 96000 ? 96000 : 48000; _rate = _rate0;
            _ch0 = channels ?? new List<StructItem>();
            _mono0 = (auxes ?? new List<StructItem>()).Where(a => !a.Stereo).ToList();
            _st0 = (auxes ?? new List<StructItem>()).Where(a => a.Stereo).ToList();
            _ch = _ch0.Select(c => new StructItem(c.Src, c.Name, c.Stereo)).ToList(); _mono = _mono0.ToList(); _st = _st0.ToList();

            Title = "Session Structure";
            SystemDecorations = SystemDecorations.None;
            CanResize = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            FontFamily = Arial;
            Background = Face;
            Content = new Border { BorderBrush = C("#303030"), BorderThickness = new Thickness(1), Child = _c };

            // ---- title strip
            var strip = new Border { Width = 654, Height = 22, Background = Strip };
            strip.PointerPressed += (s, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e); };
            Put(strip, 1, 6);
            Put(Txt("Session Structure", 12, White, true, 654, TextAlignment.Center), 1, 9);
            Put(StripKeyOf("REVERT", Revert), 2, 8);
            Put(StripKeyOf("CANCEL", () => Close(false)), 606, 8);

            // ---- title + rate
            Put(Txt("session title", 11), 13, 45);
            _title = new TextBox { Text = _title0, MaxLength = 31, Width = 290, Height = 19 };
            _title.Classes.Add("q3");
            ToolTip.SetTip(_title, "Shown as Session on the console (max 31 characters) and used as the file name when you save.");
            Put(_title, 84, 42);
            _k48 = QK("48kHz", 48, 21, () => { _rate = 48000; Refresh(); }, 10, false, RateOff, RateOn);
            _k96 = QK("96kHz", 48, 21, () => { _rate = 96000; Refresh(); }, 10, false, RateOff, RateOn);
            ToolTip.SetTip(_k96, "Written to the file: at 96 kHz a MADI link carries 32 channels, so each MADI rack takes two MADI ports (in and out on each). Audio I/O moves MADI racks to pairs (MADI 1/2, 3/4, 5/6).");
            Put(_k48, 390, 41); Put(_k96, 440, 41);

            // ---- initial state column + headings
            Put(new Border { Width = 141, Height = 473, Background = Shade }, 86, 88);
            Put(Txt("initial state", 9, Black, true), 89, 89);
            Put(Txt("channel count", 9, Black, true), 241, 89);
            Put(Txt("aux sends", 9, Black, true), 319, 96);
            Put(Txt("direct sends", 9, Black, true), 412, 96);
            Put(Txt("channel sets", 9, Black, true), 585, 96);

            // ---- input channels
            RowLabel("input channels", 122);
            Toggle("in.clear", "clear all", 89, 110, 55, 24);
            Toggle("in.auto", "auto-route", 149, 110, 70, 24);
            _in = Count(241, 113, current.Inputs, 1, SessionPlan.MaxInputs);
            _auxSends = QK("Post-Fader", 91, 24, () => Flip("auxpre"));
            _directSends = QK("Post-Fader", 71, 24, () => Flip("directpre"));
            ToolTip.SetTip(_auxSends, "Written to the showfile when Aux clear all is lit (sets Monitor mixes Pre/Post-fader).");
            ToolTip.SetTip(_directSends, "Written to the showfile when Input clear all is lit (sets direct outputs Pre/Post-fader).");
            Put(_auxSends, 297, 110); Put(_directSends, 405, 110);
            _chOrder = QK("channel order", 77, 24, () => ShowOrder("ch"));
            Put(_chOrder, 493, 110);
            Toggle("sets.clear", "clear all", 586, 110, 55, 24);
            Etch(13, 146, 632);

            foreach (var t in new[] { Tuple.Create("Mono", 243.0), Tuple.Create("Stereo", 285.0), Tuple.Create("LCR", 335.0), Tuple.Create("LCRS", 375.0), Tuple.Create("5.1", 425.0) })
                Put(Txt(t.Item1, 10), t.Item2, 148);

            // ---- aux busses
            RowLabel("aux busses", 180);
            Toggle("aux.clear", "clear all", 89, 168, 55, 24);
            Toggle("aux.auto", "auto-route", 149, 168, 70, 24);
            _am = Count(241, 171, current.MonoAux, 0, SessionPlan.MaxAuxMono);
            _as = Count(285, 171, current.StereoAux, 0, 32);
            Put(QK("aux order", 77, 24, () => ShowOrder("aux")), 493, 168);
            Etch(13, 202, 563);

            // ---- group busses (stereo includes Master)
            RowLabel("group busses", 224);
            Toggle("grp.clear", "clear all", 89, 212, 55, 24);
            Toggle("grp.auto", "auto-route", 149, 212, 70, 24);
            _gm = Count(241, 215, current.GroupMono, 0, SessionPlan.MaxAuxMono);
            _gs = Count(285, 215, current.GroupStereo, 0, 32);
            _lcr = Count(329, 215, current.GroupLcr, 0, SessionPlan.MaxLcr); _lcrs = Count(373, 215, current.GroupLcrs, 0, SessionPlan.MaxLcrs); _five = Count(417, 215, current.Group51, 0, SessionPlan.Max51);
            Put(QK("group order", 77, 24, () => ShowOrder("grp")), 493, 212);
            Etch(13, 246, 563);

            // ---- fixed sections
            RowLabel("matrix inputs", 268); Toggle("mi.clear", "clear all", 89, 256, 55, 24); Toggle("mi.auto", "auto-route", 149, 256, 70, 24); Count(241, 259, 24, 24, 24, true);
            RowLabel("matrix outputs", 312); Toggle("mo.clear", "clear all", 89, 300, 55, 24); Toggle("mo.auto", "auto-route", 149, 300, 70, 24); Count(241, 303, 24, 24, 24, true);
            RowLabel("control groups", 356); Toggle("cg.clear", "clear all", 89, 344, 55, 24); Count(241, 347, 24, 24, 24, true);
            RowLabel("graphic eqs", 400); Toggle("geq.clear", "clear all", 89, 388, 55, 24);
            RowLabel("processors", 444); Toggle("fx", "fx", 89, 432, 55, 24).Italic(); Toggle("spice", "Spice\nRack", 149, 432, 55, 24, 9);
            RowLabel("audio i/o", 488); Toggle("sdrack", "SD Rack\nDefault", 89, 476, 55, 24, 9);
            RowLabel("comms", 532); Toggle("comms.clear", "clear all", 89, 520, 55, 24);
            foreach (var y in new[] { 290, 334, 378, 422, 466, 510 }) Etch(13, y, 257);

            _def = QK("DEFAULT ALL", 127, 33, DefaultAll, 11, true);
            _tog["default"] = _def;
            Put(_def, 391, 280);

            // ---- rebuild / clear block
            Put(new Border { Width = 237, Height = 162, Background = Shade }, 297, 359);
            Put(new Border { Width = 117, Height = 31, Background = Shade }, 297, 520);
            _rebH = QK("rebuild banks\nhorizontally", 97, 33, () => { _rebuild = _rebuild == 1 ? 0 : 1; Refresh(); }, 10);
            _rebV = QK("rebuild banks\nvertically", 97, 33, () => { _rebuild = _rebuild == 2 ? 0 : 2; Refresh(); }, 10);
            ToolTip.SetTip(_rebH, "Banks are built 12 strips per bank from your list."); ToolTip.SetTip(_rebV, NoFile);
            Put(_rebH, 308, 369); Put(_rebV, 428, 369);
            Toggle("snap", "clear snapshots", 308, 413, 97, 25);
            Toggle("automation", "clear automation", 308, 449, 97, 25);
            Toggle("macros", "clear macros", 308, 485, 97, 25);
            Toggle("presets", "clear all presets", 308, 521, 97, 25);

            // ---- from the imported list (List2DiGiCo addition, in the console's empty corner)
            var fromList = QK("from list", 92, 25, FromList);
            ToolTip.SetTip(fromList, suggested != null
                ? string.Format("Counts your list needs: {0} inputs, {1} mono + {2} stereo auxes", suggested.Inputs, suggested.MonoAux, suggested.StereoAux)
                : "Import an input / output list first.");
            if (suggested != null) fromList.SetFace(ListBlue);
            Put(fromList, 545, 465);

            // ---- spare + restructure / cancel
            Put(Txt("spare:  channel processing", 11), 100, 573);
            _spareCh = SpareBox(236, 570, 29);
            Put(Txt("busses", 11), 283, 573);
            _spareBus = SpareBox(318, 570, 34);
            var ok = BigKey("Restructure", true, Commit);
            var cancel = BigKey("Cancel", false, () => Close(false));
            Put(ok, 545, 507); Put(cancel, 545, 555);

            _tab = new[] { _in, _am, _as, _gm, _gs, _lcr, _lcrs, _five };
            AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
            Grow(_ch, _in.Value, false); Grow(_mono, _am.Value, false); Grow(_st, _as.Value, true);
            Refresh();
        }

        // ================================================================== state

        void Flip(string name)
        {
            if (!_lit.Remove(name)) _lit.Add(name);
            Refresh();
        }

        /// <summary>Applies the console's dependencies, then repaints every key.</summary>
        void Refresh()
        {
            foreach (var row in new[] { "in", "aux", "grp", "mi", "mo" })
                if (!_lit.Contains(row + ".clear")) _lit.Remove(row + ".auto");
            if (!_lit.Contains("in.clear")) _lit.Remove("directpre");
            if (!_lit.Contains("aux.clear")) _lit.Remove("auxpre");

            foreach (var kv in _tog) kv.Value.Lit = _lit.Contains(kv.Key);
            foreach (var row in new[] { "in", "aux", "grp", "mi", "mo" }) _tog[row + ".auto"].Live = _lit.Contains(row + ".clear");

            _auxSends.Live = _lit.Contains("aux.clear");
            _auxSends.Text = _lit.Contains("auxpre") ? "Pre-Fader" : "Post-Fader";
            _auxSends.Lit = _lit.Contains("auxpre");
            _directSends.Live = _lit.Contains("in.clear");
            _directSends.Text = _lit.Contains("directpre") ? "Pre-Fader" : "Post-Fader";
            _directSends.Lit = _lit.Contains("directpre");
            _chOrder.Live = !_lit.Contains("in.clear");

            _rebH.Lit = _rebuild == 1; _rebV.Lit = _rebuild == 2;
            _k48.Lit = _rate == 48000; _k96.Lit = _rate == 96000;

            int ch = SessionPlan.MaxInputs - ChannelPaths(), bus = SpareBusses();
            _spareCh.Text = ch.ToString();
            _spareCh.Foreground = ch < 0 ? Neg : Black;
            _spareBus.Text = bus.ToString();
            _spareBus.Foreground = bus < 0 ? Neg : Black;
            if (_orderKind != null) FillOrder();
        }

        SessionPlan Read()
        {
            var chs = Channels;
            return new SessionPlan { Inputs = _in.Value, MonoAux = _am.Value, StereoAux = _as.Value, GroupMono = _gm.Value, GroupStereo = _gs.Value,
                GroupLcr = _lcr.Value, GroupLcrs = _lcrs.Value, Group51 = _five.Value,
                StereoChannels = Enumerable.Range(0, chs.Count).Where(n => chs[n].Stereo && chs[n].Src < 0).Select(n => n + 1).ToList() };
        }

        int SpareBusses() { return Read().SpareBusses(); }

        /// <summary>Channel processing paths in use: a stereo channel takes two.</summary>
        int ChannelPaths() { return _in.Value + Channels.Count(c => c.Stereo); }

        /// <summary>A count changed (keypad, list keys, default all): lists grow with blank lines, banks get rebuilt.</summary>
        void Counted()
        {
            Grow(_ch, _in.Value, false); Grow(_mono, _am.Value, false); Grow(_st, _as.Value, true);
            if (_rebuild == 0) _rebuild = 1;
            Refresh();
        }

        static void Grow(List<StructItem> l, int n, bool stereo) { while (l.Count < n) l.Add(StructItem.Blank(stereo)); }

        static List<StructItem> Take(List<StructItem> l, int n, bool stereo)
        {
            var r = l.Take(n).ToList();
            while (r.Count < n) r.Add(StructItem.Blank(stereo));
            return r;
        }

        void SetCounts(SessionPlan p)
        {
            _in.Value = p.Inputs; _am.Value = p.MonoAux; _as.Value = p.StereoAux; _gm.Value = p.GroupMono; _gs.Value = p.GroupStereo;
            _lcr.Value = p.GroupLcr; _lcrs.Value = p.GroupLcrs; _five.Value = p.Group51;
        }

        void DefaultAll()
        {
            if (!_lit.Contains("default"))
            {
                _beforeDefault = new HashSet<string>(_lit);
                _lit.Clear();
                foreach (var k in new[] { "in.clear", "in.auto", "aux.clear", "aux.auto", "grp.clear", "grp.auto", "mi.clear", "mi.auto", "mo.clear", "mo.auto", "cg.clear", "geq.clear", "comms.clear", "sets.clear",
                    "fx", "spice", "sdrack", "snap", "automation", "macros", "presets", "default" }) _lit.Add(k);
                SetCounts(new SessionPlan { Inputs = 48, MonoAux = 6, StereoAux = 6, GroupMono = 6, GroupStereo = 6 });
                Counted();
                _rebuild = 2;
            }
            else
            {
                _lit.Clear();
                if (_beforeDefault != null) foreach (var k in _beforeDefault) _lit.Add(k);
                _lit.Remove("default");
            }
            Refresh();
        }

        void Revert()
        {
            CloseKeypad(false); CloseOrder();
            _lit.Clear(); _beforeDefault = null; _rebuild = 0; _rate = _rate0;
            _title.Text = _title0;
            _ch = _ch0.Select(c => new StructItem(c.Src, c.Name, c.Stereo)).ToList(); _mono = _mono0.ToList(); _st = _st0.ToList();
            SetCounts(_start);
            Grow(_ch, _in.Value, false); Grow(_mono, _am.Value, false); Grow(_st, _as.Value, true);
            Refresh();
        }

        void FromList()
        {
            if (_suggested == null) { Message("from list", "Import an input / output list first."); return; }
            SetCounts(_suggested);
            Counted();
        }

        void Commit()
        {
            CloseKeypad(true);
            if (_am.Value + _as.Value < 1) { Message("Session Structure", "At least one aux buss is needed."); return; }
            if (ChannelPaths() > SessionPlan.MaxInputs) { Message("Session Structure", "Not enough channel processing. Reduce the channel count (a stereo channel uses two)."); return; }
            if (SpareBusses() < 0) { Message("Session Structure", "Not enough busses. Reduce the aux or group counts (a stereo buss uses two)."); return; }
            if (_lit.Contains("default") && !_defaultConfirmed)
            {
                Message("Please Confirm", "All settings will return to defaults. Continue?", () => { _defaultConfirmed = true; Commit(); }, "Yes");
                return;
            }

            var lostCh = _ch.Skip(_in.Value).Where(i => i.Src >= 0).Select(i => i.Name).ToList();
            var lostAux = _mono.Skip(_am.Value).Concat(_st.Skip(_as.Value)).Where(i => i.Src >= 0).Select(i => i.Name).ToList();
            if (lostCh.Count + lostAux.Count > 0)
            {
                var what = new List<string>();
                if (lostCh.Count > 0) what.Add(lostCh.Count + " channel(s): " + Short(lostCh));
                if (lostAux.Count > 0) what.Add(lostAux.Count + " mix(es): " + Short(lostAux));
                Message("Restructure", "The new counts remove " + string.Join(" and ", what) + " from your list.", Finish, "Restructure");
                return;
            }
            Finish();
        }

        static string Short(List<string> names)
        {
            var n = names.Select(x => x.Length > 0 ? x : "(empty)").Take(4).ToList();
            return string.Join(", ", n) + (names.Count > 4 ? ", ..." : "");
        }

        bool _defaultConfirmed;
        void Finish() { Plan = Read(); Close(true); }

        // ================================================================== keypad

        Border _pad, _padCatch;
        QCount _edit;
        string _buf; bool _fresh;

        void OpenKeypad(QCount box)
        {
            CloseKeypad(true);
            CloseOrder();
            _edit = box; _buf = box.Value.ToString(); _fresh = true;
            box.Editing(true); box.Show(_buf, true);
            Focus();

            _padCatch = new Border { Width = 654, Height = 592, Background = Brushes.Transparent };
            _padCatch.PointerPressed += (s, e) => { CloseKeypad(false); e.Handled = true; };
            _c.Children.Add(_padCatch);

            var g = new Canvas { Width = 230, Height = 227 };
            string[,] keys = { { "1", "2", "3", "Del\n←" }, { "4", "5", "6", "Del\n→" }, { "7", "8", "9", "OK\n↵" }, { "Can", "0", "Next", "" } };
            for (int r = 0; r < 4; r++)
                for (int k = 0; k < 4; k++)
                {
                    var t = keys[r, k];
                    if (t == "") continue;
                    bool ok = t.StartsWith("OK");
                    IBrush ink = t.StartsWith("Del") || t == "Can" ? C("#8B0000") : t == "Next" || ok ? C("#008000") : C("#1A1AC8");
                    var b = new Border
                    {
                        Width = 48, Height = ok ? 100 : 48, Background = C("#C0C0D0"), BorderBrush = C("#696971"), BorderThickness = new Thickness(1, 1, 2, 2),
                        Child = new TextBlock { Text = t, Foreground = ink, FontFamily = Arial, FontSize = t.Length == 1 ? 14 : 13, FontWeight = FontWeight.Bold, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                    };
                    var label = t;
                    b.PointerPressed += (s, e) => { e.Handled = true; PadKey(label); };
                    Canvas.SetLeft(b, 10 + k * 52); Canvas.SetTop(b, 12 + r * 52);
                    g.Children.Add(b);
                }
            _pad = new Border { Width = 230, Height = 227, Background = PadBg, BorderBrush = C("#7B7B7B"), BorderThickness = new Thickness(3), Child = g, BoxShadow = BoxShadows.Parse("2 2 6 0 #60000000") };
            _pad.PointerPressed += (s, e) => e.Handled = true;
            double x = Math.Max(4, Math.Min(654 - 234, box.BoxX - 100 - OX)), y = box.BoxY + 17 - OY;
            if (y + 227 > 588) y = box.BoxY - 227 - 4 - OY;
            Canvas.SetLeft(_pad, x); Canvas.SetTop(_pad, y);
            _c.Children.Add(_pad);
        }

        void PadKey(string k)
        {
            if (_edit == null) return;
            if (k.Length == 1 && char.IsDigit(k[0]))
            {
                if (_fresh) { _buf = ""; _fresh = false; }
                if (_buf.Length < 3) _buf += k;
            }
            else if (k.StartsWith("Del")) { if (_fresh) _buf = ""; else if (k.Contains("←") && _buf.Length > 0) _buf = _buf.Substring(0, _buf.Length - 1); _fresh = false; }
            else if (k == "Can") { CloseKeypad(false); return; }
            else if (k.StartsWith("OK")) { CloseKeypad(true); return; }
            else if (k == "Next")
            {
                var cur = _edit;
                CloseKeypad(true);
                OpenKeypad(_tab[(Array.IndexOf(_tab, cur) + 1) % _tab.Length]);
                return;
            }
            _edit.Show(_buf, _fresh);
        }

        void CloseKeypad(bool apply)
        {
            if (_edit == null) return;
            var box = _edit; _edit = null;
            int n;
            if (apply && !string.IsNullOrEmpty(_buf) && int.TryParse(_buf, out n) && n != box.Value)
            {
                box.Value = n;
                // there is always a Master: stereo + LCR + LCRS + 5.1 never all 0 (Quantum3 puts the edited field back to 1)
                if ((box == _gs || box == _lcr || box == _lcrs || box == _five) && _gs.Value + _lcr.Value + _lcrs.Value + _five.Value == 0) box.Value = 1;
                Counted();
            }
            box.Editing(false); box.Show(box.Value.ToString(), false);
            _c.Children.Remove(_pad); _c.Children.Remove(_padCatch); _pad = _padCatch = null;
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            if (_edit != null)
            {
                string k = null;
                if (e.Key >= Key.D0 && e.Key <= Key.D9) k = ((int)(e.Key - Key.D0)).ToString();
                else if (e.Key >= Key.NumPad0 && e.Key <= Key.NumPad9) k = ((int)(e.Key - Key.NumPad0)).ToString();
                else if (e.Key == Key.Back) k = "Del\n←";
                else if (e.Key == Key.Delete) k = "Del\n→";
                else if (e.Key == Key.Enter) k = "OK";
                else if (e.Key == Key.Escape) k = "Can";
                else if (e.Key == Key.Tab) k = "Next";
                if (k != null) { PadKey(k); e.Handled = true; }
                return;
            }
            if (e.Key == Key.Escape) { e.Handled = true; if (_msg != null) CloseMessage(); else if (_orderKind != null) CloseOrder(); else Close(false); }
            else if (e.Key == Key.Enter && _msg == null && _orderKind == null) { e.Handled = true; Commit(); }
        }

        // ================================================================== order popups

        string _orderKind;
        Border _order, _orderCatch;
        StackPanel _orderRows;
        ScrollViewer _orderScroll;
        int _sel = -1;
        QKey _addMono, _addStereo, _up, _dn, _del;

        void ShowOrder(string kind)
        {
            CloseKeypad(true); CloseOrder();
            _orderKind = kind; _sel = -1;
            string title = kind == "ch" ? "Order of Input Channels" : kind == "aux" ? "Order of Aux Busses" : "Order of Group Busses";
            double top = kind == "ch" ? 143 : kind == "aux" ? 200 : 245;

            var cv = new Canvas { Width = 265, Height = 322 };
            var head = new Border { Width = 265, Height = 22, Background = Strip };
            Place(cv, head, 0, 0);
            var reset = new QKey("RESET\nWIDTHS", 46, 18, StripKey, StripKey, 7) { Fg = C("#E8B060") };
            reset.Click += () =>
            {
                if (_orderKind != "ch") return;
                foreach (var c in _ch) c.Stereo = false;
                Counted();
            };
            Place(cv, reset, 2, 2);
            Place(cv, Txt(title, 12, White, true, 265, TextAlignment.Center), 0, 3);
            var close = new QKey("CLOSE", 46, 18, StripKey, StripKey, 9);
            close.Click += CloseOrder;
            Place(cv, close, 217, 2);

            var hdr = new Grid { ColumnDefinitions = new ColumnDefinitions("28,66,*"), Height = 16, Background = PopBg };
            hdr.Children.Add(Cell(Txt(" no", 10, C("#303030")), 0)); hdr.Children.Add(Cell(Txt(" name", 10, C("#303030")), 1)); hdr.Children.Add(Cell(Txt(" width", 10, C("#303030")), 2));
            _orderRows = new StackPanel { Spacing = 1 };
            _orderScroll = new ScrollViewer { Content = _orderRows, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Visible, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
            _orderScroll.Classes.Add("q3");
            var list = new DockPanel { Width = 166, Height = 282 };
            DockPanel.SetDock(hdr, Dock.Top);
            list.Children.Add(hdr); list.Children.Add(_orderScroll);
            Place(cv, new Border { Background = ListBg, BorderBrush = C("#505050"), BorderThickness = new Thickness(1), Child = list }, 6, 32);

            _addMono = PopKeyOf("add mono", () => Add(false)); Place(cv, _addMono, 183, 33);
            _addStereo = PopKeyOf("add stereo", () => Add(true)); Place(cv, _addStereo, 183, 65);
            _up = PopKeyOf("move up", () => Move(-1)); Place(cv, _up, 183, 209);
            _dn = PopKeyOf("move dn", () => Move(1)); Place(cv, _dn, 183, 241);
            _del = PopKeyOf("delete", Delete); Place(cv, _del, 183, 288);
            if (kind == "grp") { ToolTip.SetTip(_up, "Group order is kept as built (Master first)."); ToolTip.SetTip(_dn, "Group order is kept as built (Master first)."); }

            _orderCatch = new Border { Width = 654, Height = 592, Background = Brushes.Transparent };
            _orderCatch.PointerPressed += (s, e) => e.Handled = true;
            _c.Children.Add(_orderCatch);
            _order = new Border { Width = 265, Height = 322, Background = PopBg, BorderBrush = C("#303030"), BorderThickness = new Thickness(1), Child = cv, BoxShadow = BoxShadows.Parse("2 2 8 0 #70000000") };
            Canvas.SetLeft(_order, 212 - OX); Canvas.SetTop(_order, top - OY);
            _c.Children.Add(_order);
            FillOrder();
        }

        static Control Cell(Control c, int col) { Grid.SetColumn(c, col); return c; }
        static void Place(Canvas cv, Control c, double x, double y) { Canvas.SetLeft(c, x); Canvas.SetTop(c, y); cv.Children.Add(c); }

        QKey PopKeyOf(string t, Action a)
        {
            var k = new QKey(t, 70, 25, PopKey, PopKey, 11);
            k.Click += a;
            return k;
        }

        /// <summary>Lines shown in the open order popup (name, width in legs: 1=mono, 2=stereo, 3=LCR, 4=LCRS, 6=5.1).</summary>
        List<Tuple<string, int>> OrderLines()
        {
            var r = new List<Tuple<string, int>>();
            if (_orderKind == "ch")
                for (int i = 0; i < _in.Value; i++) { var it = i < _ch.Count ? _ch[i] : null; r.Add(Tuple.Create(it != null && it.Name.Length > 0 ? it.Name : "Ch " + (i + 1), it != null && it.Stereo ? 2 : 1)); }
            else if (_orderKind == "aux")
            {
                int n = 0;
                for (int i = 0; i < _am.Value; i++) { n++; r.Add(Tuple.Create(i < _mono.Count && _mono[i].Name.Length > 0 ? _mono[i].Name : "Aux " + n, 1)); }
                for (int i = 0; i < _as.Value; i++) { n++; r.Add(Tuple.Create(i < _st.Count && _st[i].Name.Length > 0 ? _st[i].Name : "Aux " + n, 2)); }
            }
            else
            {
                int mw = Read().MasterWidth();
                r.Add(Tuple.Create(mw > 2 ? "Master (" + GroupRow.Format(mw) + ")" : "Master", mw));
                int n = 0;
                for (int i = mw > 2 ? 0 : 1; i < _gs.Value; i++) r.Add(Tuple.Create("Group " + (++n), 2));
                for (int i = 0; i < _gm.Value; i++) r.Add(Tuple.Create("Group " + (++n), 1));
                foreach (var f in new[] { Tuple.Create(3, _lcr.Value), Tuple.Create(4, _lcrs.Value), Tuple.Create(6, _five.Value) })
                    for (int i = mw == f.Item1 ? 1 : 0; i < f.Item2; i++) r.Add(Tuple.Create("Group " + (++n) + " (" + GroupRow.Format(f.Item1) + ")", f.Item1));
            }
            return r;
        }

        void FillOrder()
        {
            if (_orderRows == null) return;
            var lines = OrderLines();
            if (_sel >= lines.Count) _sel = lines.Count - 1;
            _orderRows.Children.Clear();
            for (int i = 0; i < lines.Count; i++)
            {
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("28,66,*"), Height = 21, Background = i == _sel ? White : RowBg };
                row.Children.Add(Cell(Txt(" " + (i + 1), 12), 0));
                row.Children.Add(Cell(Txt(" " + lines[i].Item1, 12, Black, false, 66), 1));
                row.Children.Add(Cell(Txt(" " + (lines[i].Item2 == 1 ? "mono" : lines[i].Item2 == 2 ? "stereo" : GroupRow.Format(lines[i].Item2)), 12), 2));
                foreach (var t in row.Children.OfType<TextBlock>()) { t.VerticalAlignment = VerticalAlignment.Center; t.TextTrimming = TextTrimming.CharacterEllipsis; }
                int idx = i;
                row.PointerPressed += (s, e) => { _sel = idx; FillOrder(); };
                _orderRows.Children.Add(row);
            }
            bool grp = _orderKind == "grp";
            bool ch = _orderKind == "ch";
            _addMono.Live = !ch || ChannelPaths() < SessionPlan.MaxInputs;
            _addStereo.Live = !ch || ChannelPaths() + 2 <= SessionPlan.MaxInputs;
            _up.Live = !grp && _sel > 0 && (ch || SameWidth(_sel, _sel - 1, lines));
            _dn.Live = !grp && _sel >= 0 && _sel < lines.Count - 1 && (ch || SameWidth(_sel, _sel + 1, lines));
            _del.Live = _sel >= 0 && !(grp && _sel == 0) && !(_orderKind == "ch" && lines.Count <= 1);
        }

        static bool SameWidth(int a, int b, List<Tuple<string, int>> l) { return l[a].Item2 == l[b].Item2; }

        void CloseOrder()
        {
            if (_orderKind == null) return;
            _c.Children.Remove(_order); _c.Children.Remove(_orderCatch);
            _order = _orderCatch = null; _orderRows = null; _orderKind = null;
        }

        void Add(bool stereo)
        {
            var lines = OrderLines();
            if (_orderKind == "ch")
            {
                // Quantum3 inserts the new channel before the selected row (at the end with nothing selected)
                if (ChannelPaths() + (stereo ? 2 : 1) > SessionPlan.MaxInputs) return;
                Grow(_ch, _in.Value, false);
                int at = _sel >= 0 ? _sel : _in.Value;
                _ch.Insert(at, StructItem.Blank(stereo));
                _in.Value++; _sel = at;
            }
            else if (_orderKind == "aux")
            {
                var l = stereo ? _st : _mono; var box = stereo ? _as : _am;
                if (box.Value >= box.Max) return;
                int first = stereo ? _am.Value : 0;
                int at = _sel >= 0 && (lines[_sel].Item2 > 1) == stereo ? _sel - first + 1 : box.Value;
                l.Insert(Math.Min(at, l.Count), StructItem.Blank(stereo));
                box.Value++; _sel = first + at;
            }
            else
            {
                var box = stereo ? _gs : _gm;
                if (box.Value >= box.Max) return;
                box.Value++;
                _sel = stereo ? _gs.Value - 1 : _gs.Value + _gm.Value - 1;
            }
            Counted();
        }

        void Delete()
        {
            if (_sel < 0) return;
            var lines = OrderLines();
            if (_orderKind == "ch")
            {
                if (_in.Value <= 1) return;
                if (_sel < _ch.Count) _ch.RemoveAt(_sel);
                _in.Value--;
            }
            else if (_orderKind == "aux")
            {
                bool stereo = lines[_sel].Item2 > 1;
                var l = stereo ? _st : _mono; var box = stereo ? _as : _am;
                int i = stereo ? _sel - _am.Value : _sel;
                if (i < l.Count) l.RemoveAt(i);
                box.Value--;
            }
            else
            {
                if (_sel == 0) return;
                int w = lines[_sel].Item2;
                if (w == 1) _gm.Value--;
                else if (w == 2) _gs.Value--;
                else if (w == 3) _lcr.Value--;
                else if (w == 4) _lcrs.Value--;
                else if (w == 6) _five.Value--;
            }
            Counted();
        }

        void Move(int by)
        {
            var lines = OrderLines();
            int j = _sel + by;
            if (_sel < 0 || j < 0 || j >= lines.Count || (_orderKind != "ch" && !SameWidth(_sel, j, lines)) || _orderKind == "grp") return;
            List<StructItem> l; int off;
            if (_orderKind == "ch") { l = _ch; off = 0; Grow(_ch, _in.Value, false); }
            else if (lines[_sel].Item2 > 1) { l = _st; off = _am.Value; Grow(_st, _as.Value, true); }
            else { l = _mono; off = 0; Grow(_mono, _am.Value, false); }
            var v = l[_sel - off]; l.RemoveAt(_sel - off); l.Insert(j - off, v);
            _sel = j;
            FillOrder();
            if (_orderScroll != null && _orderRows.Children.Count > j) _orderRows.Children[j].BringIntoView();
        }

        // ================================================================== message popup

        Border _msg, _msgCatch;

        void Message(string title, string text, Action onOk = null, string okText = "OK")
        {
            CloseMessage();
            var cv = new Canvas { Width = 320, Height = 140 };
            Place(cv, new Border { Width = 320, Height = 22, Background = Strip }, 0, 0);
            Place(cv, Txt(title, 12, White, true, 320, TextAlignment.Center), 0, 3);
            Place(cv, new TextBlock { Text = text, Width = 296, TextWrapping = TextWrapping.Wrap, FontFamily = Arial, FontSize = 12, Foreground = Black }, 12, 32);
            var ok = BigKey(okText, true, () => { CloseMessage(); if (onOk != null) onOk(); });
            if (onOk != null)
            {
                Place(cv, ok, 120, 98);
                Place(cv, BigKey("Cancel", false, CloseMessage), 220, 98);
            }
            else Place(cv, ok, 220, 98);
            _msgCatch = new Border { Width = 654, Height = 592, Background = C("#30000000") };
            _msgCatch.PointerPressed += (s, e) => e.Handled = true;
            _msg = new Border { Width = 322, Height = 142, Background = Face, BorderBrush = C("#303030"), BorderThickness = new Thickness(1), Child = cv, BoxShadow = BoxShadows.Parse("2 2 10 0 #80000000") };
            Canvas.SetLeft(_msg, 166); Canvas.SetTop(_msg, 220);
            _c.Children.Add(_msgCatch); _c.Children.Add(_msg);
        }

        void CloseMessage()
        {
            if (_msg == null) return;
            _c.Children.Remove(_msg); _c.Children.Remove(_msgCatch); _msg = _msgCatch = null;
        }

        // ================================================================== widgets

        void Put(Control c, double x, double y) { Canvas.SetLeft(c, x - OX); Canvas.SetTop(c, y - OY); _c.Children.Add(c); }

        static TextBlock Txt(string t, double size, IBrush ink = null, bool bold = false, double width = double.NaN, TextAlignment align = TextAlignment.Left)
        {
            return new TextBlock { Text = t, FontFamily = Arial, FontSize = size, Foreground = ink ?? Black, FontWeight = bold ? FontWeight.Bold : FontWeight.Normal, Width = width, TextAlignment = align };
        }

        void RowLabel(string t, double centreY) { Put(Txt(t, 11), 13, centreY - 7); }

        /// <summary>Etched separator: dark line over a light one.</summary>
        void Etch(double x, double y, double w)
        {
            Put(new Border { Width = w, Height = 1, Background = EtchDark }, x, y - 1);
            Put(new Border { Width = w, Height = 1, Background = EtchLight }, x, y);
        }

        QKey QK(string t, double w, double h, Action click, double size = 10.5, bool bold = false, IBrush off = null, IBrush lit = null)
        {
            var k = new QKey(t, w, h, off ?? KeyFace, lit ?? Lit, size, bold);
            k.Click += click;
            return k;
        }

        static string KeyTip(string name)
        {
            switch (name)
            {
                case "in.clear": return "Written to the showfile: clears input channels before applying your list.";
                case "in.auto": return "Channels from your list are patched from the list; unused channels stay unpatched.";
                case "aux.clear": return "Written to the showfile: clears aux busses before applying your mixes.";
                case "aux.auto": return "Written to the showfile: auxes that carry a mix and have no output socket take the next free sockets. Unused auxes stay unpatched.";
                case "grp.clear": return "Written to the showfile: clears group busses before applying your groups.";
                case "grp.auto": return "Written to the showfile: groups from the Groups page with no output socket take the next free sockets. Unused groups stay unpatched.";
                case "mi.auto": return "Written to the showfile: auto-routes matrix inputs from groups when none are set.";
                case "mo.auto": return "Written to the showfile: matrix outputs with a name or sends and no socket take the next free sockets. Unused ones stay unpatched.";
                case "sdrack": return "Written to the showfile: resets rack preamps to 0 dB / 48V off before applying gains.";
                default: return NoFile;
            }
        }

        QKey Toggle(string name, string t, double x, double y, double w, double h, double size = 10.5)
        {
            var k = QK(t, w, h, () => Flip(name), size);
            ToolTip.SetTip(k, KeyTip(name));
            _tog[name] = k;
            Put(k, x, y);
            return k;
        }

        QKey StripKeyOf(string t, Action a)
        {
            var k = new QKey(t, t == "REVERT" ? 48 : 47, 18, StripKey, StripKey, 9) { Fg = C("#B0B0B0") };
            k.Click += a;
            return k;
        }

        Control BigKey(string t, bool tick, Action a)
        {
            var mark = new Path
            {
                Data = Geometry.Parse(tick ? "M1,8 L6,13 L15,2" : "M2,2 L13,13 M13,2 L2,13"),
                Stroke = tick ? C("#20C030") : C("#E02020"), StrokeThickness = 3, Width = 16, Height = 15, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center
            };
            var k = new QKey(t, 91, 31, Face, Face, 11, true) { Fg = Black };
            k.BorderBrush = C("#404040"); k.BorderThickness = new Thickness(0, 0, 1, 1);
            k.SetGlyph(mark);
            k.Click += a;
            return new Border { Width = 92, Height = 32, BorderBrush = C("#E0E0E0"), BorderThickness = new Thickness(1, 1, 0, 0), Child = k };
        }

        QCount Count(double x, double y, int v, int min, int max, bool fixedBox = false)
        {
            var c = new QCount(x, y, v, min, max, fixedBox);
            if (!fixedBox) c.Pressed += OpenKeypad;
            Put(c, x - 3, y - 8);
            return c;
        }

        TextBlock SpareBox(double x, double y, double w)
        {
            var t = new TextBlock { FontFamily = Arial, FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Black, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 3, 0) };
            Put(new Border { Width = w, Height = 18, Background = C("#D2D2D2"), BorderBrush = Black, BorderThickness = new Thickness(1), Child = t }, x, y);
            return t;
        }
    }

    /// <summary>Console key: flat face, 1 px black edge, white legend; lit colour when on; grey legend when not available.</summary>
    class QKey : Border
    {
        readonly TextBlock _t;
        readonly StackPanel _row;
        IBrush _off, _litFace, _fg = Brushes.White;
        bool _lit, _live = true;
        public event Action Click;

        public QKey(string text, double w, double h, IBrush off, IBrush lit, double size = 10.5, bool bold = false)
        {
            Width = w; Height = h; _off = off; _litFace = lit;
            BorderBrush = Brushes.Black; BorderThickness = new Thickness(1);
            _t = new TextBlock { Text = text, FontFamily = StructureDialog.Arial, FontSize = size, FontWeight = bold ? FontWeight.Bold : FontWeight.Normal, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, LineHeight = size + 1 };
            _row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _row.Children.Add(_t);
            Child = _row;
            Paint();
            PointerPressed += (s, e) =>
            {
                if (!_live || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
                e.Handled = true; Opacity = 0.75;
            };
            PointerReleased += (s, e) =>
            {
                if (Opacity >= 1) return;
                Opacity = 1;
                var p = e.GetPosition(this);
                if (_live && p.X >= 0 && p.Y >= 0 && p.X <= Bounds.Width && p.Y <= Bounds.Height && Click != null) Click();
            };
            PointerCaptureLost += (s, e) => Opacity = 1;
        }

        public string Text { get { return _t.Text; } set { _t.Text = value; } }
        public bool Lit { get { return _lit; } set { _lit = value; Paint(); } }
        public bool Live { get { return _live; } set { _live = value; Paint(); } }
        public IBrush Fg { get { return _fg; } set { _fg = value; Paint(); } }
        public void SetFace(IBrush b) { _off = b; Paint(); }
        public void SetGlyph(Control g) { _row.Children.Insert(0, g); }
        public QKey Italic() { _t.FontStyle = FontStyle.Italic; _t.FontWeight = FontWeight.Bold; _t.FontFamily = new FontFamily("Times New Roman, serif"); _t.FontSize = 13; return this; }

        void Paint()
        {
            Background = _lit ? _litFace : _off;
            _t.Foreground = _live ? _fg : new SolidColorBrush(Color.Parse("#9A9A9A"));
        }
    }

    /// <summary>Count field: grey box with blue figures on a round bezel; yellow ring while the keypad edits it.</summary>
    class QCount : Canvas
    {
        readonly TextBlock _t;
        readonly Border _box;
        readonly Ellipse _ring;
        readonly bool _fixed;
        int _v;
        public readonly int Min, Max;
        public readonly double BoxX, BoxY;
        public event Action<QCount> Pressed;

        public QCount(double x, double y, int v, int min, int max, bool fixedBox)
        {
            BoxX = x; BoxY = y; Min = min; Max = max; _fixed = fixedBox;
            Width = 36; Height = 34;
            var bezel = new Ellipse { Width = 34, Height = 34, Fill = new SolidColorBrush(Color.Parse("#636363")) };
            SetLeft(bezel, 1); SetTop(bezel, 0); Children.Add(bezel);
            _ring = new Ellipse { Width = 37, Height = 36, Stroke = new SolidColorBrush(Color.Parse("#FED400")), StrokeThickness = 2.5, IsVisible = false };
            SetLeft(_ring, -0.5); SetTop(_ring, -1); Children.Add(_ring);
            _t = new TextBlock { FontFamily = StructureDialog.Arial, FontSize = 14, FontWeight = FontWeight.Bold, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(1, 0) };
            _box = new Border { Width = 29, Height = 18, Background = new SolidColorBrush(Color.Parse("#D2D2D2")), BorderBrush = Brushes.Black, BorderThickness = new Thickness(1), Child = _t };
            SetLeft(_box, 3.5); SetTop(_box, 8); Children.Add(_box);
            _v = Math.Max(min, Math.Min(max, v));
            Show(_v.ToString(), false);
            if (!fixedBox)
            {
                Cursor = new Cursor(StandardCursorType.Hand);
                PointerPressed += (s, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { e.Handled = true; if (Pressed != null) Pressed(this); } };
                PointerWheelChanged += (s, e) => { e.Handled = true; };
            }
        }

        public int Value { get { return _v; } set { _v = Math.Max(Min, Math.Min(Max, value)); Show(_v.ToString(), false); } }

        public void Editing(bool on) { _ring.IsVisible = on; }

        /// <summary>Selected = the whole value is highlighted (the next digit replaces it), like the console.</summary>
        public void Show(string text, bool selected)
        {
            _t.Text = text;
            if (selected)
            {
                _t.Inlines = null;
                _t.Background = new SolidColorBrush(Color.Parse("#3399FF")); _t.Foreground = Brushes.White;
                _t.HorizontalAlignment = HorizontalAlignment.Right;
            }
            else
            {
                _t.Background = null;
                _t.HorizontalAlignment = HorizontalAlignment.Stretch;
                _t.Foreground = _fixed ? new SolidColorBrush(Color.Parse("#A0A0A0")) : new SolidColorBrush(Color.Parse("#0000F0"));
            }
        }
    }
}
