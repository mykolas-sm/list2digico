using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.LogicalTree;

namespace List2DiGiCo.App
{
    /// <summary>Screen readers (and UI tests) read a button's name from its content; for buttons whose content is a panel
    /// (nav rail, start tiles, icon-only keys) that is the type name ("Avalonia.Controls.StackPanel"). This names them after
    /// their visible label, or their tooltip when they only show an icon. A name set on purpose is never replaced.</summary>
    static class A11yNames
    {
        static bool _hooked;

        public static void Hook()
        {
            if (_hooked) return;   // class handlers are global: register once
            _hooked = true;
            Button.ContentProperty.Changed.AddClassHandler<Button>((b, e) => Name(b));
            ToolTip.TipProperty.Changed.AddClassHandler<Button>((b, e) => Name(b));
        }

        static void Name(Button b)
        {
            if (b.Content is string) return;   // the peer already uses it
            var current = AutomationProperties.GetName(b);
            if (!string.IsNullOrEmpty(current) && !b.Classes.Contains("addon-a11y")) return;
            string name = null;
            if (b.Content is ILogical content)
            {
                // the first real word in the content (icon glyphs live in TextBlocks with the "icon" class)
                var texts = (content is TextBlock tb0 ? new[] { tb0 } : Enumerable.Empty<TextBlock>())
                    .Concat(content.GetLogicalDescendants().OfType<TextBlock>())
                    .Where(t => !t.Classes.Contains("icon") && !string.IsNullOrWhiteSpace(t.Text) && t.Text.Trim().Length > 1);
                name = texts.Select(t => t.Text.Trim()).FirstOrDefault();
            }
            if (name == null && ToolTip.GetTip(b) is string tip && tip.Length > 0)
            {
                int dot = tip.IndexOfAny(new[] { '.', ':', '(' });
                name = (dot > 0 ? tip.Substring(0, dot) : tip).Trim();
            }
            if (string.IsNullOrEmpty(name)) return;
            AutomationProperties.SetName(b, name);
            b.Classes.Set("addon-a11y", true);   // ours: may be refreshed when the content or tip changes
        }
    }
}
