using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace List2DiGiCo.App
{
    /// <summary>macOS: the window's File / Edit / View / Tools / Help menus mirrored into the system menu bar.
    /// Each entry clicks the in-window item, so both menus run the same code. Quit, Hide and About-the-app come from the app menu macOS adds.</summary>
    static class MacMenu
    {
        /// <summary>A shortcut may reach both the menu bar and the window's key handler: whichever comes second within this window is dropped.</summary>
        static DateTime _lastMenu, _lastKey;
        const double SameKeyMs = 300;

        public static bool MenuJustRan { get { return (DateTime.UtcNow - _lastMenu).TotalMilliseconds < SameKeyMs; } }
        public static void KeyRan() { _lastKey = DateTime.UtcNow; }

        public static NativeMenu From(Menu menu)
        {
            var bar = new NativeMenu();
            foreach (var top in menu.Items.OfType<MenuItem>())
            {
                var sub = new NativeMenu();
                foreach (var o in top.Items)
                {
                    if (o is Separator) { if (sub.Items.Count > 0) sub.Items.Add(new NativeMenuItemSeparator()); continue; }
                    var mi = o as MenuItem;
                    if (mi == null || Plain(mi.Header) == "Exit") continue;   // the app menu has Quit (Cmd+Q)
                    var ni = new NativeMenuItem { Header = Plain(mi.Header), Gesture = mi.InputGesture };
                    var src = mi;
                    ni.Click += (s, e) =>
                    {
                        if ((DateTime.UtcNow - _lastKey).TotalMilliseconds < SameKeyMs) return;
                        _lastMenu = DateTime.UtcNow;
                        src.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    };
                    sub.Items.Add(ni);
                }
                while (sub.Items.Count > 0 && sub.Items[sub.Items.Count - 1] is NativeMenuItemSeparator) sub.Items.RemoveAt(sub.Items.Count - 1);
                bar.Items.Add(new NativeMenuItem { Header = Plain(top.Header), Menu = sub });
            }
            return bar;
        }

        static string Plain(object header) { return (header as string ?? "").Replace("_", ""); }
    }
}
