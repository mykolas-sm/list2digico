using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Shapes;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;

namespace List2DiGiCo.App
{
    /// <summary>Line icons drawn on a 24 x 24 grid, the same on every system (no icon font needed).
    /// The stroke follows the text colour of the key they sit in, so hover and selected states recolour them.</summary>
    static class LineIcons
    {
        public const string Inputs = "inputs", Outputs = "outputs", Mixes = "mixes", Groups = "groups", Matrix = "matrix",
            Patch = "patch", Build = "build", Structure = "structure", Home = "home", Trash = "trash";

        static readonly Dictionary<string, string[]> Paths = new Dictionary<string, string[]>
        {
            // microphone
            { Inputs, new[] { "M9.5,5 A2.5,2.5 0 0 1 14.5,5 V11 A2.5,2.5 0 0 1 9.5,11 Z", "M6.5,10.5 A5.5,5.5 0 0 0 17.5,10.5", "M12,16 V20 M8.5,20 H15.5" } },
            // loudspeaker cabinet
            { Outputs, new[] { "M6.5,3 H17.5 V21 H6.5 Z", "M15.5,14.5 A3.5,3.5 0 1 1 8.5,14.5 A3.5,3.5 0 1 1 15.5,14.5 Z", "M13,7.5 A1,1 0 1 1 11,7.5 A1,1 0 1 1 13,7.5 Z" } },
            // three faders
            { Mixes, new[] { "M6,4 V20 M12,4 V20 M18,4 V20", "M4,15 H8 M10,8 H14 M16,12 H20" } },
            // three sources summed onto one bus
            { Groups, new[] { "M4,6 H8 L12,12 M4,12 H12 M4,18 H8 L12,12", "M12,12 H20", "M17,9 L20,12 L17,15" } },
            // crosspoint grid
            { Matrix, new[] { "M4,4 H20 V20 H4 Z", "M4,9.33 H20 M4,14.67 H20 M9.33,4 V20 M14.67,4 V20" } },
            // two sockets and a cable
            { Patch, new[] { "M7.5,6.5 A2.5,2.5 0 1 1 2.5,6.5 A2.5,2.5 0 1 1 7.5,6.5 Z", "M21.5,17.5 A2.5,2.5 0 1 1 16.5,17.5 A2.5,2.5 0 1 1 21.5,17.5 Z", "M7.5,6.5 C14,6.5 10,17.5 16.5,17.5" } },
            // file with a down arrow: write the showfile
            { Build, new[] { "M6,3 H14 L19,8 V21 H6 Z", "M14,3 V8 H19", "M12,11 V17 M9,14 L12,17 L15,14" } },
            { Home, new[] { "M3.5,11.5 L12,4 L20.5,11.5", "M6,9.5 V20 H18 V9.5", "M10,20 V14.5 H14 V20" } },
            { Trash, new[] { "M4,7 H20", "M9,7 V4.5 H15 V7", "M6,7 L7,20 H17 L18,7", "M10,11 V16 M14,11 V16" } },
            { Structure, new[] { GearPath(), "M15,12 A3,3 0 1 1 9,12 A3,3 0 1 1 15,12 Z" } },
        };

        static string GearPath()
        {
            const int n = 8;
            double c = 12, ro = 9.5, ri = 7.3, p = 2 * Math.PI / n;
            var pts = new List<string>();
            for (int i = 0; i < n; i++)
                foreach (var t in new[] { new[] { -0.32, ri }, new[] { -0.17, ro }, new[] { 0.17, ro }, new[] { 0.32, ri } })
                {
                    double a = (i + t[0]) * p;
                    pts.Add(string.Format(CultureInfo.InvariantCulture, "{0:0.##},{1:0.##}", c + t[1] * Math.Cos(a), c + t[1] * Math.Sin(a)));
                }
            return "M" + string.Join(" L", pts) + " Z";
        }

        /// <summary>The icon <paramref name="name"/> at <paramref name="size"/> px. Unknown names give an empty box of that size.</summary>
        public static Control Get(string name, double size = 20, double stroke = 1.7)
        {
            var canvas = new Canvas { Width = 24, Height = 24 };
            string[] paths;
            if (name != null && Paths.TryGetValue(name, out paths))
                foreach (var d in paths)
                {
                    var p = new Path { Data = Geometry.Parse(d), StrokeThickness = stroke, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round };
                    // the nearest presenter is the key's: its Foreground changes with hover / selected
                    p.Bind(Shape.StrokeProperty, new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(ContentPresenter) } });
                    canvas.Children.Add(p);
                }
            return new Viewbox { Width = size, Height = size, Child = canvas, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }
    }
}
