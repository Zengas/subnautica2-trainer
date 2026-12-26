using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

[assembly: AssemblyTitle(SN2Trainer.Program.Name)]
[assembly: AssemblyVersion("1.0.0.0")]

namespace SN2Trainer
{
    class Row
    {
        public Opt Opt; public string Keys, Name, Tip; public int Vk; public bool Ctrl;
        public ToggleButton Switch; public TextBlock Label, KeyText; public bool Down;
        public Row(Opt o, string keys, int vk, bool ctrl, string name, string tip) { Opt = o; Keys = keys; Vk = vk; Ctrl = ctrl; Name = name; Tip = tip; }
    }

    static class Program
    {
        public const string Name = "Subnautica 2 trainer (Steam version)";
        // The version this trainer was made for and tested on, as the game's main menu shows it.
        const string GameVersion = "0.2.0.2-142521";

        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

        static readonly object[] List = {
            "Player",
            new Row(Opt.Health, "Num 1", 0x61, false, "Unlimited health", "Your health is refilled and nothing can hurt you."),
            new Row(Opt.Food, "Num 2", 0x62, false, "Unlimited food", "Your food stays full."),
            new Row(Opt.Water, "Num 3", 0x63, false, "Unlimited water", "Your water stays full."),
            new Row(Opt.Oxygen, "Num 4", 0x64, false, "Unlimited oxygen", "Your oxygen stays full."),
            new Row(Opt.Radiation, "Num 5", 0x65, false, "No radiation", "Radiation does not build up or harm you."),
            new Row(Opt.Temperature, "Num 6", 0x66, false, "Stable body temperature", "Heat and cold do not harm you."),
            new Row(Opt.ToolEnergy, "Num 7", 0x67, false, "Unlimited tool energy", "Tools do not use battery."),
            new Row(Opt.FacilityPower, "Num 8", 0x68, false, "Unlimited facility power", "Base machines work without power."),
            new Row(Opt.InstantCraft, "Num 9", 0x69, false, "Instant crafting", "Switch on before you start crafting."),
            new Row(Opt.InstantBuild, "Num 0", 0x60, false, "Instant building", "Base pieces finish at once."),
            new Row(Opt.FreeCraft, "Num .", 0x6E, false, "Easy crafting and building", "Craft and build without the materials."),
            new Row(Opt.InstantScan, "Ctrl+Num 1", 0x61, true, "Instant scan", "Scans finish at once."),
            "Inventory",
            new Row(Opt.Inventory, "Ctrl+Num 2", 0x62, true, "Unlimited inventory (100 slots)", "Get back to your normal number of items before switching this off."),
            "Game",
            new Row(Opt.Blueprints, "Ctrl+Num 3", 0x63, true, "Unlock all blueprints", "Switch it off before you save and quit. If you forget, open the trainer next time and it is cleared."),
            new Row(Opt.Databank, "Ctrl+Num 4", 0x64, true, "Unlock all databank entries", "Only while it is on. Shows when you reopen the databank."),
            new Row(Opt.FreezeTime, "Ctrl+Num 5", 0x65, true, "Freeze daytime at hour", "Stops the day at the hour you pick. Switch it off before you save and quit, or open the trainer next time to clear it."),
            "Movement",
            new Row(Opt.Speed, "Ctrl+Num 6", 0x66, true, "Movement speed", "Walking and swimming.") };

        static Window w; static Engine engine; static readonly List<Row> rows = new List<Row>(); static bool homeDown; static DateTime noteUntil;
        static readonly Dictionary<string, Border> fills = new Dictionary<string, Border>(); static readonly Dictionary<string, TextBlock> nums = new Dictionary<string, TextBlock>();

        static T Get<T>(string n) where T : class { return w.FindName(n) as T; }
        static Brush Res(string n) { return (Brush)w.FindResource(n); }

