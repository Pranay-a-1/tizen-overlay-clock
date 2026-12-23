// Overlay Clock: a 24-hour clock with seconds in the top-right corner, above other apps.
// Web apps can't draw over other apps on Tizen; a native window of type Notification can.
// It never takes focus, so the remote keeps controlling whatever is underneath.
// Opening the app again hides or shows the clock.
// Time zone and status: http://<TV IP>:8198/
using System;
using System.Collections.Generic;
using System.Threading;
using Tizen.Applications;
using Tizen.NUI;
using Tizen.NUI.BaseComponents;
using Timer = Tizen.NUI.Timer;

namespace OverlayClock
{
    internal sealed class ClockApp : NUIApplication
    {
        private const int DigitWidth = 25, ColonWidth = 13, Height = 56, Padding = 16, Margin = 28;
        private const float TextPixels = 40f;

        private readonly TextLabel[] cells = new TextLabel[8];   // HH:mm:ss
        private readonly DateTime startedAt = DateTime.UtcNow;
        private readonly List<string> events = new List<string>();
        private ZoneSetting zone;
        private Window clock;
        private Timer timer, finished;
        private string shown = "        ";
        private long ticks;
        private bool launched, hidden;
        private string tv = "";

        protected override void OnCreate()
        {
            base.OnCreate();
            // The app's own main window has to exist, but stays invisible and behind everything.
            var main = GetDefaultWindow();
            MakeSeeThrough(main);
            main.Lower();

            zone = new ZoneSetting(System.IO.Path.Combine(DirectoryInfo.Data, "timezone.txt"));
            Try("saved time zone", zone.Load);
            Try("clock window", () => ShowClock(main.WindowSize.Width));
            Tick();
            Try("TV details", () => tv = DescribeTv());
            Try("settings page", () =>
            {
                var server = new SettingsServer(8198, zone, Status, Log);
                server.Start();
                new Thread(server.Run) { IsBackground = true }.Start();
            });
        }

        protected override void OnAppControlReceived(AppControlReceivedEventArgs e)
        {
            base.OnAppControlReceived(e);
            if (launched && clock != null)   // opened again: hide or show the clock
            {
                hidden = !hidden;
                if (hidden) clock.Hide(); else clock.Show();
                Log(hidden ? "clock hidden" : "clock shown again");
            }
            launched = true;
        }

        private static void MakeSeeThrough(Window w)
        {
            w.BackgroundColor = Color.Transparent;
            w.SetTransparency(true);
            w.SetOpaqueState(false);
            w.SetAcceptFocus(false);
        }

        private void ShowClock(int screenWidth)
        {
            int width = 6 * DigitWidth + 2 * ColonWidth + 2 * Padding;
            clock = new Window("OverlayClock", new Rectangle(screenWidth - width - Margin, Margin, width, Height), true);
            clock.Type = WindowType.Notification;
            MakeSeeThrough(clock);

            var panel = new View { Size = new Size(width, Height), BackgroundColor = new Color(0f, 0f, 0f, 0.45f), CornerRadius = 14f };
            int x = Padding;
            for (int i = 0; i < cells.Length; i++)
            {
                // Fixed-width cells stop the clock from wobbling, and only digits that change are redrawn.
                int w = i == 2 || i == 5 ? ColonWidth : DigitWidth;
                cells[i] = new TextLabel
                {
                    Size = new Size(w, Height),
                    Position = new Position(x, 0),
                    PixelSize = TextPixels,
                    TextColor = Color.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                panel.Add(cells[i]);
                x += w;
            }
            clock.Add(panel);
            Try("window level", () => clock.SetNotificationLevel(NotificationLevel.Base));
            clock.Show();
            Log("clock shown on a " + screenWidth + " px wide screen");
        }

        private void Tick()
        {
            var now = zone.Now(DateTime.UtcNow);
            var text = now.ToString("HH':'mm':'ss");
            for (int i = 0; i < cells.Length; i++)
                if (cells[i] != null && text[i] != shown[i]) cells[i].Text = text[i].ToString();
            shown = text;
            Interlocked.Increment(ref ticks);
            // Sleep until just after the next full second instead of polling.
            // The running timer can't be disposed inside its own callback, so that waits one round.
            finished?.Dispose();
            finished = timer;
            timer = new Timer((uint)(1005 - now.Millisecond));
            timer.Tick += (s, e) => { Tick(); return false; };
            timer.Start();
        }

        private void Try(string what, Action action)
        {
            try { action(); }
            catch (Exception e) { Log(what + " failed: " + e.GetType().Name + " " + e.Message); }
        }

        private void Log(string message)
        {
            lock (events) { events.Add(DateTime.UtcNow.ToString("s") + "Z " + message); if (events.Count > 50) events.RemoveAt(0); }
        }

        private string Status()
        {
            string log;
            lock (events) log = string.Join("\n", events);
            return "Overlay Clock 1.2.0 running for " + (int)(DateTime.UtcNow - startedAt).TotalSeconds + " s\nshowing " + shown + (hidden ? " (hidden)" : "") +
                   ", " + Interlocked.Read(ref ticks) + " updates\ntime zone: " + zone.Description + "\nmemory " + Environment.WorkingSet / 1048576 + " MB\n" + tv + "\n\n" + log + "\n";
        }

        private static string DescribeTv()
        {
            string Get(string key) => Tizen.System.Information.TryGetValue(key, out string value) ? value : "unknown";
            return Get("http://tizen.org/system/model_name") + ", Tizen " + Get("http://tizen.org/feature/platform.version");
        }

        private static void Main(string[] args) => new ClockApp().Run(args);
    }
}
