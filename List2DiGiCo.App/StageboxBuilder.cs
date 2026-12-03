using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Path = System.IO.Path;

namespace List2DiGiCo.App
{
    /// <summary>Build → Stageboxes: racks made of a model and a card per slot, drawn as the rack front.</summary>
    public partial class MainWindow
    {
        RackLibrary _rackLib;
        int _rackSel;

        static Color CardColor(CardType c)
        {
            if (c == null) return Color.Parse("#2A2E3E");
            if (c.Ins > 0 && c.Outs > 0) return Color.Parse("#A58CF5");     // both sides: violet
            // inputs in cool colours, outputs in warm ones; each socket kind its own
            var k = (c.Ins > 0 ? c.InKind : c.OutKind) ?? "";
            Func<string, bool> has = w => k.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0;
            bool hi = (c.Name ?? "").IndexOf("32", StringComparison.Ordinal) >= 0;   // 32-bit cards: a lighter shade of their kind
            if (c.Ins > 0) return Color.Parse(has("aes") ? "#7A8CFF" : has("line") ? "#2EC9B8" : hi ? "#9AD8FF" : "#3FA7F0");   // AES indigo, line teal, mic blue / sky
            return Color.Parse(has("aes") ? "#F2783A" : has("aviom") ? "#EC6FAE" : hi ? "#F5DE6E" : "#F2B233");                 // AES orange, Aviom pink, line amber / yellow
        }

        /// <summary>The card's name as printed on its face: "MIC", "LINE OUT", "AES I/O"; a card of the user's own is shown by its name.</summary>
        static string FaceName(CardType c)
        {
            switch ((c.Name ?? "").Trim().ToLowerInvariant())
            {
                case "mic / line in": return "MIC";
                case "32-bit mic pre": return "MIC\n32-BIT";
                case "line in": return "LINE IN";
                case "aes in": return "AES IN";
                case "aes in / out": return "AES I/O";
                case "line out": return "LINE OUT";
                case "32-bit dac out": return "LINE OUT\n32-BIT";
                case "aes out": return "AES OUT";
                case "aviom out": return "AVIOM";
                default: return (c.Name ?? "").ToUpperInvariant();
            }
        }

        /// <summary>A key to the rack front: each card type in this rack with its colour and side, and the two XLR shapes.</summary>
        Control Legend(BuiltRack r, RackModel model)
        {
            var used = new List<CardType>();
            for (int i = 0; i < r.Cards.Count; i++)
            {
                var c = _rackLib.Card(model != null && model.Locked(i) ? model.FixedCard(i) : r.Cards[i]);
                if (c != null && !used.Contains(c)) used.Add(c);
            }
            var wrap = new WrapPanel { Orientation = Orientation.Horizontal, MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
            Func<Control, Control> item = c => { c.Margin = new Thickness(0, 0, 22, 6); return c; };
            foreach (var c in used)
            {
                var col = CardColor(c);
                var side = c.Ins > 0 && c.Outs > 0 ? c.Ins + " in / " + c.Outs + " out" : c.Ins > 0 ? c.Ins + " in" : c.Outs + " out";
                wrap.Children.Add(item(Ui.Row(8,
                    new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(col), VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = c.Name, FontSize = 12.5, Foreground = Ui.Ink, VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = side, FontSize = 12, Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center })));
            }
            var grey = Color.Parse("#AEB4C8");
            wrap.Children.Add(item(Ui.Row(6, Xlr(grey, true), new TextBlock { Text = "input socket (female)", FontSize = 12, Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center })));
            wrap.Children.Add(item(Ui.Row(6, Xlr(grey, false), new TextBlock { Text = "output socket (male)", FontSize = 12, Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center })));
            return wrap;
        }

