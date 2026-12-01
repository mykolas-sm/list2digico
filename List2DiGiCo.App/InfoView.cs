using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace List2DiGiCo.App
{
    /// <summary>Info strip at the bottom of the window (like Ableton Live's Info View): what the thing under the pointer is, what it does,
    /// and how to use it. Text comes from the control's tooltip, the grid column it is in, or its kind. While it is on, tooltips stay off.</summary>
    public class InfoView : Border
    {
        readonly TextBlock _title = new TextBlock { FontWeight = FontWeight.SemiBold, FontSize = 13.5, Foreground = Ui.Ink, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock _how = new TextBlock { FontSize = 12, Foreground = Ui.Cyan, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Right };
        readonly TextBlock _text = new TextBlock { FontSize = 12.5, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis, LineHeight = 18 };
        const string Idle = "Point at any button, field, column or fader to read what it is, what it does to the showfile and how to use it.";
        Window _win;
        Control _over;

        /// <summary>Grid columns, by header: what the column holds and how it ends up on the console.</summary>
        static readonly Dictionary<string, string> Columns = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Ch", "Channel number on the console. The colour is the channel's role (instrument family). Drag rows to reorder; numbers follow the order." },
            { "Name", "The name on the console's scribble strip. The desk shows about 8 to 12 characters, so keep it short. Click to edit." },
            { "Signal", "Channel or mix name, the same as on the Inputs / Outputs page. Click to edit." },
            { "Input", "The socket this channel is patched to (port:socket, e.g. 1:Mic 12). Only ports in use in Audio I/O are offered. Click to pick." },
            { "Socket", "The socket this line is patched to (port:socket). Only ports in use in Audio I/O are offered. Click to pick, or let the auto patch fill it." },
            { "ST", "Stereo: this line and the next socket become one stereo channel or mix (L / R). Names follow the L / R scheme." },
            { "Mic", "Microphone or DI from the list. A mic in the database sets the socket's analog gain and 48V. Click to choose another." },
            { "48V", "Phantom power on the channel's socket. Lit = on. The mic preset sets it; click to switch." },
            { "Gain dB", "Analog head-amp gain on the socket, -20 to +60 dB. Type a value; the mic preset fills it in." },
            { "HPF Hz", "High-pass filter: 20 to 1000 Hz, or off. Written to the channel's HPF on the console." },
            { "EQ", "The channel's HPF and EQ curve. Click to open the channel strip and edit it." },
            { "Role", "Instrument family: sets the colour, which group the channel goes to and how the monitor mix rules treat it." },
            { "Notes", "Free text for you and the stage crew: printed on the patch sheet, not sent to the console." },
            { "Aux", "Aux bus number on the console. A stereo mix uses two busses." },
            { "Width", "Mono or stereo mix. Stereo takes two aux busses and two output sockets (L / R)." },
            { "Stagebox outs", "The output numbers from the band's list (e.g. 5, 6). The auto patch uses them to pick the output sockets." },
            { "Output sockets", "The sockets this mix is patched to. Click to choose; a stereo mix takes two." },
            { "Mix type", "What the mix feeds (in-ears, wedge, side fill…), read from the list." },
        };

        public InfoView()
        {
            MinHeight = 58;
            Background = Ui.Panel;
            BorderBrush = Ui.Line;
            BorderThickness = new Thickness(0, 1, 0, 0);
            Padding = new Thickness(18, 8, 18, 9);
            IsHitTestVisible = false;
            var dot = new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), Background = Ui.Cyan, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            var head = new DockPanel { LastChildFill = true };
            _how.Margin = new Thickness(16, 0, 0, 0);
            DockPanel.SetDock(dot, Dock.Left); DockPanel.SetDock(_how, Dock.Right);
            head.Children.Add(dot); head.Children.Add(_how); head.Children.Add(_title);
            _text.Margin = new Thickness(16, 3, 0, 0);
            Child = new StackPanel { Children = { head, _text } };
            Show(null);
        }

        /// <summary>Starts following the pointer in a window. Safe to call again; Detach undoes it.</summary>
        public void Attach(Window w)
        {
            Detach();
            _win = w;
            w.AddHandler(InputElement.PointerMovedEvent, Moved, RoutingStrategies.Tunnel, true);
            w.PointerExited += Left;
            ToolTip.SetServiceEnabled(w, false);
        }

        public void Detach()
        {
            if (_win == null) return;
            _win.RemoveHandler(InputElement.PointerMovedEvent, Moved);
            _win.PointerExited -= Left;
            ToolTip.SetServiceEnabled(_win, true);
            _win = null;
            Show(null);
        }

        void Left(object sender, PointerEventArgs e) { _over = null; Show(null); }

        void Moved(object sender, PointerEventArgs e)
        {
            var c = Find(e.Source as Visual);
            if (c == _over) return;
            _over = c;
            Show(c);
        }

        /// <summary>The nearest control under the pointer that has something to say: a tooltip, a grid cell or header, or an input control.</summary>
        static Control Find(Visual v)
        {
            for (; v != null; v = v.GetVisualParent())
            {
                var c = v as Control;
                if (c == null || !c.IsEffectivelyVisible) continue;
                if (ToolTip.GetTip(c) != null) return c;
                if (c is DataGridCell || c is DataGridColumnHeader) return ColumnOf(c) != null ? c : null;
                if (c is Button || c is MenuItem || c is ComboBox || c is TextBox || c is NumericUpDown || c is ToggleButton || c is Slider) return Caption(c).Length > 0 ? c : null;
                if (c is Window || c is PopupRoot) return null;
            }
            return null;
        }

        static readonly PropertyInfo CellColumn = typeof(DataGridCell).GetProperty("OwningColumn", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly PropertyInfo HeaderColumn = typeof(DataGridColumnHeader).GetProperty("OwningColumn", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        /// <summary>The header text of the grid column a cell or header belongs to; null when unknown.</summary>
        static string ColumnOf(Control c)
        {
            try
            {
                var p = c is DataGridCell ? CellColumn : HeaderColumn;
                var col = p == null ? null : p.GetValue(c) as DataGridColumn;
                if (col == null) return null;
                var h = col.Header as string ?? (col.Header is TextBlock ? ((TextBlock)col.Header).Text : null);
                h = (h ?? "").Trim();
                return h.Length > 0 ? h : null;
            }
            catch (Exception) { return null; }   // the grid's internals changed: no column help
        }

        void Show(Control c)
        {
            if (c == null) { _title.Text = "Info"; _title.Foreground = Ui.Dim; _text.Text = Idle; _how.Text = "View › Info view hides this strip"; return; }
            string title, text, how;
            var col = c is DataGridCell || c is DataGridColumnHeader ? ColumnOf(c) : null;
            if (col != null)
            {
                string help;
                title = Clean(col) + (c is DataGridColumnHeader ? " column" : "");
                text = TipText(ToolTip.GetTip(c));
                if (Columns.TryGetValue(Clean(col), out help)) text = text.Length > 0 && !help.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? text + ". " + help : help;
                how = c is DataGridColumnHeader ? "Click: sort by this column" : "Click: select the row · Shift / Ctrl+click: more rows · Delete: remove selected";
            }
            else
            {
                title = Caption(c); text = TipText(ToolTip.GetTip(c)); how = How(c);
                if (title.Length == 0) { title = text; text = ""; }
                if (string.Equals(title, text, StringComparison.OrdinalIgnoreCase)) text = "";
                if (text.Length == 0) text = Kind(c);
            }
            _title.Foreground = Ui.Ink;
            _title.Text = title;
            _text.Text = text;
            _how.Text = how;
        }

        /// <summary>How to use the control, by its kind.</summary>
        static string How(Control c)
        {
            if (c is TextBox) return "Click and type · Enter or Tab: confirm · Esc: undo";
            if (c is ComboBox) return "Click: open the list · type a letter to jump";
            if (c is NumericUpDown) return "Type a value · arrows or ↑ ↓: step";
            if (c is ToggleButton) { var t = (ToggleButton)c; return "Click: switch " + (t.IsChecked == true ? "off" : "on") + " · now " + (t.IsChecked == true ? "on" : "off"); }
            if (c is MenuItem) return "Click: run";
            if (c is Button) return ((Button)c).IsEnabled ? "Click: run" : "Not available right now";
            if (c is Slider || c is SendFader) return "Drag · Shift+drag: fine · ↑ ↓: step";
            for (var v = c.GetVisualParent(); v != null; v = v.GetVisualParent())
            {
                if (v is DataGridCell) return "Click: edit or choose";
                if (v is Window) break;
            }
            return "";
        }

        /// <summary>A description for a control without a tooltip.</summary>
        static string Kind(Control c)
        {
            var tb = c as TextBox;
            if (tb != null) return "A text field" + (string.IsNullOrWhiteSpace(tb.Watermark) ? "." : " for " + Clean(tb.Watermark).ToLowerInvariant() + ".") + (string.IsNullOrEmpty(tb.Text) ? " Empty now." : " Now: " + Clean(tb.Text));
            var cb = c as ComboBox;
            if (cb != null) return "A list to choose from" + (cb.SelectedItem != null ? ". Now: " + Clean(cb.SelectedItem.ToString()) : ".") + (cb.ItemCount > 0 ? "  (" + cb.ItemCount + " choices)" : "");
            if (c is ToggleButton) return "A switch. It is " + (((ToggleButton)c).IsChecked == true ? "on." : "off.");
            return "";
        }

        /// <summary>What the control is called: its automation name, menu header, text, watermark or caption.</summary>
        static string Caption(Control c)
        {
            var n = AutomationProperties.GetName(c);
            if (!string.IsNullOrWhiteSpace(n)) return n.Trim();
            var mi = c as MenuItem;
            if (mi != null) return Clean((mi.Header as string ?? "").Replace("_", ""));
            var tb = c as TextBox;
            if (tb != null) return Clean(tb.Watermark);
            var cb = c as ComboBox;
            if (cb != null) return Clean(cb.SelectedItem as string);
            var cc = c as ContentControl;
            if (cc != null && cc.Content is string) return Clean((string)cc.Content);
            var t = c.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.Text) && x.IsEffectivelyVisible);
            return t != null ? Clean(t.Text) : "";
        }

        static string TipText(object tip)
        {
            if (tip == null) return "";
            var s = tip as string;
            if (s != null) return Clean(s);
            var tb = tip as TextBlock;
            if (tb != null) return Clean(tb.Text);
            var v = tip as Visual;
            if (v != null) return Clean(string.Join("  ", v.GetVisualDescendants().OfType<TextBlock>().Select(x => x.Text).Where(x => !string.IsNullOrWhiteSpace(x))));
            return Clean(tip.ToString());
        }

        static string Clean(string s) { return (s ?? "").Replace("\r", " ").Replace("\n", "  ").Trim(); }
    }

    public partial class MainWindow
    {
        InfoView _info;

        /// <summary>Shows or hides the info strip; tooltips come back while it is hidden.</summary>
        void ShowInfo(bool on)
        {
            if (_info == null) return;
            _info.IsVisible = on;
            if (on) _info.Attach(this); else _info.Detach();
        }
    }
}