        [STAThread]
        static void Main()
        {
            bool mine;
            using (new Mutex(true, "SN2Trainer.single", out mine))
            {
                if (!mine) { MessageBox.Show("The trainer is already open.", Name); return; }
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml")) w = (Window)XamlReader.Load(s);
                engine = new Engine();
                engine.Notice += t => w.Dispatcher.BeginInvoke(new Action(() => ShowNote(t)));
                Build();
                w.Title = Get<TextBlock>("Heading").Text = Name;
                Get<TextBlock>("VersionLine").Text = "For game version " + GameVersion;
                w.MaxHeight = SystemParameters.WorkArea.Height;
                Get<Grid>("Bar").MouseLeftButtonDown += (a, e) => { if (e.ButtonState == MouseButtonState.Pressed) w.DragMove(); };
                Get<Button>("Min").Click += (a, e) => w.WindowState = WindowState.Minimized;
                Get<Button>("Quit").Click += (a, e) => w.Close();
                var t1 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) }; t1.Tick += (a, e) => PollKeys(); t1.Start();
                var t2 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; t2.Tick += (a, e) => Refresh(); t2.Start();
                w.Closing += (a, e) => { t1.Stop(); t2.Stop(); w.Hide(); engine.Stop(); };
                engine.Start(); Refresh();
                new Application().Run(w);
            }
        }

        static void Build()
        {
            var panel = Get<StackPanel>("Rows"); bool firstHead = true;
            foreach (var item in List)
            {
                var head = item as string;
                if (head != null)
                {
                    panel.Children.Add(new TextBlock { Text = head, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Res("Ink"), Margin = new Thickness(0, firstHead ? 4 : 11, 0, 3) });
                    firstHead = false; continue;
                }
                var r = (Row)item; rows.Add(r);
                var g = new Grid { Height = 30, ToolTip = r.Tip, Background = Brushes.Transparent };
                foreach (var x in new[] { 104.0, 0, 190, 58 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = x == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(x) });
                r.KeyText = new TextBlock { Text = r.Keys, Foreground = Res("Soft"), VerticalAlignment = VerticalAlignment.Center };
                r.Label = new TextBlock { Text = r.Name, Foreground = Res("Ink"), VerticalAlignment = VerticalAlignment.Center };
                r.Switch = new ToggleButton { Style = (Style)w.FindResource("Switch"), HorizontalAlignment = HorizontalAlignment.Right };
                AutomationProperties.SetName(r.Switch, r.Name);
                Grid.SetColumn(r.Label, 1); Grid.SetColumn(r.Switch, 3);
                g.Children.Add(r.KeyText); g.Children.Add(r.Label); g.Children.Add(r.Switch);
                var row = r;
                r.Switch.Checked += (a, e) => engine.Want[(int)row.Opt] = true;
                r.Switch.Unchecked += (a, e) => engine.Want[(int)row.Opt] = false;
                g.MouseLeftButtonUp += (a, e) => { if (!(e.OriginalSource is Thumb)) Flip(row); };
                if (r.Opt == Opt.FreezeTime) AddSlider(g, 0, 23, 1, 12, v => { engine.Hour = (int)v; return ((int)v).ToString("00") + ":00"; });
                if (r.Opt == Opt.Speed) AddSlider(g, 0.1, 16, 0.1, 2, v => { engine.SpeedFactor = (float)Math.Round(v, 1); return Math.Round(v, 1).ToString("0.0") + "x"; });
                panel.Children.Add(g);
            }
            foreach (var b in new[] { new[] { "Health", "#F0705A" }, new[] { "Food", "#F2A33A" }, new[] { "Water", "#6DB8F2" } })
            {
                var d = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
                var n = new TextBlock { Foreground = Brushes.White, Text = "\u2013" }; DockPanel.SetDock(n, Dock.Right);
                d.Children.Add(n); d.Children.Add(new TextBlock { Text = b[0], Foreground = Brushes.White });
                var track = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromRgb(0x2D, 0x64, 0x76)), Margin = new Thickness(0, 0, 0, 13) };
                var fill = new Border { HorizontalAlignment = HorizontalAlignment.Left, Width = 0, CornerRadius = new CornerRadius(3), Background = (Brush)new BrushConverter().ConvertFromString(b[1]) };
                track.Child = fill; fills[b[0]] = fill; nums[b[0]] = n;
                Get<StackPanel>("Bars").Children.Add(d); Get<StackPanel>("Bars").Children.Add(track);
            }
        }
        static void AddSlider(Grid g, double min, double max, double step, double start, Func<double, string> set)
        {
            var d = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
            var t = new TextBlock { Width = 50, TextAlignment = TextAlignment.Right, Foreground = Res("Ink"), VerticalAlignment = VerticalAlignment.Center, Text = set(start) };
            var s = new Slider { Minimum = min, Maximum = max, SmallChange = step, LargeChange = step, TickFrequency = step, IsSnapToTickEnabled = true, Value = start, IsMoveToPointEnabled = true };
            AutomationProperties.SetName(s, min == 0 ? "Hour" : "Speed");
            s.ValueChanged += (a, e) => t.Text = set(e.NewValue);
            d.MouseLeftButtonUp += (a, e) => e.Handled = true;
            DockPanel.SetDock(t, Dock.Right); d.Children.Add(t); d.Children.Add(s); Grid.SetColumn(d, 2); g.Children.Add(d);
        }
        static void Flip(Row r) { if (engine.Status.Phase == Phase.NoGame) return; bool v = !engine.Want[(int)r.Opt]; engine.Want[(int)r.Opt] = v; r.Switch.IsChecked = v; }
        static void ShowNote(string t) { Get<TextBlock>("Note").Text = t; Get<Border>("NoteBox").Visibility = Visibility.Visible; noteUntil = DateTime.Now.AddSeconds(12); }

        static bool Held(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }
        // Hotkeys only count while the game or the trainer is in front, so typing elsewhere is safe.
        static void PollKeys()
        {
            uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            var st = engine.Status; bool front = (st.Pid != 0 && pid == st.Pid) || w.IsActive, ctrl = Held(0x11);
            bool home = front && ctrl && Held(0x10) && Held(0x24); var keys = Get<ToggleButton>("Keys");
            if (home && !homeDown) keys.IsChecked = keys.IsChecked != true;
            homeDown = home;
            foreach (var r in rows)
            {
                bool d = front && Held(r.Vk) && ctrl == r.Ctrl;
                if (d && !r.Down && keys.IsChecked == true) Flip(r);
                r.Down = Held(r.Vk) && (d || r.Down);
            }
        }

        static void Refresh()
        {
            var s = engine.Status; string line = "Game not running";
            if (s.Phase == Phase.Connecting) line = "Connecting to the game"; else if (s.Phase == Phase.Menu) line = "Connected";
            else if (s.Phase == Phase.Playing) line = "Connected, playing"; else if (s.Phase == Phase.Unsupported) line = "Cannot connect";
            Get<TextBlock>("GameLine").Text = line;
            Get<TextBlock>("GameDetail").Text = s.Phase == Phase.NoGame ? "Start Subnautica 2. The trainer connects by itself." : s.Detail != "" ? s.Detail : "Process " + s.Pid;
            bool play = s.Phase == Phase.Playing;
            foreach (var r in rows)
            {
                bool want = engine.Want[(int)r.Opt]; r.Switch.IsChecked = want;
                bool off = s.Phase == Phase.NoGame; r.Switch.IsEnabled = !off; r.Switch.Opacity = off ? 0.5 : 1;
                bool bad = play && want && s.Failed[(int)r.Opt];
                r.Label.Text = bad ? r.Name + " (not available)" : r.Name;
                r.Label.Foreground = bad ? Res("Soft") : Res("Ink");
            }
            Get<TextBlock>("O2Text").Text = play ? Math.Round(s.Oxygen).ToString() : "\u2013";
            Arc(play && s.MaxOxygen > 0 ? s.Oxygen / s.MaxOxygen : 0);
            Bar("Health", play, s.Health, s.MaxHealth); Bar("Food", play, s.Food, s.MaxFood); Bar("Water", play, s.Water, s.MaxWater);
            if (DateTime.Now > noteUntil) Get<Border>("NoteBox").Visibility = Visibility.Collapsed;
        }
        static void Bar(string n, bool play, float v, float max)
        {
            nums[n].Text = play ? Math.Round(v).ToString() : "\u2013";
            fills[n].Width = play && max > 0 ? ((Border)fills[n].Parent).ActualWidth * Math.Max(0, Math.Min(1, v / max)) : 0;
        }
        static void Arc(double f)
        {
            var p = Get<Path>("O2Arc"); f = Math.Max(0, Math.Min(0.9999, f));
            if (f <= 0) { p.Data = null; return; }
            const double c = 86, r = 80; double a = f * 2 * Math.PI;
            var fig = new PathFigure { StartPoint = new Point(c, c - r) };
            fig.Segments.Add(new ArcSegment(new Point(c + r * Math.Sin(a), c - r * Math.Cos(a)), new Size(r, r), 0, f > 0.5, SweepDirection.Clockwise, true));
            p.Data = new PathGeometry(new[] { fig });
        }
    }
}