        /// <summary>Racks set to a built stagebox get its cards and socket names in the session (Quantum3 shows them in Audio I/O).</summary>
        /// <param name="racks">a copy of the rack setup when called off the UI thread; null = the live list</param>
        void ConformBuiltRacks(Q3Session s, System.Text.StringBuilder log, List<RackSetup> racks = null)
        {
            RackLibrary rl;
            try { rl = RackLibrary.Load(_configDir); } catch { return; }
            foreach (var r in racks ?? _racks)
            {
                int n;
                if (!r.Used || string.IsNullOrEmpty(r.Box) || !int.TryParse(r.Rack, out n) || n < 1) continue;
                var dev = s.PortDeviceName(n);
                var pd = dev == null ? null : Q3Ports.Device(dev);
                if (pd != null && pd.Dmi) continue;   // DMI cards have fixed I/O; racks take a layout of their model
                var b = rl.Rack(r.Box);
                if (b == null) continue;
                var io = rl.Placed(b);   // a MiniRack card sits at its own slot
                s.ConformRack(n, false, io.In, log);
                s.ConformRack(n, true, io.Out, log);
            }
        }

        /// <summary>The rule files plus every built stagebox as a stagebox type (with its sockets per kind).</summary>
        Library LoadLibrary()
        {
            var lib = Library.Load(_configDir);
            foreach (var bad in lib.Skipped) AppLog.Warn("rule skipped, not a valid pattern: " + bad);
            try
            {
                var rl = RackLibrary.Load(_configDir);
                foreach (var r in rl.Racks)
                {
                    var io = rl.Io(r);
                    lib.Boxes.RemoveAll(b => string.Equals(b.Name, r.Name, StringComparison.OrdinalIgnoreCase));
                    lib.Boxes.Add(new StageboxType { Name = r.Name, Inputs = io.InCount, Outputs = io.OutCount, Kinds = io.Counts(), Model = r.Model });
                }
            }
            catch (Exception) { }   // a broken racks.txt only hides the built stageboxes; the Build screen shows the error
            return lib;
        }

        void StartBoxes()
        {
            try { _rackLib = RackLibrary.Load(_configDir); }
            catch (Exception ex) { Status("Can't read the rack files: " + ex.Message, true); return; }
            if (_rackSel >= _rackLib.Racks.Count) _rackSel = _rackLib.Racks.Count - 1;
            if (_rackSel < 0) _rackSel = 0;

            var left = Ui.Col(2, new TextBlock { Text = "Your stageboxes", FontSize = 15, Foreground = Ui.Label, Margin = new Thickness(14, 0, 0, 10) });
            for (int i = 0; i < _rackLib.Racks.Count; i++)
            {
                var r = _rackLib.Racks[i];
                var io = _rackLib.Io(r);
                int at = i;
                var b = new Border
                {
                    Padding = new Thickness(14, 10), CornerRadius = new CornerRadius(10), Cursor = new Cursor(StandardCursorType.Hand),
                    Background = i == _rackSel ? Ui.Raised : Brushes.Transparent,
                    BorderBrush = i == _rackSel ? Ui.Lavender : Brushes.Transparent, BorderThickness = new Thickness(1),
                    Child = Ui.Col(3,
                        new TextBlock { Text = r.Name, FontSize = 14.5, Foreground = Ui.Ink, TextTrimming = TextTrimming.CharacterEllipsis },
                        new TextBlock { Text = r.Model + "   " + io.InCount + " in / " + io.OutCount + " out", FontSize = 12, Foreground = Ui.Dim })
                };
                b.PointerReleased += (s, e) => { _rackSel = at; StartBoxes(); };
                left.Children.Add(b);
            }
            if (_rackLib.Racks.Count == 0)
                left.Children.Add(new TextBlock { Text = "None yet. Build one from a rack model and the cards in its slots.", FontSize = 13, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(14, 0, 8, 0) });
            var add = Ui.Key("New stagebox", NewRack, null, "lav");
            add.Margin = new Thickness(14, 14, 0, 0); add.HorizontalAlignment = HorizontalAlignment.Left;
            left.Children.Add(add);
            var leftCard = new Border { Child = left, Width = 300, Padding = new Thickness(8, 18, 8, 16), CornerRadius = new CornerRadius(16), Background = Ui.Panel, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Top };

            Control right = _rackLib.Racks.Count == 0 ? (Control)new Border() : RackEditor(_rackLib.Racks[_rackSel]);
            var body = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,24,Auto") };
            Grid.SetColumn(right, 2);
            body.Children.Add(leftCard); body.Children.Add(right);

            var note = new TextBlock
            {
                Text = "Rack models and cards are in " + Path.Combine(_configDir, "rackmodels.txt") + " and cards.txt. A built stagebox shows up as a stagebox type in a project's Audio I/O.",
                FontSize = 12, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 22, 0, 0), MaxWidth = 1000, HorizontalAlignment = HorizontalAlignment.Left
            };
            var page = Page(ViewHead("Stageboxes", "Pick a rack model, then click each slot to choose its card. The rack's budget caps what reaches the console.", _boxesClose ?? StartBuild, _boxesClose != null ? "Done" : "Back"), body, note);
            page.MaxWidth = 1500;
            if (_boxesHost != null) _boxesHost(page); else StartView(page, null);
        }

