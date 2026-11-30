using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Rider2Q3.Mac
{
    /// <summary>Minimal modal message box (Avalonia has none built in).</summary>
    public static class MessageDialog
    {
        public static Task Show(Window owner, string title, string text)
        {
            var ok = new Button { Content = "OK", HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 80, IsDefault = true, IsCancel = true };
            var w = new Window
            {
                Title = title, SizeToContent = SizeToContent.WidthAndHeight, CanResize = false, MaxWidth = 520,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
                Content = new StackPanel
                {
                    Margin = new Thickness(18), Spacing = 14,
                    Children = { new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 480 }, ok }
                }
            };
            ok.Click += (s, e) => w.Close();
            return w.ShowDialog(owner);
        }
    }
}
