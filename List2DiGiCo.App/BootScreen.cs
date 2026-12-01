using System;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace List2DiGiCo.App
{
    /// <summary>Borderless boot screen shown while the main window is built: logo, app name, version.</summary>
    public class BootScreen : Window
    {
        /// <summary>Version as set in the csproj (&lt;Version&gt;), e.g. "1.1.10".</summary>
        public static string AppVersion
        {
            get
            {
                var asm = typeof(BootScreen).Assembly;
                var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
                if (!string.IsNullOrEmpty(info)) { int plus = info.IndexOf('+'); return plus > 0 ? info.Substring(0, plus) : info; }
                var v = asm.GetName().Version;
                return v == null ? "?" : v.Major + "." + v.Minor + "." + v.Build;
            }
        }

        readonly TextBlock _status;

        public BootScreen()
        {
            Title = "List2DiGiCo";
            Width = 460; Height = 340;
            CanResize = false;
            SystemDecorations = SystemDecorations.None;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = true;
            Background = Brushes.Transparent;
            TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };

            var logo = Ui.Logo("logo-full.png", 132);
            var name = new TextBlock { Text = "List2DiGiCo", FontFamily = Ui.Tight, FontSize = 34, FontWeight = FontWeight.Bold, Foreground = Ui.Ink, HorizontalAlignment = HorizontalAlignment.Center };
            var tag = new TextBlock { Text = "Input / output lists to Quantum showfiles", FontSize = 13.5, Foreground = Ui.Dim, HorizontalAlignment = HorizontalAlignment.Center };
            var ver = new TextBlock { Text = "V" + AppVersion, FontSize = 12, Foreground = Ui.Lavender, HorizontalAlignment = HorizontalAlignment.Center };
            _status = new TextBlock { Text = "Starting…", FontSize = 12, Foreground = Ui.Dim, HorizontalAlignment = HorizontalAlignment.Center };
            var bar = new ProgressBar { IsIndeterminate = true, Width = 180, Height = 3, MinHeight = 3, Foreground = Ui.Lavender, Background = Ui.Raised, HorizontalAlignment = HorizontalAlignment.Center };

            var col = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            if (logo != null) { logo.HorizontalAlignment = HorizontalAlignment.Center; logo.Margin = new Thickness(0, 0, 0, 10); col.Children.Add(logo); }
            col.Children.Add(name);
            col.Children.Add(tag);
            col.Children.Add(new Border { Height = 14 });
            col.Children.Add(bar);
            col.Children.Add(_status);
            col.Children.Add(ver);

            Content = new Border
            {
                CornerRadius = new CornerRadius(18),
                BorderBrush = Ui.Line, BorderThickness = new Thickness(1),
                Background = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                    GradientStops = { new GradientStop(Color.Parse("#1F2334"), 0), new GradientStop(Color.Parse("#0E1017"), 1) }
                },
                Child = col
            };
        }

        public void SetStatus(string text) { if (!string.IsNullOrEmpty(text)) _status.Text = text; }
    }
}
