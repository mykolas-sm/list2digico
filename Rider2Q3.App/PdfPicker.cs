using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Rider2Q3.App
{
    /// <summary>PDF column picker: the pages as they look, each table outlined (cyan = input list, amber = output list),
    /// its column edges as lines to drag and a label on every column saying what it holds. Opens with the app's own guess.</summary>
    public class PdfPicker : Dialog
    {
        readonly PdfDoc _doc;
        public List<PdfRegion> Regions { get; private set; }
        /// <summary>The user chose the old automatic reading instead.</summary>
        public bool UseClassic { get; private set; }

        int _page = 1;
        PdfRegion _sel;
        double _s = 1.4;
        readonly Canvas _paper = new Canvas(), _over = new Canvas { Background = Brushes.Transparent };
        readonly Panel _stack = new Panel();
        readonly ScrollViewer _scroll;
        readonly StackPanel _pages = new StackPanel { Spacing = 4 }, _tablePane = new StackPanel { Spacing = 10 };
        readonly TextBlock _zoomText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Dim, FontSize = 12, Width = 44, TextAlignment = TextAlignment.Center };

        static readonly IBrush PaperBg = new SolidColorBrush(Color.Parse("#F7F7F4")), PaperInk = new SolidColorBrush(Color.Parse("#2A2C33")),
            RuleBrush = new SolidColorBrush(Color.Parse("#C9CCD6")), HeaderShade = new SolidColorBrush(Color.FromArgb(46, 110, 116, 140));

        public PdfPicker(PdfDoc doc, List<PdfRegion> regions, string file) : base("Columns in " + file, 1500, 900)
        {
            _doc = doc;
            Regions = regions;
            Background = Ui.Bg;
            _sel = regions.FirstOrDefault();
            if (_sel != null) _page = _sel.Page;

            _stack.Children.Add(_paper); _stack.Children.Add(_over);
            _stack.HorizontalAlignment = HorizontalAlignment.Center;
            _stack.Margin = new Thickness(24, 34, 24, 24);
            _scroll = new ScrollViewer { Content = _stack, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, Background = Ui.Bg };
            WireDrawing();

            var helpBar = new DockPanel { Margin = new Thickness(18, 12, 18, 10) };
            var helpKey = Ui.HelpKey("PDF column picker",
                Tuple.Create("Cyan / Amber", "Cyan boxes read as Inputs, Amber boxes read as Outputs"),
                Tuple.Create("Column chip", "Click a column label above the box to assign what it holds"),
                Tuple.Create("Drag divider", "Move a column edge; double-click in a box to add one; right-click to remove"),
                Tuple.Create("Drag paper", "Draw a box around a table the app missed; Delete removes selected table"),
                Tuple.Create("Page Up / Down", "Switch pages (or Ctrl + Left / Right)"));
            DockPanel.SetDock(helpKey, Dock.Right);
            helpBar.Children.Add(helpKey);
            helpBar.Children.Add(new TextBlock { Text = "Cyan = inputs, Amber = outputs. Click column labels to assign fields, or drag edges to adjust.", Foreground = Ui.Dim, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            var help = helpBar;

            var zoom = Ui.Row(6, Ui.Key("−", () => Zoom(1 / 1.2), "Zoom out", "iconbtn"), _zoomText, Ui.Key("+", () => Zoom(1.2), "Zoom in", "iconbtn"), Ui.Key("Fit width", FitWidth));
            var side = new ScrollViewer
            {
                Content = Ui.Col(16, Section("Pages", _pages), Section("Table", _tablePane), Section("Zoom", zoom)),
                Width = 330, Padding = new Thickness(16, 4, 16, 16)
            };
            var body = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            var main = new Border { Child = _scroll, BorderBrush = Ui.Line, BorderThickness = new Thickness(1, 0, 0, 0) };
            Grid.SetColumn(main, 1);
            body.Children.Add(side); body.Children.Add(main);

            var classic = Ui.Key("Read without the picker", () => { UseClassic = true; Close(true); }, "Skip this step: the app splits rows and columns on its own, as before");
            Content = Ui.Dock(help, body, Footer(classic, new Border { Width = 24 }, Ui.Key("Cancel", () => Close(false)), Ui.Key("Next: check rows", Done, "Turn the tables into rows; you can still fix single rows on the next screen", "go")));

            KeyDown += (s, e) =>
            {
                if (Ui.IsTyping(e.Source, this)) return;
                if ((e.Key == Key.Delete || e.Key == Key.Back) && _sel != null) { RemoveTable(_sel); e.Handled = true; }
                else if (e.Key == Key.PageDown || e.Key == Key.Right && (e.KeyModifiers & KeyModifiers.Control) != 0) { GoPage(_page + 1); e.Handled = true; }
                else if (e.Key == Key.PageUp || e.Key == Key.Left && (e.KeyModifiers & KeyModifiers.Control) != 0) { GoPage(_page - 1); e.Handled = true; }
            };
            Opened += (s, e) => { FitWidth(); };
            Refresh();
        }

        static Control Section(string title, Control body)
        {
            return Ui.Col(8, new TextBlock { Text = title, FontSize = 12, Foreground = Ui.Label, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 10, 0, 0) }, body);
        }

        void Done()
        {
            if (!Regions.Any(r => r.Roles.Any(x => x >= 0)))
            {
                _ = Alert.Show(this, "Nothing to import", "No table has a column marked yet. Click a column's label and choose what it holds, or mark a table by dragging on the page.");
                return;
            }
            Close(true);
        }

        // ------------------------------------------------------------ geometry

        double[] Box { get { return _doc.Pages.Count == 0 ? new double[] { 0, 0, 595, 842 } : _doc.Pages[Math.Max(0, Math.Min(_doc.Pages.Count - 1, _page - 1))]; } }
        double PX(double x) { return (x - Box[0]) * _s; }
        double PY(double y) { return (Box[3] - y) * _s; }
        double FromX(double px) { return px / _s + Box[0]; }
        double FromY(double py) { return Box[3] - py / _s; }

        void Zoom(double f) { _s = Math.Max(0.5, Math.Min(4, _s * f)); DrawPage(); }

        void FitWidth()
        {
            double w = _scroll.Bounds.Width > 100 ? _scroll.Bounds.Width : 1100;
            _s = Math.Max(0.5, Math.Min(4, (w - 60) / Math.Max(100, Box[2] - Box[0])));
            DrawPage();
        }

        void GoPage(int p)
        {
            if (p < 1 || p > _doc.Pages.Count || p == _page) return;
            _page = p;
            if (_sel == null || _sel.Page != p) _sel = Regions.FirstOrDefault(r => r.Page == p);
            Refresh();
            _scroll.Offset = new Vector(0, 0);
        }

        void Refresh() { DrawPage(); BuildSide(); }

        // ------------------------------------------------------------ the page

        void DrawPage()
        {
            _zoomText.Text = Math.Round(_s / 1.4 * 100) + "%";
            var b = Box;
            double w = (b[2] - b[0]) * _s, h = (b[3] - b[1]) * _s;
            _paper.Children.Clear();
            _paper.Width = _over.Width = w; _paper.Height = _over.Height = h;
            _paper.Children.Add(new Border { Width = w, Height = h, Background = PaperBg, BoxShadow = new BoxShadows(new BoxShadow { Blur = 18, Color = Color.FromArgb(120, 0, 0, 0) }) });
            foreach (var r in _doc.Rules.Where(r => r.Page == _page))
                _paper.Children.Add(new Line { StartPoint = new Point(PX(r.X), PY(r.Y0)), EndPoint = new Point(PX(r.X), PY(r.Y1)), Stroke = RuleBrush, StrokeThickness = 1 });
            foreach (var t in PdfLayout.Tokens(_doc, _page))
            {
                var tb = new TextBlock { Text = t.Text, FontSize = Math.Max(3, t.Size * _s * 0.9), Foreground = PaperInk, IsHitTestVisible = false };
                Canvas.SetLeft(tb, PX(t.X)); Canvas.SetTop(tb, PY(t.Y) - t.Size * _s * 0.95);
                _paper.Children.Add(tb);
            }
            DrawOverlay();
        }

        IBrush KindBrush(PdfRegion r) { return r.Out ? Ui.Amber : Ui.Cyan; }
        static Color KindColor(PdfRegion r) { return r.Out ? Color.Parse("#F2B233") : Color.Parse("#5CB8FF"); }

        void DrawOverlay()
        {
            _over.Children.Clear();
            foreach (var r in Regions.Where(r => r.Page == _page).OrderBy(r => r == _sel ? 1 : 0))
            {
                bool sel = r == _sel;
                var c = KindColor(r);
                double x0 = PX(r.X0), x1 = PX(r.X1), y0 = PY(r.Top), y1 = PY(r.Bottom);
                // header lines: shaded, they are not imported
                var lines = PdfLayout.LinesIn(_doc, r);
                if (r.HeaderLines > 0 && lines.Count > 0)
                {
                    var last = lines[Math.Min(lines.Count, r.HeaderLines) - 1];
                    double hy = PY(last.Y - 0.4 * last.Size);
                    var shade = new Border { Width = Math.Max(0, x1 - x0), Height = Math.Max(0, hy - y0), Background = HeaderShade, IsHitTestVisible = false };
                    Canvas.SetLeft(shade, x0); Canvas.SetTop(shade, y0);
                    _over.Children.Add(shade);
                }
                var box = new Border
                {
                    Width = Math.Max(4, x1 - x0), Height = Math.Max(4, y1 - y0),
                    Background = new SolidColorBrush(Color.FromArgb((byte)(sel ? 26 : 14), c.R, c.G, c.B)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb((byte)(sel ? 255 : 150), c.R, c.G, c.B)), BorderThickness = new Thickness(sel ? 2 : 1.25),
                    Cursor = new Cursor(StandardCursorType.SizeAll)
                };
                ToolTip.SetTip(box, (r.Out ? "Output list" : "Input list") + " table. Drag to move it, double-click to add a column edge.");
                Canvas.SetLeft(box, x0); Canvas.SetTop(box, y0);
                WireBox(box, r);
                _over.Children.Add(box);

                for (int i = 0; i < r.Dividers.Count; i++) _over.Children.Add(Divider(r, i, y0, y1));
                for (int col = 0; col < r.Columns; col++) _over.Children.Add(RoleChip(r, col, y0));
                if (sel) foreach (var edge in new[] { "L", "R", "T", "B" }) _over.Children.Add(Edge(r, edge, x0, x1, y0, y1));
            }
        }

        // ------------------------------------------------------------ dividers, edges, labels

        Control Divider(PdfRegion r, int i, double y0, double y1)
        {
            var c = KindColor(r);
            var line = new Border { Width = 2, Background = new SolidColorBrush(c), HorizontalAlignment = HorizontalAlignment.Center };
            var hit = new Border { Width = 11, Height = Math.Max(4, y1 - y0), Background = Brushes.Transparent, Child = line, Cursor = new Cursor(StandardCursorType.SizeWestEast) };
            ToolTip.SetTip(hit, "Drag to move this column edge. Right-click removes it.");
            Canvas.SetLeft(hit, PX(r.Dividers[i]) - 5.5); Canvas.SetTop(hit, y0);
            double start = 0; bool drag = false;
            hit.PointerPressed += (s, e) =>
            {
                var pt = e.GetCurrentPoint(_over);
                e.Handled = true;
                Select(r, false);
                if (pt.Properties.IsRightButtonPressed) { RemoveDivider(r, i); return; }
                start = pt.Position.X; drag = true; e.Pointer.Capture(hit);
            };
            hit.PointerMoved += (s, e) =>
            {
                if (!drag) return;
                double x = e.GetPosition(_over).X;
                double lo = i == 0 ? PX(r.X0) + 3 : PX(r.Dividers[i - 1]) + 3, hi = i == r.Dividers.Count - 1 ? PX(r.X1) - 3 : PX(r.Dividers[i + 1]) - 3;
                Canvas.SetLeft(hit, Math.Max(lo, Math.Min(hi, x)) - 5.5);
            };
            hit.PointerReleased += (s, e) =>
            {
                if (!drag) return;
                drag = false; e.Pointer.Capture(null);
                double x = Canvas.GetLeft(hit) + 5.5;
                if (Math.Abs(x - start) > 0.5) { r.Dividers[i] = FromX(x); r.Dividers.Sort(); Changed(); }
            };
            return hit;
        }

        Control Edge(PdfRegion r, string which, double x0, double x1, double y0, double y1)
        {
            bool vert = which == "L" || which == "R";
            var hit = new Border { Background = Brushes.Transparent, Cursor = new Cursor(vert ? StandardCursorType.SizeWestEast : StandardCursorType.SizeNorthSouth) };
            if (vert) { hit.Width = 9; hit.Height = Math.Max(4, y1 - y0); Canvas.SetLeft(hit, (which == "L" ? x0 : x1) - 4.5); Canvas.SetTop(hit, y0); }
            else { hit.Height = 9; hit.Width = Math.Max(4, x1 - x0); Canvas.SetLeft(hit, x0); Canvas.SetTop(hit, (which == "T" ? y0 : y1) - 4.5); }
            ToolTip.SetTip(hit, "Drag to resize the table");
            bool drag = false;
            hit.PointerPressed += (s, e) => { e.Handled = true; drag = true; e.Pointer.Capture(hit); };
            hit.PointerMoved += (s, e) =>
            {
                if (!drag) return;
                var p = e.GetPosition(_over);
                if (vert) Canvas.SetLeft(hit, p.X - 4.5); else Canvas.SetTop(hit, p.Y - 4.5);
            };
            hit.PointerReleased += (s, e) =>
            {
                if (!drag) return;
                drag = false; e.Pointer.Capture(null);
                double px = Canvas.GetLeft(hit) + 4.5, py = Canvas.GetTop(hit) + 4.5;
                if (which == "L") r.X0 = Math.Min(FromX(px), r.X1 - 10);
                else if (which == "R") r.X1 = Math.Max(FromX(px), r.X0 + 10);
                else if (which == "T") r.Top = Math.Max(FromY(py), r.Bottom + 6);
                else r.Bottom = Math.Min(FromY(py), r.Top - 6);
                // column edges outside the box go (with their columns' roles)
                for (int i = r.Dividers.Count - 1; i >= 0; i--) if (r.Dividers[i] <= r.X0 || r.Dividers[i] >= r.X1) RemoveDividerAt(r, i);
                Changed();
            };
            return hit;
        }

        Control RoleChip(PdfRegion r, int col, double y0)
        {
            var fields = r.Out ? PdfLayout.OutFields : PdfLayout.InFields;
            int role = r.RoleOf(col);
            double lo = PX(col == 0 ? r.X0 : r.Dividers[col - 1]), hi = PX(col == r.Dividers.Count ? r.X1 : r.Dividers[col]);
            var c = KindColor(r);
            var btn = new Button
            {
                Content = new TextBlock { Text = role >= 0 ? fields[role] : "skip", FontSize = 11.5, FontWeight = role >= 0 ? FontWeight.SemiBold : FontWeight.Normal, TextTrimming = TextTrimming.CharacterEllipsis },
                Padding = new Thickness(6, 2), MinHeight = 0, Height = 22,
                MaxWidth = Math.Max(30, hi - lo - 2),
                Background = role >= 0 ? new SolidColorBrush(c) : Ui.Raised,
                Foreground = role >= 0 ? Ui.Bg : Ui.Dim,
                BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(4)
            };
            btn.Classes.Add("addon-rolechip");
            ToolTip.SetTip(btn, "What this column holds");
            var menu = new MenuFlyout();
            for (int f = -1; f < fields.Length; f++)
            {
                int ff = f;
                var mi = new MenuItem { Header = (f == role ? "✓  " : "    ") + (f < 0 ? "Not imported" : fields[f]) };
                mi.Click += (s, e) => SetRole(r, col, ff);
                menu.Items.Add(mi);
            }
            btn.Flyout = menu;
            btn.Click += (s, e) => Select(r, false);
            btn.Measure(Size.Infinity);
            double bw = Math.Min(btn.DesiredSize.Width, Math.Max(30, hi - lo - 2));
            Canvas.SetLeft(btn, (lo + hi) / 2 - bw / 2);
            Canvas.SetTop(btn, y0 - 26);
            return btn;
        }

        // ------------------------------------------------------------ boxes: select, move, add a column edge, draw a new one

        void WireBox(Border box, PdfRegion r)
        {
            Point start = default; bool down = false, moved = false;
            box.PointerPressed += (s, e) =>
            {
                var pt = e.GetCurrentPoint(_over);
                e.Handled = true;
                if (!pt.Properties.IsLeftButtonPressed) { Select(r, true); return; }
                if (e.ClickCount == 2) { AddDivider(r, FromX(pt.Position.X)); return; }
                if (_sel != r) Select(r, true);
                start = pt.Position; down = true; moved = false; e.Pointer.Capture(box);
            };
            box.PointerMoved += (s, e) =>
            {
                if (!down) return;
                var p = e.GetPosition(_over);
                if (!moved && Math.Abs(p.X - start.X) + Math.Abs(p.Y - start.Y) < 5) return;
                moved = true;
                Canvas.SetLeft(box, PX(r.X0) + p.X - start.X); Canvas.SetTop(box, PY(r.Top) + p.Y - start.Y);
            };
            box.PointerReleased += (s, e) =>
            {
                if (!down) return;
                down = false; e.Pointer.Capture(null);
                if (!moved) return;
                var p = e.GetPosition(_over);
                double dx = (p.X - start.X) / _s, dy = -(p.Y - start.Y) / _s;
                r.X0 += dx; r.X1 += dx; r.Top += dy; r.Bottom += dy;
                for (int i = 0; i < r.Dividers.Count; i++) r.Dividers[i] += dx;
                Changed();
            };
        }

        void WireDrawing()
        {
            Point start = default; bool down = false;
            Border ghost = null;
            _over.PointerPressed += (s, e) =>
            {
                var pt = e.GetCurrentPoint(_over);
                if (!pt.Properties.IsLeftButtonPressed) return;
                start = pt.Position; down = true; e.Pointer.Capture(_over);
                ghost = new Border { BorderBrush = Ui.Lavender, BorderThickness = new Thickness(1.5), Background = new SolidColorBrush(Color.FromArgb(24, 185, 185, 242)), IsHitTestVisible = false };
                Canvas.SetLeft(ghost, start.X); Canvas.SetTop(ghost, start.Y);
                _over.Children.Add(ghost);
            };
            _over.PointerMoved += (s, e) =>
            {
                if (!down || ghost == null) return;
                var p = e.GetPosition(_over);
                Canvas.SetLeft(ghost, Math.Min(p.X, start.X)); Canvas.SetTop(ghost, Math.Min(p.Y, start.Y));
                ghost.Width = Math.Abs(p.X - start.X); ghost.Height = Math.Abs(p.Y - start.Y);
            };
            _over.PointerReleased += (s, e) =>
            {
                if (!down) return;
                down = false; e.Pointer.Capture(null);
                if (ghost != null) _over.Children.Remove(ghost);
                ghost = null;
                var p = e.GetPosition(_over);
                if (Math.Abs(p.X - start.X) < 24 || Math.Abs(p.Y - start.Y) < 16) { _sel = null; Refresh(); return; }
                var r = new PdfRegion
                {
                    Page = _page,
                    X0 = FromX(Math.Min(p.X, start.X)), X1 = FromX(Math.Max(p.X, start.X)),
                    Top = FromY(Math.Min(p.Y, start.Y)), Bottom = FromY(Math.Max(p.Y, start.Y)),
                    Out = Regions.Any(x => x.Page == _page && !x.Out)
                };
                PdfLayout.Suggest(_doc, r);
                Regions.Add(r);
                _sel = r;
                Refresh();
            };
        }

        void Select(PdfRegion r, bool redraw)
        {
            if (_sel == r) return;
            _sel = r;
            if (redraw) DrawOverlay();
            BuildSide();
        }

        // ------------------------------------------------------------ edits

        void Changed() { DrawOverlay(); BuildSide(); }

        void AddDivider(PdfRegion r, double x)
        {
            if (x <= r.X0 + 2 || x >= r.X1 - 2 || r.Dividers.Any(d => Math.Abs(d - x) < 2)) return;
            int col = r.ColumnAt(x);
            while (r.Roles.Count < r.Columns) r.Roles.Add(-1);
            r.Dividers.Add(x); r.Dividers.Sort();
            r.Roles.Insert(col + 1, -1);   // the new right half starts unassigned; the left half keeps the role
            Changed();
        }

        void RemoveDivider(PdfRegion r, int i) { RemoveDividerAt(r, i); Changed(); }

        static void RemoveDividerAt(PdfRegion r, int i)
        {
            while (r.Roles.Count < r.Columns) r.Roles.Add(-1);
            // the two columns become one, keeping whichever role they had (the left one when both had)
            if (r.Roles[i] < 0) r.Roles[i] = r.Roles[i + 1];
            r.Roles.RemoveAt(i + 1);
            r.Dividers.RemoveAt(i);
        }

        void SetRole(PdfRegion r, int col, int field)
        {
            while (r.Roles.Count < r.Columns) r.Roles.Add(-1);
            if (field >= 0) for (int c = 0; c < r.Roles.Count; c++) if (r.Roles[c] == field && c != col) r.Roles[c] = -1;   // one column per field
            r.Roles[col] = field;
            Changed();
        }

        void SetKind(PdfRegion r, bool isOut)
        {
            if (r.Out == isOut) return;
            r.Out = isOut;
            PdfLayout.GuessRoles(_doc, r);   // the fields differ: guess again for the other list
            Changed();
        }

        void RemoveTable(PdfRegion r)
        {
            Regions.Remove(r);
            _sel = Regions.FirstOrDefault(x => x.Page == _page);
            Refresh();
        }

        /// <summary>Copies this table's columns and roles to the tables of the same list on the other pages (where they overlap it), keeping each one's height.</summary>
        void CopyToPages(PdfRegion r)
        {
            int n = 0;
            for (int p = 1; p <= _doc.Pages.Count; p++)
            {
                if (p == r.Page) continue;
                var mine = Regions.Where(x => x.Page == p && x.Out == r.Out && x.X0 < r.X1 && r.X0 < x.X1).ToList();
                if (mine.Count == 0 && PdfLayout.Tokens(_doc, p).Any(t => t.Mid >= r.X0 && t.Mid <= r.X1))
                {
                    // no table there yet: the same box, as high as the page's text
                    var toks = PdfLayout.Tokens(_doc, p).Where(t => t.Mid >= r.X0 && t.Mid <= r.X1).ToList();
                    var nr = r.Clone(); nr.Page = p; nr.Top = toks.Max(t => t.Y + t.Size) + 3; nr.Bottom = toks.Min(t => t.Y) - 4; nr.HeaderLines = 0;
                    Regions.Add(nr); n++;
                    continue;
                }
                foreach (var x in mine)
                {
                    x.X0 = r.X0; x.X1 = r.X1;
                    x.Dividers = new List<double>(r.Dividers); x.Roles = new List<int>(r.Roles);
                    n++;
                }
            }
            Refresh();
            ShowNote(n == 0 ? "No other page has text under this table." : "Columns copied to " + n + " table(s) on the other pages.");
        }

        TextBlock _note;
        void ShowNote(string t) { if (_note != null) _note.Text = t; }

        // ------------------------------------------------------------ side panel

        void BuildSide()
        {
            _pages.Children.Clear();
            for (int p = 1; p <= _doc.Pages.Count; p++)
            {
                int pp = p;
                var regs = Regions.Where(r => r.Page == p).ToList();
                var what = regs.Count == 0 ? "nothing marked" : string.Join(", ", regs.Select(r => r.Out ? "outputs" : "inputs"));
                var b = Ui.Key("Page " + p + "  ·  " + what, () => GoPage(pp));
                b.HorizontalAlignment = HorizontalAlignment.Stretch;
                b.HorizontalContentAlignment = HorizontalAlignment.Left;
                if (p == _page) b.Classes.Add("lav");
                _pages.Children.Add(b);
            }

            _tablePane.Children.Clear();
            _note = new TextBlock { Foreground = Ui.Dim, FontSize = 12, TextWrapping = TextWrapping.Wrap };
            var r0 = _sel != null && _sel.Page == _page ? _sel : null;
            if (r0 == null)
            {
                _tablePane.Children.Add(new TextBlock
                {
                    Text = Regions.Any(x => x.Page == _page) ? "Click a table on the page to change it." : "No table on this page. Drag a box around one on the page to read it, or leave the page out.",
                    Foreground = Ui.Dim, FontSize = 12.5, TextWrapping = TextWrapping.Wrap
                });
                return;
            }
            var r = r0;
            var inB = Ui.Toggle("Input list"); var outB = Ui.Toggle("Output list");
            inB.IsChecked = !r.Out; outB.IsChecked = r.Out;
            inB.Click += (s, e) => SetKind(r, false); outB.Click += (s, e) => SetKind(r, true);
            _tablePane.Children.Add(Ui.Row(6, inB, outB));

            var lines = PdfLayout.LinesIn(_doc, r);
            var hdrText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Ink, FontSize = 12.5, TextWrapping = TextWrapping.Wrap,
                Text = r.HeaderLines == 0 ? "Every line is read" : "Top " + r.HeaderLines + " line" + (r.HeaderLines == 1 ? "" : "s") + " skipped (shaded)" };
            var hdrRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8 };
            var hm = Ui.Key("−", () => { r.HeaderLines = Math.Max(0, r.HeaderLines - 1); Changed(); }, "Read one more line at the top", "iconbtn");
            var hp = Ui.Key("+", () => { r.HeaderLines = Math.Min(lines.Count, r.HeaderLines + 1); Changed(); }, "Skip one more line at the top (titles, the header)", "iconbtn");
            Grid.SetColumn(hdrText, 1); Grid.SetColumn(hp, 2);
            hdrRow.Children.Add(hm); hdrRow.Children.Add(hdrText); hdrRow.Children.Add(hp);
            _tablePane.Children.Add(hdrRow);

            var again = Ui.Key("Guess columns again", () => { PdfLayout.Suggest(_doc, r); Changed(); }, "Find the column edges and labels again for this box");
            var copy = Ui.Key("Same columns on other pages", () => CopyToPages(r), "Use these column edges and labels for this list on every other page");
            var del = Ui.Key("Remove table", () => RemoveTable(r), "Leave this table out (Delete)", "danger");
            _tablePane.Children.Add(Ui.Col(6, again, copy, del));
            foreach (var b in new[] { again, copy, del }) b.HorizontalAlignment = HorizontalAlignment.Stretch;
            _tablePane.Children.Add(_note);

            // what the first rows read as
            var fields = r.Out ? PdfLayout.OutFields : PdfLayout.InFields;
            var rows = PdfLayout.Cells(_doc, r).Skip(r.HeaderLines).Take(8).ToList();
            var prev = new StackPanel { Spacing = 3 };
            var used = Enumerable.Range(0, fields.Length).Where(f => r.Roles.Contains(f)).ToList();
            prev.Children.Add(new TextBlock { Text = used.Count == 0 ? "No column marked yet" : string.Join("  ·  ", used.Select(f => fields[f])), Foreground = KindBrush(r), FontSize = 12, FontWeight = FontWeight.SemiBold });
            foreach (var row in rows)
            {
                var vals = used.Select(f => string.Join(" ", Enumerable.Range(0, r.Columns).Where(c => r.RoleOf(c) == f && c < row.Length).Select(c => row[c]).Where(v => v.Length > 0))).ToList();
                prev.Children.Add(new TextBlock { Text = string.Join("  ·  ", vals.Select(v => v.Length == 0 ? "–" : v)), Foreground = Ui.Ink, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis });
            }
            _tablePane.Children.Add(Section("Reads as", prev));
        }
    }
}