        void NewRack()
        {
            var m = _rackLib.Models.FirstOrDefault();
            int n = 1;
            while (_rackLib.Rack("Stagebox " + n) != null) n++;
            var r = new BuiltRack { Name = "Stagebox " + n, Model = m != null ? m.Name : "" };
            for (int i = 0; i < (m != null ? m.Slots : 8); i++) r.Cards.Add(null);
            _rackLib.Racks.Add(r);
            _rackSel = _rackLib.Racks.Count - 1;
            SaveRacks();
            StartBoxes();
        }

        void SaveRacks()
        {
            try { _rackLib.SaveRacks(); ReloadLib(); }
            catch (Exception ex) { Status("Can't save racks.txt: " + ex.Message, true); }
        }

        Control RackEditor(BuiltRack r)
        {
            var model = _rackLib.Model(r.Model);
            var name = new TextBox { Text = r.Name, Width = 300, FontSize = 15 };
            name.LostFocus += (s, e) =>
            {
                var t = (name.Text ?? "").Trim();
                if (t.Length == 0 || t == r.Name) { name.Text = r.Name; return; }
                if (_rackLib.Rack(t) != null) { Status("There is already a stagebox called " + t + ".", true); name.Text = r.Name; return; }
                r.Name = t; SaveRacks(); StartBoxes();
            };
            name.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; Focus(); } };
            var models = new ComboBox { ItemsSource = _rackLib.Models.Select(m => m.Name + "  (" + m.Slots + " slots, " + m.MaxIn + " in / " + m.MaxOut + " out)").ToList(), Width = 330, SelectedIndex = _rackLib.Models.IndexOf(model) };
            models.SelectionChanged += (s, e) =>
            {
                if (models.SelectedIndex < 0) return;
                var m = _rackLib.Models[models.SelectedIndex];
                if (m.Name == r.Model) return;
                r.Model = m.Name;
                while (r.Cards.Count < m.Slots) r.Cards.Add(null);
                if (!_rackLib.Arrange(r) && r.Cards.Count > m.Slots) r.Cards.RemoveRange(m.Slots, r.Cards.Count - m.Slots);
                SaveRacks(); StartBoxes();
            };
            var del = Ui.Key("Delete stagebox", () =>
            {
                _rackLib.Racks.Remove(r);
                _rackSel = Math.Max(0, _rackSel - 1);
                SaveRacks(); StartBoxes();
            }, null, "danger");
            // same slot as the fields (an empty label above, the field's height) so it lines up with the name and model boxes
            del.MinHeight = 0; del.Height = 32; del.Padding = new Thickness(14, 0);

            var top = Ui.Row(14, Field("Name", name), Field("Rack model", models), Field(" ", del));
            var io = _rackLib.Io(r);
            var front = Ui.Col(10, RackFront(r, model), Legend(r, model));
            return Ui.Col(18, top, front, Budget(io, model), Sockets(io));
        }

        /// <summary>The rack drawn from the front: ears with screws, one bay per slot. Click a bay to choose its card.</summary>
        Control RackFront(BuiltRack r, RackModel model)
        {
            int slots = r.Cards.Count;
            Func<StackPanel> strip = () => new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            var anyBays = strip(); var inBays = strip(); var outBays = strip();
            int inLeft = model != null ? model.MaxIn : int.MaxValue, outLeft = model != null ? model.MaxOut : int.MaxValue;
            for (int i = 0; i < slots; i++)
            {
                bool locked = model != null && model.Locked(i);
                var card = _rackLib.Card(locked ? model.FixedCard(i) : r.Cards[i]);
                int side = model != null ? model.Side(i) : 0;
                bool wrong = card != null && !RackModel.Fits(card, side);
                int ins = card == null || wrong || side == 2 ? 0 : card.Ins, outs = card == null || wrong || side == 1 ? 0 : card.Outs;
                bool overIn = ins > 0 && inLeft < ins, overOut = outs > 0 && outLeft < outs;
                // red: nothing of the card reaches the console (or it sits on the wrong side); a card cut part-way shows amber
                bool over = card != null && (wrong || ((ins == 0 || inLeft <= 0) && (outs == 0 || outLeft <= 0)));
                bool part = !over && (overIn || overOut);
                inLeft -= ins; outLeft -= outs;
                (side == 1 ? inBays : side == 2 ? outBays : anyBays).Children.Add(Bay(r, i, card, side, over, part, wrong, locked));
            }
            Control bays = anyBays;
            if (model != null && model.Split)
            {
                Func<string, IBrush, StackPanel, Control> sect = (t, br, p) =>
                    Ui.Col(6, new TextBlock { Text = t, FontSize = 11, Foreground = br, Margin = new Thickness(2, 0, 0, 0) }, p);
                var sides = Ui.Row(22,
                    sect("Input cards (slots 1–" + model.InSlots + ")", Ui.Cyan, inBays),
                    sect("Output cards (slots " + (model.InSlots + 1) + "–" + (model.InSlots + model.OutSlots) + ")", Ui.Amber, outBays));
                if (anyBays.Children.Count > 0) sides.Children.Add(sect("Any card", Ui.Dim, anyBays));
                bays = sides;
            }
            var screws = new Func<Control>(() =>
            {
                var c = Ui.Col(0);
                c.Width = 30; c.VerticalAlignment = VerticalAlignment.Stretch;
                var top = new Ellipse { Width = 11, Height = 11, Fill = Ui.Field, Stroke = Ui.Line, StrokeThickness = 1.5, Margin = new Thickness(0, 14, 0, 0) };
                var bot = new Ellipse { Width = 11, Height = 11, Fill = Ui.Field, Stroke = Ui.Line, StrokeThickness = 1.5 };
                var g = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Width = 30 };
                bot.Margin = new Thickness(0, 0, 0, 14);
                Grid.SetRow(bot, 2);
                g.Children.Add(top); g.Children.Add(bot);
                return g;
            });
            var label = new TextBlock { Text = (model != null ? model.Name : r.Model) + "   " + r.Name, FontSize = 11.5, Foreground = Ui.Dim, Margin = new Thickness(4, 0, 0, 8) };
            var inner = Ui.Col(0, label, bays);
            var row = Ui.Row(10, screws(), inner, screws());
            return new Border
            {
                Child = row, Padding = new Thickness(6, 12, 6, 14), CornerRadius = new CornerRadius(10), HorizontalAlignment = HorizontalAlignment.Left,
                Background = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                    GradientStops = { new GradientStop(Color.Parse("#252A3A"), 0), new GradientStop(Color.Parse("#181B26"), 1) }
                },
                BorderBrush = new SolidColorBrush(Color.Parse("#343A50")), BorderThickness = new Thickness(1)
            };
        }

        Control Bay(BuiltRack r, int slot, CardType card, int side, bool over, bool part, bool wrong, bool locked)
        {
            var col = CardColor(card);
            var face = new Grid { RowDefinitions = new RowDefinitions("6,*,Auto"), Width = 54, Height = 222 };
            face.Children.Add(new Border { Background = new SolidColorBrush(col), CornerRadius = new CornerRadius(3, 3, 0, 0), Opacity = card == null ? 0.25 : 1 });

            var mid = new StackPanel { Spacing = 5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
            if (card != null)
            {
                // input sockets are female XLRs, output sockets male; an I/O card in a free slot shows both
                int n = Math.Min(8, side == 1 ? card.Ins : side == 2 ? card.Outs : Math.Max(card.Ins, card.Outs));
                for (int k = 0; k < n; k++)
                {
                    bool male = side == 2 || (side == 0 && (card.Ins == 0 || (card.Outs > 0 && k >= n / 2)));
                    mid.Children.Add(Xlr(col, !male));
                }
            }
            else mid.Children.Add(new TextBlock { Text = "empty", FontSize = 10.5, Foreground = Ui.Dim, Margin = new Thickness(0, 70, 0, 0) });
            Grid.SetRow(mid, 1);
            face.Children.Add(mid);
            var tag = new TextBlock
            {
                Text = card == null ? (slot + 1).ToString() : FaceName(card) + "\n" + (locked ? "fixed" : ShortCard(card, side)), FontSize = 9.5, FontWeight = FontWeight.Bold, TextAlignment = TextAlignment.Center,
                Foreground = card == null ? Ui.Dim : new SolidColorBrush(col), Margin = new Thickness(1, 4, 1, 6), TextWrapping = TextWrapping.Wrap, LineHeight = 12
            };
            Grid.SetRow(tag, 2);
            face.Children.Add(tag);

            var b = new Border
            {
                Child = face, CornerRadius = new CornerRadius(4), Cursor = new Cursor(locked ? StandardCursorType.Arrow : StandardCursorType.Hand),
                Background = card == null ? Ui.Field : new SolidColorBrush(Color.FromArgb(24, col.R, col.G, col.B)),
                BorderBrush = over ? Ui.Red : part ? Ui.Amber : Ui.Line, BorderThickness = new Thickness(over || part ? 1.5 : 1), Opacity = over ? 0.55 : 1
            };
            ToolTip.SetTip(b, "Slot " + (slot + 1) + ": " + (card == null ? "empty" : card.Name + (card.Ins > 0 ? ", " + card.Ins + " " + card.InKind + " in" : "") + (card.Outs > 0 ? ", " + card.Outs + " " + card.OutKind + " out" : ""))
                + (wrong ? ". This is an " + (side == 1 ? "input" : "output") + " slot: the card gives nothing here." : over ? ". Over the rack's budget: these sockets don't reach the console." : part ? ". Partly over the rack's budget: only some of its sockets reach the console." : "") + (locked ? "\nBuilt into the rack: this slot can't be changed." : "\nClick to choose the card."));
            if (locked) return b;
            b.PointerEntered += (s, e) => { if (!over) b.BorderBrush = Ui.Lavender; };
            b.PointerExited += (s, e) => b.BorderBrush = over ? Ui.Red : part ? Ui.Amber : Ui.Line;

            var menu = new MenuFlyout();
            Action<string> set = c => { r.Cards[slot] = c; SaveRacks(); StartBoxes(); };
            foreach (var c in _rackLib.Cards.Where(c => RackModel.Fits(c, side)))
            {
                var cc = c;
                var dot = new Ellipse { Width = 10, Height = 10, Fill = new SolidColorBrush(CardColor(c)) };
                menu.Items.Add(new MenuItem
                {
                    Header = Ui.Row(10, dot, new TextBlock { Text = c.Name, Width = 140 }, new TextBlock { Text = (c.Ins > 0 ? c.Ins + " in" : "") + (c.Ins > 0 && c.Outs > 0 ? " / " : "") + (c.Outs > 0 ? c.Outs + " out" : ""), Foreground = Ui.Dim }),
                    Command = new Relay(() => set(cc.Name))
                });
            }
            menu.Items.Add(new Separator());
            menu.Items.Add(new MenuItem { Header = "Empty slot", Command = new Relay(() => set(null)) });
            var model = _rackLib.Model(r.Model);
            if (slot > 0 && r.Cards[slot - 1] != null && (model == null || model.Side(slot - 1) == side) && RackModel.Fits(_rackLib.Card(r.Cards[slot - 1]), side))
                menu.Items.Add(new MenuItem { Header = "Same as slot " + slot, Command = new Relay(() => set(r.Cards[slot - 1])) });
            b.PointerReleased += (s, e) => { if (e.InitialPressMouseButton == MouseButton.Left || e.InitialPressMouseButton == MouseButton.Right) menu.ShowAt(b); };
            return b;
        }

        static string ShortCard(CardType c, int side)
        {
            if (side == 1) return c.Ins + " in";
            if (side == 2) return c.Outs + " out";
            if (c.Ins > 0 && c.Outs > 0) return c.Ins + " i/o";
            return c.Ins > 0 ? c.Ins + " in" : c.Outs + " out";
        }

        /// <summary>A socket drawn as a small XLR face: female (inputs) = filled body with three holes, male (outputs) = ring with three pins.</summary>
        static Control Xlr(Color col, bool female)
        {
            const double d = 17;
            var c = new Canvas { Width = d, Height = d };
            c.Children.Add(new Ellipse
            {
                Width = d, Height = d, Stroke = new SolidColorBrush(col), StrokeThickness = 1.4,
                Fill = new SolidColorBrush(female ? Color.FromArgb(230, col.R, col.G, col.B) : Color.FromArgb(28, col.R, col.G, col.B))
            });
            var pinBrush = female ? new SolidColorBrush(Color.Parse("#141722")) : new SolidColorBrush(col);
            double p = female ? 3.4 : 3;
            foreach (var xy in new[] { new Point(5.4, 6.6), new Point(11.6, 6.6), new Point(8.5, 11.8) })
            {
                var pin = new Ellipse { Width = p, Height = p, Fill = pinBrush };
                Canvas.SetLeft(pin, xy.X - p / 2); Canvas.SetTop(pin, xy.Y - p / 2);
                c.Children.Add(pin);
            }
            return c;
        }

        /// <summary>Two meters: what the cards add up to against the rack's input and output budget.</summary>
        static Control Budget(RackIo io, RackModel m)
        {
            Func<string, int, int, int, Control> meter = (label, used, wanted, max) =>
            {
                double w = 300;
                var track = new Grid { Width = w, Height = 10, HorizontalAlignment = HorizontalAlignment.Left };
                track.Children.Add(new Border { Background = Ui.Field, CornerRadius = new CornerRadius(5), BorderBrush = Ui.Line, BorderThickness = new Thickness(1) });
                if (max > 0 && used > 0)
                    track.Children.Add(new Border { Background = wanted > max ? Ui.Amber : Ui.Cyan, CornerRadius = new CornerRadius(5), Width = w * Math.Min(1, used / (double)max), HorizontalAlignment = HorizontalAlignment.Left });
                var text = used + " of " + (m != null ? max.ToString() : "?") + (wanted > used ? "   (" + (wanted - used) + " over the budget, not used)" : "");
                return Ui.Col(6, Ui.Row(10, new TextBlock { Text = label, FontFamily = Ui.Tight, FontWeight = FontWeight.Bold, Foreground = Ui.Label, FontSize = 13, Width = 70 }, new TextBlock { Text = text, FontFamily = Ui.Tight, FontWeight = FontWeight.SemiBold, FontSize = 13.5, Foreground = wanted > used ? Ui.Amber : Ui.Ink }), track);
            };
            return Ui.Row(40, meter("Inputs", io.InCount, io.InWanted, m != null ? m.MaxIn : 0), meter("Outputs", io.OutCount, io.OutWanted, m != null ? m.MaxOut : 0));
        }

        /// <summary>The socket names the console will show, as ranges: "Mic 1–48, AES i/o 1–8".</summary>
        static Control Sockets(RackIo io)
        {
            Func<List<string>, string> ranges = kinds =>
            {
                var parts = new List<string>();
                foreach (var g in kinds.GroupBy(k => k)) parts.Add(g.Key + " 1–" + g.Count());
                return parts.Count == 0 ? "none" : string.Join(",   ", parts);
            };
            return Ui.Col(6,
                Ui.Row(10, new TextBlock { Text = "In", Foreground = Ui.Cyan, FontSize = 13, Width = 34 }, new TextBlock { Text = ranges(io.In), FontSize = 13, Foreground = Ui.Ink }),
                Ui.Row(10, new TextBlock { Text = "Out", Foreground = Ui.Amber, FontSize = 13, Width = 34 }, new TextBlock { Text = ranges(io.Out), FontSize = 13, Foreground = Ui.Ink }));
        }
    }

    /// <summary>Minimal ICommand for menu items.</summary>
    sealed class Relay : System.Windows.Input.ICommand
    {
        readonly Action _a;
        public Relay(Action a) { _a = a; }
        public event EventHandler CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object p) { return true; }
        public void Execute(object p) { _a(); }
    }
}
