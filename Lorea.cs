using System.Collections.Generic;
using System.Text;
using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Input;
using Windows.Foundation;
using Windows.Media.Control;
using F = System.Windows.Forms;
using D = System.Drawing;

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
class Enumerator {}
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Devices {
    void Enum(int a, int b, out OutputList devices);
    void Default(int flow, int role, out Device device);
}
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Device {
    void Activate(ref Guid id, int context, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
}
[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Volume {
    void Register(IntPtr p);
    void Unregister(IntPtr p);
    void Channels(out uint n);
    void SetDb(float v, ref Guid g);
    void Set(float v, ref Guid g);
    void Db(out float v);
    void Get(out float v);
    void ChannelDb();
    void Channel();
    void GetChannelDb();
    void GetChannel();
    void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid g);
    void Mute([MarshalAs(UnmanagedType.Bool)] out bool mute);
}

[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface OutputList {
    void Count(out uint count);
    void Item(uint index, out Device device);
}

[ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Mixer {
    void GetControl();
    void GetVolume();
    void Sessions(out SessionList list);
}

[ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface SessionList {
    void Count(out int count);
    void Item(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
}

[ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface SessionDetails {
    void State(out int state);
    void DisplayName();
    void SetDisplayName();
    void Icon();
    void SetIcon();
    void Group();
    void SetGroup();
    void Register();
    void Unregister();
    void Identifier();
    void Instance();
    void ProcessId(out int id);
}

[ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface AppLevel {
    void Set(float value, ref Guid context);
    void Get(out float value);
    void SetMute([MarshalAs(UnmanagedType.Bool)] bool value, ref Guid context);
    void GetMute([MarshalAs(UnmanagedType.Bool)] out bool value);
}

partial class Lorea : Window {
    readonly List<AppLevel> levels = new List<AppLevel>();
    Border appSlider, appFill, appKnob;
    TextBlock appLabel, appPercent, appSpeaker;
    float appValue;
    bool appMuted;
    string sourceId = "";

    static bool MatchSource(string source, string process) {
        if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(process)) return false;
        string id = source.ToLowerInvariant();
        string key = process.ToLowerInvariant();
        switch (key) {
            case "opera": return id.Contains("opera");
            case "msedge": return id.StartsWith("msedge") || id.Contains("microsoftedge");
            case "spotify": return id.Contains("spotify");
            case "chrome": return id.StartsWith("chrome") || id.Contains("googlechrome");
            case "firefox": return id.Contains("firefox") || id.Contains("mozilla");
            case "brave": return id.Contains("brave");
            case "microsoft.media.player":
            case "music.ui": return id.Contains("zunemusic");
        }
        return id == key || id == key + ".exe" || id.Split('.', '!', '_', '\\').Contains(key);
    }

    void ReadSessions(string source) {
        if (appSlider.IsMouseCaptured && sourceId == source) return;
        sourceId = source;
        levels.Clear();
        appLabel.Text = "App volume";
        string name = "";
        var inactive = new List<AppLevel>();
        if (!string.IsNullOrEmpty(source)) {
            Devices devices = null;
            OutputList outputs = null;
            try {
                devices = (Devices)new Enumerator();
                devices.Enum(0, 1, out outputs);
                uint count;
                outputs.Count(out count);
                for (uint n = 0; n < count; n++) {
                    Device output = null;
                    object mixer = null;
                    SessionList sessions = null;
                    try {
                        outputs.Item(n, out output);
                        Guid id = typeof(Mixer).GUID;
                        output.Activate(ref id, 23, IntPtr.Zero, out mixer);
                        ((Mixer)mixer).Sessions(out sessions);
                        int size;
                        sessions.Count(out size);
                        for (int i = 0; i < size; i++) {
                            try {
                                object raw;
                                sessions.Item(i, out raw);
                                var details = (SessionDetails)raw;
                                int pid, state;
                                details.State(out state);
                                if (state == 2) continue;
                                details.ProcessId(out pid);
                                if (pid <= 0) continue;
                                string key;
                                using (var proc = Process.GetProcessById(pid)) key = proc.ProcessName;
                                if (!MatchSource(source, key)) continue;
                                if (state == 1) levels.Add((AppLevel)raw);
                                else inactive.Add((AppLevel)raw);
                                name = key == "msedge" ? "Edge" : char.ToUpperInvariant(key[0]) + key.Substring(1);
                            } catch { }
                        }
                    } catch { }
                    finally {
                        if (sessions != null) Marshal.ReleaseComObject(sessions);
                        if (mixer != null) Marshal.ReleaseComObject(mixer);
                        if (output != null) Marshal.ReleaseComObject(output);
                    }
                }
            } catch { }
            finally {
                if (outputs != null) Marshal.ReleaseComObject(outputs);
                if (devices != null) Marshal.ReleaseComObject(devices);
            }
        }
        if (levels.Count == 0 && inactive.Count == 1) levels.Add(inactive[0]);
        if (levels.Count > 0) appLabel.Text = name;
        PaintLevel();
    }

    void PaintLevel() {
        if (levels.Count > 0) {
            try {
                levels[0].Get(out appValue);
                levels[0].GetMute(out appMuted);
            } catch { levels.Clear(); }
        }
        bool enabled = levels.Count > 0;
        appPercent.Text = enabled ? (appMuted ? "Muted" : Math.Round(appValue * 100) + "%") : "—";
        appSpeaker.Text = enabled && !appMuted ? "\uE995" : "\uE74F";
        appSpeaker.Opacity = enabled ? 1 : .45;
        appSpeaker.IsHitTestVisible = enabled;
        appSlider.Cursor = enabled ? Cursors.Hand : Cursors.Arrow;
        appSlider.ToolTip = enabled ? "Volume for all audio in " + appLabel.Text : "No matching app audio session";
        appFill.Width = enabled ? 205 * appValue : 0;
        appFill.Opacity = appMuted ? .35 : 1;
        appKnob.Visibility = enabled ? Visibility.Visible : Visibility.Hidden;
        Canvas.SetLeft(appKnob, 126 + appFill.Width);
    }

    void AdjustApp(double? value) {
        if (levels.Count == 0) return;
        try {
            if (session == null || manager.GetCurrentSession().SourceAppUserModelId != sourceId) return;
            Guid context = Guid.Empty;
            foreach (var level in levels) {
                if (value.HasValue) level.Set((float)Math.Max(0, Math.Min(1, value.Value)), ref context);
                else level.SetMute(!appMuted, ref context);
            }
        } catch { }
        PaintLevel();
    }

    void MediaVolume() {
        appSpeaker = Text(big, "\uE995", 28, 124, 16, Accent, false, Symbols);
        appSpeaker.Cursor = Cursors.Hand;
        appSpeaker.ToolTip = "Mute or unmute this app";
        appSpeaker.MouseLeftButtonUp += (o,e) => AdjustApp(null);
        appLabel = Text(big, "App volume", 51, 122, 12, White, true);
        appLabel.Width = 75;
        appPercent = Text(big, "—", 340, 122, 12, Gray, true);
        appPercent.Width = 40;
        appPercent.TextAlignment = TextAlignment.Right;
        Tile(big, 131, 129, 205, 4, 2, "#454850");
        appFill = Tile(big, 131, 129, 0, 4, 2, Accent);
        appKnob = Tile(big, 126, 126, 10, 10, 5, White);
        appSlider = Tile(big, 131, 119, 205, 24, 6, "Transparent");
        appSlider.MouseLeftButtonDown += (o,e) => {
            if (levels.Count == 0) return;
            appSlider.CaptureMouse();
            AdjustApp(e.GetPosition(appSlider).X / appSlider.Width);
        };
        appSlider.MouseMove += (o,e) => {
            if (appSlider.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
                AdjustApp(e.GetPosition(appSlider).X / appSlider.Width);
        };
        appSlider.MouseLeftButtonUp += (o,e) => appSlider.ReleaseMouseCapture();
        PaintLevel();
    }


    [DllImport("kernel32")] static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx(ref Memory data);
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out RectI r);
    [DllImport("user32")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32")] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
    [DllImport("user32")] static extern void keybd_event(byte key, byte scan, int flags, UIntPtr info);
    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr h);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr h, int sensor, out uint temp);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr h, out Rates rates);
    [DllImport("nvml.dll")] static extern int nvmlShutdown();
    struct Rates { public uint busy, memory; }
    struct RectI { public int left, top, right, bottom; }
    struct Memory {
        public uint length, load;
        public ulong total, free, page, freePage, virtualSize, freeVirtual, extra;
    }
    const string White = "#F4F6F9", Gray = "#ADB1BB", Accent = "#99F4D0", Panel = "#202227";
    const string Symbols = "Segoe Fluent Icons";
    static readonly string Dir = AppDomain.CurrentDomain.BaseDirectory;
    readonly string settings = Path.Combine(Dir, "Lorea.settings");
    readonly F.NotifyIcon tray = new F.NotifyIcon();
    readonly DispatcherTimer clock = new DispatcherTimer();
    readonly Viewbox box = new Viewbox();
    readonly Canvas small = new Canvas { Width = 196, Height = 36 };
    readonly Canvas big = new Canvas { Width = 406, Height = 290 };
    readonly TextBlock[] readings = new TextBlock[3];
    readonly Border[] meters = new Border[3];
    readonly string[] labels = { "Studio", "Roblox", "Discord", "Opera", "Spotify" };
    readonly string[] shortcuts = { "Roblox Studio", "Roblox Player", "Discord", "Opera GX Browser", "Spotify" };
    TextBlock time, shortInfo, date, title, artist, play, sound, gear, wave;
    Border progress, volumeBar, artwork;
    F.Screen screen;
    string monitor = "", track = "";
    bool expanded, busy, playing, test, pinned;
    static bool hidden, full = true;
    int tick, volume = -1;
    long toast;
    ulong prevIdle, prevTotal;
    IntPtr gpu;
    uint temperature;
    Volume endpoint;
    GlobalSystemMediaTransportControlsSessionManager manager;
    GlobalSystemMediaTransportControlsSession session;
    static Brush Paint(string color) {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(color);
        brush.Freeze();
        return brush;
    }
    static T Place<T>(Canvas parent, T control, double x, double y) where T : FrameworkElement {
        Canvas.SetLeft(control, x);
        Canvas.SetTop(control, y);
        parent.Children.Add(control);
        return control;
    }
    static Border Tile(Canvas parent, double x, double y, double w, double h, double radius, string color) {
        return Place(parent, new Border { Width = w, Height = h, Background = Paint(color), CornerRadius = new CornerRadius(radius) }, x, y);
    }
    static TextBlock Text(Canvas parent, string value, double x, double y, double size, string color, bool bold = false, string font = "Segoe UI") {
        return Place(parent, new TextBlock { Text = value, FontFamily = new FontFamily(font), FontSize = size,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Foreground = Paint(color),
            TextTrimming = TextTrimming.CharacterEllipsis }, x, y);
    }
    static void ActionOn(FrameworkElement element, string label, Action action) {
        element.ToolTip = label;
        element.Cursor = Cursors.Hand;
        element.MouseLeftButtonUp += (o,e) => { e.Handled = true; action(); };
        element.MouseEnter += (o,e) => element.Opacity = .72;
        element.MouseLeave += (o,e) => element.Opacity = 1;
    }
    TextBlock IconButton(string glyph, int x, int y, int size, string tip, Action action, bool light = false) {
        var cell = Tile(big, x, y, size, size, size / 2.0, light ? White : "#30333A");
        var icon = new TextBlock { Text = glyph, FontFamily = new FontFamily(Symbols), FontSize = 14,
            Foreground = Paint(light ? "#101215" : White), VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center };
        cell.Child = icon;
        ActionOn(cell, tip, action);
        return icon;
    }
    void LayoutUI() {
        foreach (Canvas c in new[] { small, big }) {
            Border bg = Tile(c, 0, 0, c.Width, c.Height, c == small ? 18 : 25, "#FA0E0F12");
            bg.BorderBrush = Paint("#393C42");
            bg.BorderThickness = new Thickness(1);
        }
        small.Cursor = Cursors.Hand;
        small.MouseLeftButtonUp += (o,e) => Expand(true);
        time = Text(small, "", 17, 8, 14, White, true);
        wave = Text(small, "\uE9D9", 86, 9, 18, Accent, false, Symbols);
        shortInfo = Text(small, "", 110, 9, 12, Gray, true);
        shortInfo.Width = 68;
        shortInfo.TextAlignment = TextAlignment.Right;
        Tile(big, 20, 20, 8, 8, 4, Accent);
        Text(big, "L O R E A", 36, 14, 13, White, true);
        date = Text(big, "", 111, 14, 13, Gray);
        date.Width = 168;
        IconButton("\uE945", 286, 9, 30, "Lorea Assistant", ShowAssistant);
        date.TextAlignment = TextAlignment.Center;
        gear = IconButton("\uE718", 322, 9, 30, "Keep open", () => {
            pinned = !pinned;
            gear.Foreground = Paint(pinned ? Accent : White);
            topUntil = DateTime.UtcNow.AddMilliseconds(350).Ticks;
        });
        IconButton("\uE70E", 358, 9, 30, "Collapse", () => Expand(false));
        Tile(big, 15, 47, 376, 107, 16, Panel);
        artwork = Tile(big, 27, 59, 54, 54, 11, "#323B3B");
        artwork.Child = new TextBlock { FontFamily = new FontFamily(Symbols), FontSize = 23, Text = "\uE8D6",
            Foreground = Paint(Accent), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        title = Text(big, "Ready to play", 93, 57, 15, White, true);
        artist = Text(big, "Start music or a video", 93, 80, 12, Gray);
        title.Width = artist.Width = 165;
        Tile(big, 94, 105, 159, 3, 1.5, "#44474D");
        progress = Tile(big, 94, 105, 0, 3, 1.5, Accent);
        IconButton("\uE892", 264, 71, 30, "Previous", () => Media(177));
        play = IconButton("\uE768", 301, 67, 38, "Play or pause", () => Media(179), true);
        IconButton("\uE893", 346, 71, 30, "Next", () => Media(176));
        MediaVolume();
        for (int i = 0; i < 3; i++) {
            int x = 22 + 125 * i;
            Text(big, new[] { "CPU", "RAM", "GPU" }[i], x, 169, 11, Gray, true);
            readings[i] = Text(big, "--", x + 30, 167, 12, White, true);
            readings[i].Width = 79;
            readings[i].TextAlignment = TextAlignment.Right;
            Tile(big, x, 191, 109, 4, 2, "#33353C");
            meters[i] = Tile(big, x, 191, 0, 4, 2, i == 1 ? "#C4BEFF" : Accent);
        }
        Tile(big, 20, 212, 366, 1, 0, "#2A2D33");
        for (int i = 0; i < shortcuts.Length; i++) {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), shortcuts[i] + ".lnk");
            var item = Tile(big, 17 + i * 49, 224, 45, 55, 11, "#181A1E");
            var group = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            item.Child = group;
            try {
                group.Children.Add(new Image { Source = AppIcon(path), Width = 25, Height = 25 });
            } catch { }
            group.Children.Add(new TextBlock { Text = labels[i], FontSize = 10, Foreground = Paint(White), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0,3,0,0) });
            ActionOn(item, shortcuts[i], () => {
                try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); Expand(false); }
                catch { tray.ShowBalloonTip(2500, "Lorea", "Shortcut unavailable: " + path, F.ToolTipIcon.Info); }
            });
        }
        sound = Text(big, "System", 279, 229, 12, White, true);
        ActionOn(sound, "Mute or unmute", () => Key(173));
        var slider = Tile(big, 279, 250, 102, 20, 6, "Transparent");
        slider.Cursor = Cursors.Hand;
        Tile(big, 279, 258, 102, 5, 2.5, "#373A40").IsHitTestVisible = false;
        volumeBar = Tile(big, 279, 258, 0, 5, 2.5, Accent);
        volumeBar.IsHitTestVisible = false;
        slider.MouseLeftButtonDown += (o,e) => { slider.CaptureMouse(); ChangeVolume(e.GetPosition(slider).X / 102); };
        slider.MouseMove += (o,e) => { if (slider.IsMouseCaptured) ChangeVolume(e.GetPosition(slider).X / 102); };
        slider.MouseLeftButtonUp += (o,e) => slider.ReleaseMouseCapture();
    }
    static void Key(byte code) {
        keybd_event(code, 0, 0, UIntPtr.Zero);
        keybd_event(code, 0, 2, UIntPtr.Zero);
    }
    void ChangeVolume(double v) {
        try {
            Guid g = Guid.Empty;
            if (endpoint != null) endpoint.Set((float)Math.Min(1, Math.Max(0, v)), ref g);
            Audio(false);
        } catch { endpoint = null; }
    }
    void Audio(bool refresh) {
        try {
            if (endpoint == null || refresh) {
                var list = (Devices)new Enumerator();
                Device device;
                list.Default(0, 1, out device);
                object obj;
                Guid id = typeof(Volume).GUID;
                device.Activate(ref id, 23, IntPtr.Zero, out obj);
                endpoint = (Volume)obj;
                Marshal.ReleaseComObject(device);
                Marshal.ReleaseComObject(list);
            }
            float value;
            bool mute;
            endpoint.Get(out value);
            endpoint.Mute(out mute);
            int level = mute ? -2 : (int)Math.Round(value * 100);
            if (volume != level) {
                if (volume != -1) toast = DateTime.UtcNow.AddSeconds(1.6).Ticks;
                volume = level;
                UpdateSpeaker();
                sound.Text = mute ? "System muted" : "System  " + level + "%";
                volumeBar.Width = mute ? 0 : value * 102;
                if (!expanded && toast > DateTime.UtcNow.Ticks) {
                    shortInfo.BeginAnimation(OpacityProperty, new DoubleAnimation(.35, 1, TimeSpan.FromMilliseconds(140)));
                }
            }
        } catch { endpoint = null; }
    }
    async Task<T> Read<T>(IAsyncOperation<T> op) {
        for (int n = 0; op.Status == AsyncStatus.Started; n++) {
            if (n > 55) { op.Cancel(); throw new TimeoutException(); }
            await Task.Delay(50);
        }
        return op.GetResults();
    }
    async void Media(byte key) {
        try {
            if (session != null) {
                bool ok = await Read(key == 177 ? session.TrySkipPreviousAsync() : key == 176 ? session.TrySkipNextAsync() : session.TryTogglePlayPauseAsync());
                if (ok) return;
            }
        } catch { return; }
        Key(key);
    }
    async void UpdateMedia() {
        if (busy) return;
        busy = true;
        try {
            if (manager == null) manager = await Read(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            session = manager.GetCurrentSession();
            if (expanded) {
                string id = session == null ? "" : session.SourceAppUserModelId;
                if (id != sourceId || levels.Count == 0 || tick % 12 == 1) ReadSessions(id);
                else PaintLevel();
            }
            playing = session != null && session.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            play.Text = playing ? "\uE769" : "\uE768";
            if (session == null) {
                track = "";
                title.Text = "Ready to play";
                artist.Text = "Start music or a video";
                progress.Width = 0;
                artwork.Background = Paint("#323B3B");
                artwork.Child.Visibility = Visibility.Visible;
                return;
            }
            if (!expanded) return;
            var timeline = session.GetTimelineProperties();
            double duration = (timeline.EndTime - timeline.StartTime).TotalSeconds;
            double pos = (timeline.Position - timeline.StartTime).TotalSeconds;
            if (playing) pos += (DateTimeOffset.Now - timeline.LastUpdatedTime).TotalSeconds;
            progress.Width = duration > 0 ? 159 * Math.Max(0, Math.Min(1, pos / duration)) : 0;
            var info = await Read(session.TryGetMediaPropertiesAsync());
            string next = info.Title + "|" + info.Artist + "|" + session.SourceAppUserModelId;
            if (track == next) return;
            track = next;
            title.Text = string.IsNullOrEmpty(info.Title) ? "Now playing" : info.Title;
            artist.Text = string.IsNullOrEmpty(info.Artist) ? "Windows media" : info.Artist;
            artwork.Background = Paint("#323B3B");
            artwork.Child.Visibility = Visibility.Visible;
            if (info.Thumbnail == null) return;
            using (var stream = await Read(info.Thumbnail.OpenReadAsync())) {
                if (stream.Size > 8000000 || stream.Size == 0) return;
                using (var reader = new Windows.Storage.Streams.DataReader(stream)) {
                    var bytes = new byte[await Read(reader.LoadAsync((uint)stream.Size))];
                    reader.ReadBytes(bytes);
                    using (var input = new MemoryStream(bytes)) {
                        var image = new BitmapImage();
                        image.BeginInit();
                        image.DecodePixelWidth = 110;
                        image.CacheOption = BitmapCacheOption.OnLoad;
                        image.StreamSource = input;
                        image.EndInit();
                        image.Freeze();
                        artwork.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
                        artwork.Child.Visibility = Visibility.Hidden;
                    }
                }
            }
        } catch { if (session == null) manager = null; }
        finally { busy = false; }
    }
    void Stat(int i, double val, string suffix) {
        readings[i].Text = Math.Round(val) + "%" + suffix;
        meters[i].Width = 109 * Math.Max(0, Math.Min(1, val / 100));
    }
    void Sample() {
        ulong idle, kernel, user;
        GetSystemTimes(out idle, out kernel, out user);
        ulong total = kernel + user;
        if (total > prevTotal) Stat(0, 100 - 100.0 * (idle - prevIdle) / (total - prevTotal), "");
        prevIdle = idle;
        prevTotal = total;
        Memory m = new Memory { length = 64 };
        if (GlobalMemoryStatusEx(ref m)) Stat(1, m.load, "");
        if (gpu != IntPtr.Zero) {
            Rates r;
            nvmlDeviceGetTemperature(gpu, 0, out temperature);
            if (nvmlDeviceGetUtilizationRates(gpu, out r) == 0) Stat(2, r.busy, "  " + temperature + "°C");
        }
    }
    void PositionHub() {
        screen = F.Screen.AllScreens.FirstOrDefault(s => s.DeviceName == monitor) ?? F.Screen.PrimaryScreen;
        var area = screen.WorkingArea;
        var matrix = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
        double scale = Math.Min(area.Width * matrix.M11 / 1440, area.Height * matrix.M22 / 900);
        scale = Math.Min(1.25, Math.Max(.94, scale));
        scale = Math.Min(scale, area.Width * matrix.M11 * .96 / 406);
        Width = (expanded ? big : small).Width * scale;
        Height = (expanded ? big : small).Height * scale;
        Left = (area.Left + area.Width * .5) * matrix.M11 - Width * .5;
        Top = area.Top * matrix.M22 + (floating ? area.Height * matrix.M22 * .009 : 0);
        ((Border)small.Children[0]).CornerRadius = floating ? new CornerRadius(18) : new CornerRadius(0,0,16,16);
        ((Border)big.Children[0]).CornerRadius = floating ? new CornerRadius(25) : new CornerRadius(0,0,25,25);
    }
    void Expand(bool open) {
        expanded = open;
        if (!open && pinned) {
            pinned = false;
            gear.Foreground = Paint(White);
        }
        topUntil = DateTime.UtcNow.AddMilliseconds(350).Ticks;
        box.Child = open ? big : small;
        PositionHub();
        if (open) { Sample(); UpdateMedia(); }
        var transform = new ScaleTransform();
        box.RenderTransformOrigin = new System.Windows.Point(.5,0);
        box.RenderTransform = transform;
        var anim = new DoubleAnimation(open ? .9 : .95, 1, TimeSpan.FromMilliseconds(170)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
        transform.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
        transform.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
    }
    bool Fullscreen() {
        IntPtr h = GetForegroundWindow();
        RectI r;
        if (h == IntPtr.Zero || !GetWindowRect(h, out r)) return false;
        var b = screen.Bounds;
        if (r.left > b.Left || r.top > b.Top || r.right < b.Right || r.bottom < b.Bottom) return false;
        var name = new System.Text.StringBuilder(128);
        GetClassName(h, name, 128);
        return name.ToString() != "Progman" && name.ToString() != "WorkerW" && name.ToString() != "Shell_TrayWnd"
            && (!IsZoomed(h) || (r.left == b.Left && r.top == b.Top && r.bottom == b.Bottom && r.right == b.Right));
    }
    void Refresh() {
        tick++;
        long now = DateTime.UtcNow.Ticks;
        string fg = WindowClass(GetForegroundWindow());
        desktop = fg == "Progman" || fg == "WorkerW";
        if (trayUntil > 0 && now >= trayUntil) {
            var cursor = F.Cursor.Position;
            if (cursor.Y >= F.Screen.FromPoint(cursor).Bounds.Bottom - 65)
                trayUntil = DateTime.UtcNow.AddSeconds(1).Ticks;
            else trayUntil = 0;
        }
        if (trayUntil == 0 && !secondary && guarded && !test && tick % 3 == 1 && replace && !hidden && dockOn) Native(false);
        UpdateDock();
        if (tick % 4 == 1) {
            time.Text = DateTime.Now.ToString("h:mm tt");
            date.Text = DateTime.Now.ToString("ddd, MMM d   ·   h:mm tt");
            if (expanded || tick % 12 == 1) { Sample(); UpdateMedia(); }
        }
        Audio(tick % 24 == 0);
        bool showVolume = toast > now;
        string info = showVolume ? (volume < 0 ? "Muted" : "Vol " + volume + "%") :
            (temperature > 0 ? "GPU " + temperature + "°" : DateTime.Now.ToString("MMM d"));
        string glyph = showVolume ? "\uE995" : playing ? "\uE8D6" : "\uE9D9";
        if (shortInfo.Text != info) shortInfo.Text = info;
        if (wave.Text != glyph) wave.Text = glyph;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ShellInfo {
        public IntPtr icon;
        public int index;
        public uint attrs;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string display;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHGetFileInfo(string path, uint attr, out ShellInfo data, uint size, uint flags);
    [DllImport("user32")] static extern bool DestroyIcon(IntPtr icon);
    static dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
    static ImageSource AppIcon(string path) {
        if (path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)) {
            try {
                dynamic link = shell.CreateShortcut(path);
                string target = link.TargetPath;
                string icon = ((string)link.IconLocation).Split(',')[0];
                if (File.Exists(icon) && icon.EndsWith(".ico")) path = icon;
                else if (File.Exists(target)) path = target;
                Marshal.ReleaseComObject(link);
            } catch { }
        }
        ShellInfo item;
        SHGetFileInfo(path, 0, out item, (uint)Marshal.SizeOf(typeof(ShellInfo)), 0x100);
        if (item.icon == IntPtr.Zero) return null;
        try {
            var img = Imaging.CreateBitmapSourceFromHIcon(item.icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            img.Freeze();
            return img;
        } finally { DestroyIcon(item.icon); }
    }
    readonly Window dock = new Window();
    readonly Canvas shelf = new Canvas { Width = 548, Height = 92 };
    static bool dockOn = true, floating, dockPinned;
    bool desktop;
    long dockUntil;
    delegate bool Visit(IntPtr h, IntPtr p);
    [DllImport("user32")] static extern bool EnumWindows(Visit visit, IntPtr state);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32")] static extern IntPtr GetWindow(IntPtr h, int code);
    [DllImport("user32")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32")] static extern int SetWindowLong(IntPtr h, int index, int style);
    [DllImport("user32")] static extern bool ShowWindowAsync(IntPtr h, int code);
    [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out int id);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string name);
    static IEnumerable<IntPtr> Bars() {
        foreach (string cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" }) {
            IntPtr h = IntPtr.Zero;
            while ((h = FindWindowEx(IntPtr.Zero,h,cls,null)) != IntPtr.Zero) yield return h;
        }
    }
    static void Native(bool visible) {
        foreach (IntPtr h in Bars()) if (IsWindowVisible(h) != visible) ShowWindowAsync(h, visible ? 4 : 0);
    }
    static bool replace = true, guarded;
    bool menuOpen;
    long topUntil;
    readonly DispatcherTimer edges = new DispatcherTimer();
    readonly int own = Process.GetCurrentProcess().Id;
    static readonly List<string> pins = new List<string>();
    readonly string pinPath = Path.Combine(Dir,"Lorea.pins");
    static readonly Dictionary<string,ImageSource> images = new Dictionary<string,ImageSource>();
    class Item {
        public string key, file, name;
        public List<IntPtr> handles = new List<IntPtr>();
    }
    string signature = "";
    List<Item> list = new List<Item>();
    TextBlock digital, dockDate;
    static string Caption(IntPtr h) {
        var s = new StringBuilder(400);
        GetWindowText(h,s,s.Capacity);
        return s.ToString();
    }
    static string WindowClass(IntPtr h) {
        var s = new StringBuilder(120);
        GetClassName(h,s,120);
        return s.ToString();
    }
    static string ShortcutTarget(string file) {
        if (!file.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)) return file;
        try {
            dynamic l = shell.CreateShortcut(file);
            string dest = l.TargetPath;
            Marshal.ReleaseComObject(l);
            if (!string.IsNullOrEmpty(dest)) return dest;
        } catch { }
        return file;
    }
    List<Item> PinnedItems() {
        var rows = new List<Item>();
        foreach (var file in pins) {
            if (!File.Exists(file)) continue;
            var key = Path.GetFileNameWithoutExtension(ShortcutTarget(file)).ToLowerInvariant();
            if (key == "file explorer") key = "explorer";
            if (!rows.Any(x => x.key == key)) rows.Add(new Item { key = key, name = key == "explorer" ? "File Explorer" : Path.GetFileNameWithoutExtension(file), file = file });
        }
        return rows;
    }
    static List<Item> fixedItems;
    List<Item> Tasks() {
        var rows = fixedItems.Select(x => new Item { key=x.key,file=x.file,name=x.name }).ToList();
        EnumWindows((h,state) => {
            try {
                if (!IsWindowVisible(h)) return true;
                int style = GetWindowLong(h,-20), cloak;
                if ((style & 0x40000) == 0 && ((style & 0x8000080) != 0 || GetWindow(h,4) != IntPtr.Zero)) return true;
                if (DwmGetWindowAttribute(h,14,out cloak,4) == 0 && cloak != 0) return true;
                string cls = WindowClass(h);
                if (cls == "Progman" || cls == "WorkerW" || cls.Contains("TrayWnd") || Caption(h).Length == 0) return true;
                int pid;
                GetWindowThreadProcessId(h,out pid);
                if (pid == own) return true;
                using (var p = Process.GetProcessById(pid)) {
                    string key = p.ProcessName.ToLowerInvariant();
                    if (key == "explorer" && cls != "CabinetWClass" && cls != "ExploreWClass") return true;
                    if (new[]{"textinputhost","searchhost","startmenuexperiencehost","shellexperiencehost","nvidia overlay"}.Contains(key)) return true;
                    if (key == "applicationframehost") key += h.ToString();
                    var row = rows.Find(x => x.key == key);
                    if (row == null) {
                        string exe = "";
                        try { exe = p.MainModule.FileName; } catch { }
                        row = new Item {key=key, name=p.ProcessName, file=exe};
                        rows.Add(row);
                    }
                    row.handles.Add(h);
                }
            } catch { }
            return true;
        },IntPtr.Zero);
        return rows.Take(fixedItems.Count).Concat(rows.Skip(fixedItems.Count).OrderBy(x => x.name)).ToList();
    }
    void SetPin(string file) {
        if (!pins.Remove(file)) pins.Add(file);
        SavePins();
    }
    void SavePins() {
        try { File.WriteAllLines(pinPath,pins); } catch { }
        fixedItems = PinnedItems();
        taskSnapshot = null;
        foreach (var display in displays) display.signature = "";
    }
    void Switch(IntPtr h, bool toggle) {
        if (toggle && GetForegroundWindow() == h && !IsIconic(h)) { ShowWindowAsync(h,6); return; }
        if (IsIconic(h)) ShowWindowAsync(h,9);
        SetForegroundWindow(h);
    }
    void Launch(string file) {
        try { Process.Start(new ProcessStartInfo(file) { UseShellExecute = true }); }
        catch { tray.ShowBalloonTip(2000,"Lorea","Unable to open this app.",F.ToolTipIcon.Info); }
    }
    static PopupMenu openMenu;
    PopupMenu settingsMenu;

    static void ClosePopup() {
        if (openMenu != null) openMenu.Hide();
    }

    static void CheckPopup(D.Point cursor, F.MouseButtons buttons) {
        if (openMenu == null || buttons == F.MouseButtons.None) return;
        var menu = openMenu;
        RectI rect;
        if (GetWindowRect(new WindowInteropHelper(menu).Handle, out rect) &&
            (cursor.X < rect.left || cursor.X >= rect.right || cursor.Y < rect.top || cursor.Y >= rect.bottom)) ClosePopup();
    }

    sealed class PopupMenu : Window {
        readonly StackPanel rows = new StackPanel();
        public Action Populate;
        public Action Dismiss;
        public PopupMenu() {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            Width = 240;
            Content = new Border {
                Child = new ScrollViewer {
                    Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
                }, CornerRadius = new CornerRadius(14), Padding = new Thickness(5),
                BorderThickness = new Thickness(1), BorderBrush = Paint("#464852"), Background = Paint("#16171E")
            };
            Deactivated += (o,e) => { if (IsVisible) Hide(); };
            KeyDown += (o,e) => { if (e.Key == System.Windows.Input.Key.Escape) Hide(); };
            IsVisibleChanged += (o,e) => {
                if (!IsVisible) {
                    if (openMenu == this) openMenu = null;
                    if (Dismiss != null) Dismiss();
                }
            };
        }
        public void Divider() {
            rows.Children.Add(new Border { Background=Paint("#353742"), Height=1, Margin=new Thickness(10,4,10,4) });
        }
        public void Add(string label, Action action, bool check = false) {
            var line = new Grid { Height = 32 };
            var button = new Border { Background=Brushes.Transparent, Cursor=Cursors.Hand, CornerRadius=new CornerRadius(8), Child=line };
            var text = new TextBlock {
                Text=label, FontSize=13, VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(13,0,32,0),
                Foreground = Paint(label == "Exit Lorea" || label == "Close front window" || label == "End task" ? "#FFA1A6" : White),
                TextTrimming=TextTrimming.CharacterEllipsis
            };
            line.Children.Add(text);
            if (check) line.Children.Add(new TextBlock {
                Text="\uE73E", FontFamily=new FontFamily(Symbols), FontSize=15, Foreground=Paint(Accent),
                VerticalAlignment=VerticalAlignment.Center, HorizontalAlignment=HorizontalAlignment.Right, Margin=new Thickness(0,0,12,0)
            });
            button.MouseEnter += (o,e) => button.Background=Paint("#30333F");
            button.MouseLeave += (o,e) => button.Background=Brushes.Transparent;
            button.MouseLeftButtonUp += (o,e) => { e.Handled=true; Hide(); action(); };
            rows.Children.Add(button);
        }
        public void Open(D.Point cursor) {
            ClosePopup();
            if (Populate != null) {
                rows.Children.Clear();
                Populate();
            }
            rows.Measure(new System.Windows.Size(Width, double.PositiveInfinity));
            Height = rows.DesiredSize.Height + 12;
            var area = F.Screen.FromPoint(cursor).WorkingArea;
            var scale = System.Windows.Media.VisualTreeHelper.GetDpi(this);
            Height = Math.Min(Height, area.Height * .94 / scale.DpiScaleY);
            Width = Math.Min(Width, area.Width * .96 / scale.DpiScaleX);
            Left = Math.Max(area.Left / scale.DpiScaleX, Math.Min(cursor.X / scale.DpiScaleX, area.Right / scale.DpiScaleX - Width));
            Top = Math.Max(area.Top / scale.DpiScaleY, Math.Min(cursor.Y / scale.DpiScaleY, area.Bottom / scale.DpiScaleY - Height));
            openMenu = this;
            Show();
            Activate();
        }
    }
    void OpenTaskManager() {
        Launch(Path.Combine(Environment.SystemDirectory, "Taskmgr.exe"));
    }

    static int WindowProcess(IntPtr window) {
        int id;
        return GetWindowThreadProcessId(window, out id) == 0 ? 0 : id;
    }

    void EndTask(IntPtr window, int id, long started) {
        try {
            if (id <= 4 || id == own || WindowProcess(window) != id) return;
            using (var process = Process.GetProcessById(id)) {
                if (process.HasExited || process.StartTime.Ticks != started) return;
                string name = process.ProcessName;
                string caption = Caption(window);
                if (caption.Length > 90) caption = caption.Substring(0, 87) + "...";
                int count = Tasks().SelectMany(row => row.handles).Count(h => WindowProcess(h) == id);
                string warning = "Force quit " + name + ".exe (PID " + id + ")?\n\n" + caption +
                    "\n\nThis closes every window in this process without saving. Unsaved work will be lost.";
                if (count > 1) warning += "\n\n" + count + " open windows share this process.";
                var answer = MessageBox.Show(warning, "Lorea  ·  End task", MessageBoxButton.YesNo,
                    MessageBoxImage.Warning, MessageBoxResult.No);
                if (answer != MessageBoxResult.Yes || process.HasExited || WindowProcess(window) != id) return;
                process.Kill();
                taskSnapshot = null;
            }
        } catch (ArgumentException) {
            taskSnapshot = null;
        } catch (InvalidOperationException) {
            taskSnapshot = null;
        } catch (System.ComponentModel.Win32Exception) {
            MessageBox.Show("Windows could not end this task. Check the app in Task Manager.",
                "Lorea", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    void AddEndTask(PopupMenu menu, IntPtr window) {
        int id = WindowProcess(window);
        if (id <= 4 || id == own) return;
        try {
            using (var process = Process.GetProcessById(id)) {
                string name = process.ProcessName.ToLowerInvariant();
                if (name == "explorer" || name == "applicationframehost" || name == "lorea") return;
                long started = process.StartTime.Ticks;
                menu.Add("End task", () => EndTask(window, id, started));
            }
        } catch (ArgumentException) {
            taskSnapshot = null;
        } catch (InvalidOperationException) {
            taskSnapshot = null;
        } catch (System.ComponentModel.Win32Exception) {
            return;
        }
    }

    void Picker(Item item) {
        ClearPreview();
        ClosePopup();
        var menu = new PopupMenu { Width = 320 };
        menuOpen = true;
        foreach (var h in item.handles) {
            var target = h;
            string caption = Caption(h);
            if (caption.Length > 54) caption = caption.Substring(0,51) + "...";
            menu.Add(caption, () => Switch(target,false));
        }
        if (item.handles.Count > 0) menu.Divider();
        if (File.Exists(item.file)) {
            menu.Add(pins.Contains(item.file) ? "Unpin from Lorea" : "Pin to Lorea", () => SetPin(item.file));
            menu.Add("Open new", () => Launch(item.file));
        }
        if (item.handles.Count > 0) {
            var front = item.handles[0];
            menu.Add(IsIconic(front) ? "Restore" : "Minimize", () => ShowWindowAsync(front, IsIconic(front) ? 9 : 6));
            if (!IsIconic(front)) menu.Add(IsZoomed(front) ? "Restore down" : "Maximize",
                () => ShowWindowAsync(front, IsZoomed(front) ? 9 : 3));
            if (item.handles.Count > 1) menu.Add("Close all windows", () => {
                foreach (var h in item.handles) PostMessage(h, 16, IntPtr.Zero, IntPtr.Zero);
            });
            menu.Add("Close front window", () => PostMessage(front, 16, IntPtr.Zero, IntPtr.Zero));
            AddEndTask(menu, front);
        }
        menu.Divider();
        menu.Add("Open Task Manager", OpenTaskManager);
        menu.Add("Lorea settings", () => Dispatcher.BeginInvoke(new Action(MenuPopup)));
        menu.Dismiss = () => {
            menuOpen = false;
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(menu.Close));
        };
        menu.Open(F.Cursor.Position);
    }
    Border DockButton(double x,string tip,UIElement content,Action click) {
        var cell = Tile(shelf,x,7,42,42,10,"Transparent");
        cell.Child = content;
        cell.Cursor = Cursors.Hand;
        cell.ToolTip = tip;
        ToolTipService.SetInitialShowDelay(cell,180);
        cell.MouseLeftButtonUp += (o,e) => { e.Handled = true; click(); };
        var transform = new TranslateTransform();
        content.RenderTransform = transform;
        cell.MouseEnter += (o,e) => {
            cell.Background = Paint("#22FFFFFF");
            transform.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(-4,TimeSpan.FromMilliseconds(110)));
        };
        cell.MouseLeave += (o,e) => {
            cell.Background = Brushes.Transparent;
            transform.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(0,TimeSpan.FromMilliseconds(110)));
        };
        return cell;
    }
    static TextBlock Symbol(string icon,string color) {
        return new TextBlock { Text=icon,FontFamily=new FontFamily(Symbols),Foreground=Paint(color),FontSize=21,
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center };
    }
    IntPtr lastForeground;

    void RenderTasks() {
        if (dragging || dock.IsMouseCaptureWithin) return;
        if (taskSnapshot == null || DateTime.UtcNow.Ticks >= snapshotUntil) {
            taskSnapshot = Tasks();
            snapshotUntil = DateTime.UtcNow.AddMilliseconds(180).Ticks;
        }
        var rows = OnDisplay(taskSnapshot);
        var front = GetForegroundWindow();
        if (openMenu != null) front = lastForeground;
        bool switched = lastForeground != front;
        lastForeground = front;
        flashing.Remove(front);
        string current = string.Join("|",rows.Select(task => task.key + ":" + string.Join(",",task.handles) + task.handles.Contains(front) + task.handles.Any(flashing.Contains)));
        var dpi = VisualTreeHelper.GetDpi(dock);
        int capacity = Math.Max(1, (int)((screen.Bounds.Width * .96 / dpi.DpiScaleX - 330) / 42));
        bool overflow = rows.Count > capacity;
        pageSize = overflow ? Math.Max(1, capacity - 2) : capacity;
        int lastPage = Math.Max(0, rows.Count - 1) / pageSize;
        if (overflow && switched && !dock.IsMouseOver) {
            int selected = rows.FindIndex(row => row.handles.Contains(front));
            if (selected >= 0) page = selected / pageSize;
        }
        page = Math.Min(page, lastPage);
        current += "/" + page + "/" + pageSize;
        if (signature == current && digital != null) return;
        ClearPreview();
        signature = current;
        list = rows;
        shelf.Children.Clear();
        var visible = rows.Skip(page * pageSize).Take(pageSize).ToList();
        shelf.Width = 330 + (overflow ? pageSize : visible.Count) * 42 + (overflow ? 84 : 0);
        var glass = Tile(shelf,1,6,shelf.Width-2,48,15,"#F0151620");
        glass.Background = new LinearGradientBrush(Color.FromArgb(238,43,44,54),Color.FromArgb(243,18,19,27),90);
        glass.BorderBrush = Paint("#54FFFFFF");
        glass.BorderThickness = new Thickness(1);
        DockButton(6, "All apps", Symbol("\uE71D", White), ShowApps);
        DockButton(48, "Windows Search", Symbol("\uE721", White), () => Shortcut(83));
        var desktops = DockButton(90, "Task View · Scroll to switch desktops", Symbol("\uE7C4", White), () => Shortcut(9));
        desktops.MouseWheel += (o,e) => {
            e.Handled = true;
            keybd_event(17, 0, 0, UIntPtr.Zero);
            Shortcut((byte)(e.Delta > 0 ? 37 : 39));
            keybd_event(17, 0, 2, UIntPtr.Zero);
        };
        Tile(shelf, 134, 18, 1, 24, .5, "#45FFFFFF");
        int x = 138;
        if (overflow) {
            DockButton(x, "Previous apps", Symbol("\uE76B", Gray), () => {
                page = page == 0 ? lastPage : page - 1;
                RenderTasks();
            });
            x += 42;
        }
        foreach (var row in visible) {
            var app = row;
            bool active = row.handles.Contains(front) && !IsIconic(front);
            if (!active && row.handles.Any(flashing.Contains)) {
                var pulse = Tile(shelf, x + 1, 10, 40, 40, 7, "#9A5B27");
                pulse.IsHitTestVisible = false;
                pulse.BeginAnimation(OpacityProperty, new DoubleAnimation(.35, 1, TimeSpan.FromMilliseconds(500)) {
                    AutoReverse = true, RepeatBehavior = new RepeatBehavior(3), FillBehavior = FillBehavior.Stop
                });
            }
            if (active) {
                var highlight = Tile(shelf, x + 1, 10, 40, 40, 7, "#684047");
                highlight.IsHitTestVisible = false;
                highlight.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(135)));
            }
            ImageSource img;
            if (!images.TryGetValue(row.file,out img)) {
                img = AppIcon(row.file);
                if (images.Count > 120) images.Clear();
                images[row.file] = img;
            }
            UIElement pic = img == null ? (UIElement)Symbol("\uE737",White) : new Image { Source=img, Width=30, Height=30, SnapsToDevicePixels=true };
            RenderOptions.SetBitmapScalingMode(pic,BitmapScalingMode.HighQuality);
            Border cell = null;
            cell = DockButton(x, row.name, pic, () => {
                ClearPreview();
                if (app.handles.Count == 0 || (Keyboard.Modifiers == ModifierKeys.Shift && File.Exists(app.file))) Launch(app.file);
                else if (app.handles.Count == 1) Switch(app.handles[0],true);
                else Preview(app, cell, 0);
            });
            BindTask(cell, app, rows.IndexOf(app));
            cell.MouseRightButtonUp += (o,e) => { e.Handled=true; Picker(app); };
            if (app.handles.Count > 1) {
                var count = Tile(shelf, x + 25, 8, 17, 16, 8, "#444956");
                count.IsHitTestVisible = false;
                count.Child = new TextBlock {
                    Text = app.handles.Count > 9 ? "9+" : app.handles.Count.ToString(),
                    Foreground = Brushes.White, FontSize = 10, FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                };
            }
            if (row.handles.Count > 0) {
                double width = active ? 32 : 6;
                var mark = Tile(shelf, x + (42 - width) / 2, 46, width, 3, 1.5, active ? "#FFADB9" : "#B2B5BC");
                mark.IsHitTestVisible = false;
                if (active) {
                    var grow = new ScaleTransform();
                    mark.RenderTransformOrigin = new System.Windows.Point(.5, .5);
                    mark.RenderTransform = grow;
                    grow.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(.2, 1, TimeSpan.FromMilliseconds(150)) {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    });
                }
            }
            x += 42;
        }
        if (overflow) {
            x += (pageSize - visible.Count) * 42;
            DockButton(x, "More apps", Symbol("\uE76C", Gray), () => {
                page = page == lastPage ? 0 : page + 1;
                RenderTasks();
            });
            x += 42;
        }
        StatusArea(x);
    }
    void LoadPins() {
        string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string shared = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
        if (File.Exists(pinPath)) pins.AddRange(File.ReadAllLines(pinPath).Where(File.Exists));
        else {
            pins.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"));
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
            if (Directory.Exists(folder)) pins.AddRange(Directory.GetFiles(folder,"*.lnk").Where(f => !f.EndsWith("File Explorer.lnk")));
            foreach (string n in new[]{"Opera GX Browser","Spotify","Roblox Player","Roblox Studio","Visual Studio Code"}) {
                string f = Path.Combine(desk,n+".lnk");
                if (!File.Exists(f)) f = Path.Combine(shared,n+".lnk");
                if (File.Exists(f)) pins.Add(f);
            }
        }
        fixedItems = PinnedItems();
    }

    void BuildDock() {
        if (!secondary) LoadPins();
        dock.WindowStyle = WindowStyle.None;
        dock.AllowsTransparency = true;
        dock.Background = Brushes.Transparent;
        dock.ShowInTaskbar = false;
        dock.ShowActivated = false;
        dock.ResizeMode = ResizeMode.NoResize;
        dock.Topmost = true;
        shelf.Height = 55;
        dock.Content = new Viewbox { Child=shelf };
        dock.SourceInitialized += (o,e) => {
            IntPtr h = new WindowInteropHelper(dock).Handle;
            SetWindowLong(h,-20,GetWindowLong(h,-20) | 0x08000080);
        };
        dock.MouseRightButtonUp += (o,e) => MenuPopup();
    }
    sealed class Motion {
        public bool Leaving;
        public int Version;
        public readonly TranslateTransform Slide = new TranslateTransform();
    }

    readonly Motion upper = new Motion();
    readonly Motion lower = new Motion();

    void AnimatePanel(Window window, Motion motion, bool show) {
        bool visible = window.IsVisible;
        if (show ? visible && !motion.Leaving : !visible || motion.Leaving) return;
        int version = ++motion.Version;
        motion.Leaving = !show;
        var surface = window == dock ? shelf : expanded ? big : small;
        surface.RenderTransform = motion.Slide;
        double distance = window == dock ? 30 : -Math.Min(54, surface.Height);
        double start = visible ? motion.Slide.Y : distance;
        double opacity = visible ? window.Opacity : 0;
        var duration = TimeSpan.FromMilliseconds(show ? 205 : 235);
        var slide = new DoubleAnimation(start, show ? 0 : distance, duration) {
            EasingFunction = new CubicEase { EasingMode = show ? EasingMode.EaseOut : EasingMode.EaseInOut }
        };
        var fade = new DoubleAnimation(opacity, show ? 1 : 0, duration) {
            EasingFunction = new QuadraticEase { EasingMode = show ? EasingMode.EaseOut : EasingMode.EaseIn }
        };
        fade.Completed += (sender, args) => {
            if (motion.Version != version || !displays.Contains(this)) return;
            if (!show) {
                window.Hide();
                if (window == this && expanded) Expand(false);
            }
            motion.Leaving = false;
            window.BeginAnimation(OpacityProperty, null);
            motion.Slide.BeginAnimation(TranslateTransform.YProperty, null);
        };
        motion.Slide.BeginAnimation(TranslateTransform.YProperty, slide);
        window.BeginAnimation(OpacityProperty, fade);
        if (show && !visible) window.Show();
    }

    void UpdateDock() {
        if (trayUntil > 0) return;
        bool raised = preview != null || dragging || DateTime.UtcNow.Ticks < dockUntil || dock.IsMouseOver || menuOpen || settingsMenu.IsVisible;
        if (!dockOn || hidden || (!raised && !test && (!dockPinned && !desktop || full && Fullscreen()))) {
            AnimatePanel(dock, lower, false);
            return;
        }
        if (!dock.IsVisible || tick % 3 == 0 || test || signature == "" || lastForeground != GetForegroundWindow()) RenderTasks();
        var currentTime = DateTime.Now;
        digital.Text = currentTime.ToString("HH:mm");
        dockDate.Text = currentTime.ToString("dd MMM yyyy");
        var b = screen.Bounds;
        var matrix = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
        double scale = Math.Min(1,b.Width*matrix.M11*.96/shelf.Width);
        dock.Width = shelf.Width*scale;
        dock.Height = shelf.Height*scale;
        dock.Left = Math.Round((b.Left+b.Width*.5)*matrix.M11-dock.Width*.5);
        double bottom = b.Bottom;
        if (!replace || !guarded) {
            foreach (var h in Bars()) {
                RectI r;
                if (GetWindowRect(h,out r) && r.left < b.Right && r.right > b.Left && r.bottom >= b.Bottom && r.top >= b.Top)
                    bottom = Math.Min(bottom,b.Bottom-(r.bottom-r.top));
            }
        }
        dock.Top = Math.Floor(bottom*matrix.M22-dock.Height-6);
        AnimatePanel(dock, lower, true);
    }
    void Edge(D.Point cursor) {
        if (screen == null) return;
        if (hidden) {
            AnimatePanel(this, upper, false);
            return;
        }
        var b = screen.Bounds;
        bool inside = b.Contains(cursor);
        bool top = inside && cursor.Y < b.Top+6;
        bool bottom = inside && cursor.Y >= b.Bottom-9;
        if (top) {
            if (!IsVisible) Expand(false);
            AnimatePanel(this, upper, true);
            topUntil = DateTime.UtcNow.AddMilliseconds(450).Ticks;
        } else if (IsVisible) {
            if ((!test && IsMouseOver) || IsMouseCaptureWithin || settingsMenu.IsVisible || (expanded && pinned)) {
                if (upper.Leaving) AnimatePanel(this, upper, true);
                topUntil = DateTime.UtcNow.AddMilliseconds(280).Ticks;
            } else if (DateTime.UtcNow.Ticks >= topUntil) {
                AnimatePanel(this, upper, false);
            }
        }
        CheckPreview();
        if (trayUntil == 0 && (bottom || dock.IsMouseOver)) {
            if (bottom && guarded && replace && dockOn && !test && !dock.IsVisible) Native(false);
            dockUntil = DateTime.UtcNow.AddMilliseconds(1250).Ticks;
            if (!dock.IsVisible || lower.Leaving) UpdateDock();
        }
    }
    Window apps;
    Window PopupWindow(string heading, double w, double h, out Canvas content) {
        content = new Canvas { Width=w, Height=h, Background=Paint("#13151C") };
        var win = new Window { Title=heading, WindowStyle=WindowStyle.None, ResizeMode=ResizeMode.NoResize,
            Background=Brushes.Transparent, AllowsTransparency=true, ShowInTaskbar=true, Width=w, Height=h,
            Content=new Border { Background=Paint("#13151C"), CornerRadius=new CornerRadius(22), Padding=new Thickness(14),
                Child=new Viewbox { Child=content } } };
        var b = screen.Bounds;
        double scale = Math.Min(1,Math.Min(b.Width*.94/w,b.Height*.88/h));
        win.Width=w*scale;
        win.Height=h*scale;
        win.Left=b.Left+(b.Width-win.Width)*.5;
        win.Top=b.Top+(b.Height-win.Height)*.5;
        Text(content,heading,16,10,20,White,true);
        var close = Text(content,"\uE8BB",w-32,15,16,Gray,false,Symbols);
        ActionOn(close,"Close",win.Close);
        content.MouseLeftButtonDown += (o,e) => { if (e.GetPosition((Canvas)o).Y < 48 && e.GetPosition((Canvas)o).X < w-55) win.DragMove(); };
        win.KeyDown += (o,e) => { if (e.Key == System.Windows.Input.Key.Escape) win.Close(); };
        return win;
    }
    static TextBox SearchField(Canvas c, double width) {
        return Place(c,new TextBox { Width=width, Height=42, Background=Paint("#282C38"), Foreground=Brushes.White, CaretBrush=Brushes.White,
            BorderThickness=new Thickness(0),FontSize=16,Padding=new Thickness(13,8,8,5) },16,55);
    }
    void ShowApps() {
        if (apps != null) { apps.WindowState=WindowState.Normal; apps.Activate(); return; }
        Canvas c;
        apps = PopupWindow("Applications",790,520,out c);
        apps.Closed += (o,e) => apps=null;
        var search = SearchField(c,758);
        search.ToolTip="Type an app name";
        var groups = new WrapPanel { Width=535 };
        Place(c,new ScrollViewer { Content=groups,Width=555,Height=390,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled },12,114);
        Tile(c,582,117,190,246,17,Panel);
        var wall = Text(c,"",600,131,33,White,true);
        Text(c,DateTime.Now.ToString("dddd, MMM d"),600,181,14,Gray);
        var stats = Text(c,"",600,218,15,Accent,true);
        stats.LineHeight=35;
        var pulse = new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
        Action update = () => {
            Sample();
            wall.Text=DateTime.Now.ToString("HH:mm:ss");
            stats.Text="CPU     "+readings[0].Text+"\nRAM    "+readings[1].Text+"\nGPU     "+readings[2].Text;
        };
        pulse.Tick += (o,e) => update();
        pulse.Start();
        update();
        apps.Closed += (o,e) => pulse.Stop();
        ActionOn(Text(c,"Windows Start",600,390,16,White),"Start menu",() => { apps.Close(); Key(91); });
        var paths = new List<string>();
        foreach (var folder in new[]{Environment.SpecialFolder.Programs,Environment.SpecialFolder.CommonPrograms,Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.CommonDesktopDirectory}) {
            try { paths.AddRange(Directory.GetFiles(Environment.GetFolderPath(folder),"*.lnk",folder.ToString().Contains("Programs") ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)); } catch { }
        }
        var files = paths.Where(p => !Path.GetFileName(p).ToLowerInvariant().Contains("uninstall")).GroupBy(p => Path.GetFileNameWithoutExtension(p)).Select(g => g.First()).OrderBy(Path.GetFileName).ToArray();
        Action draw = () => {
            groups.Children.Clear();
            foreach (var f in files.Where(p => Path.GetFileNameWithoutExtension(p).IndexOf(search.Text,StringComparison.OrdinalIgnoreCase)>=0)) {
                var file = f;
                var cell = new StackPanel { Width=105,Height=86,Cursor=Cursors.Hand,Background=Brushes.Transparent };
                ImageSource img;
                if (!images.TryGetValue(file,out img)) {
                    img=AppIcon(file);
                    if (images.Count<200) images[file]=img;
                }
                cell.Children.Add(new Image { Source=img,Width=32,Height=32,Margin=new Thickness(0,10,0,8) });
                cell.Children.Add(new TextBlock { Text=Path.GetFileNameWithoutExtension(file),TextAlignment=TextAlignment.Center,Foreground=Paint(White),TextTrimming=TextTrimming.CharacterEllipsis });
                cell.ToolTip=Path.GetFileNameWithoutExtension(file)+"  ·  Right-click to pin or unpin";
                cell.MouseLeftButtonUp += (o,e) => { apps.Close(); Launch(file); };
                cell.MouseRightButtonUp += (o,e) => { SetPin(file); cell.Opacity=.6; };
                groups.Children.Add(cell);
            }
        };
        search.TextChanged += (o,e) => draw();
        search.KeyDown += (o,e) => {
            if (e.Key != System.Windows.Input.Key.Enter) return;
            var file=files.FirstOrDefault(p => Path.GetFileNameWithoutExtension(p).IndexOf(search.Text,StringComparison.OrdinalIgnoreCase)>=0);
            if (file != null) { apps.Close(); Launch(file); }
        };
        apps.Show();
        search.Focus();
        draw();
    }
    static readonly List<Lorea> displays = new List<Lorea>();
    readonly bool secondary;
    static List<Item> taskSnapshot;
    static long snapshotUntil;

    void SyncDisplays() {
        var screens = F.Screen.AllScreens;
        var primary = F.Screen.PrimaryScreen;
        if (primary == null) return;
        monitor = primary.DeviceName;
        PositionHub();
        foreach (var other in displays.Where(d => d.secondary).ToArray()) {
            if (other.monitor == monitor || !screens.Any(s => s.DeviceName == other.monitor)) {
                displays.Remove(other);
                other.Close();
            } else {
                other.PositionHub();
            }
        }
        foreach (var s in screens) {
            if (displays.Any(d => d.monitor == s.DeviceName)) continue;
            var other = new Lorea(test, true) { monitor = s.DeviceName, gpu = gpu };
            other.TrayMenu();
            other.Show();
            other.Expand(false);
            other.Hide();
            other.dockUntil = DateTime.UtcNow.AddSeconds(8).Ticks;
            other.Refresh();
        }
    }

    void TrackEdges(D.Point cursor) {
        if (openMenu != null && !test) CheckPopup(cursor, F.Control.MouseButtons);
        foreach (var display in displays) display.Edge(cursor);
    }

    void RefreshAll() {
        if (tick % 10 == 0) SyncDisplays();
        foreach (var display in displays) display.Refresh();
    }

    void MenuPopup() {
        ClearPreview();
        settingsMenu.Open(F.Cursor.Position);
    }
    void Save() {
        try { File.WriteAllLines(settings, new[] { "All", full.ToString(), dockOn.ToString(), floating.ToString(), dockPinned.ToString(), replace.ToString(), localTasks.ToString() }); } catch { }
    }
    void Option(string name, bool value, Action action) {
        settingsMenu.Add(name, () => {
            action();
            Save();
            foreach (var display in displays) {
                display.PositionHub();
                display.Refresh();
            }
        }, value);
    }
    void TrayMenu() {
        var menu = settingsMenu = new PopupMenu();
        menu.Populate = () => {
            menu.Add("Lorea Assistant", ShowAssistant);
            menu.Add("Applications", ShowApps);
            menu.Add("Start menu", () => Key(91));
            menu.Add("System tray", RevealTray);
            menu.Add("Switch keyboard layout", () => Shortcut(32));
            menu.Add("Network settings", () => Launch("ms-settings:network-status"));
            menu.Add("Windows settings", () => Launch("ms-settings:"));
            menu.Add("Show or restore desktop", () => Shortcut(68));
            menu.Add("Open Task Manager", OpenTaskManager);
            menu.Divider();
            Option("Hide Windows taskbar",replace,() => { replace=!replace; if(guarded) Native(!replace || !dockOn); });
            Option("Show Lorea", !hidden, () => { hidden=!hidden; if(hidden) Native(true); });
            Option("Floating pill", floating, () => floating = !floating);
            Option("Show dock", dockOn, () => { dockOn=!dockOn; if(!dockOn) Native(true); });
            Option("Only apps on this display", localTasks, () => localTasks = !localTasks);
            Option("Keep dock visible", dockPinned, () => { dockPinned = !dockPinned; dockOn = true; });
            Option("Hide in fullscreen", full, () => full = !full);
            menu.Divider();
            string startup = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Lorea Desktop.lnk");
            Option("Start with Windows", File.Exists(startup), () => {
                try {
                    if (File.Exists(startup)) File.Delete(startup);
                    else {
                        dynamic link = shell.CreateShortcut(startup);
                        link.TargetPath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                        link.WorkingDirectory = Dir;
                        link.Save();
                        Marshal.ReleaseComObject(link);
                    }
                } catch { }
            });
            menu.Add("Exit Lorea", () => Application.Current.MainWindow.Close());
        };
        tray.MouseUp += (o,e) => { if (e.Button == F.MouseButtons.Right) MenuPopup(); };
        tray.Text = "Lorea  ·  Right-click for options";
        tray.Icon = D.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
        tray.DoubleClick += (o,e) => { hidden = false; Show(); Expand(true); topUntil = DateTime.UtcNow.AddSeconds(2).Ticks; };
        tray.Visible = !test && !secondary;
    }
    void Snap(FrameworkElement el, string file) {
        el.UpdateLayout();
        var output = new RenderTargetBitmap((int)Math.Ceiling(el.ActualWidth), (int)Math.Ceiling(el.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        output.Render(el);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(output));
        using (var f = File.Create(Path.Combine(Dir,file))) encoder.Save(f);
    }
    async void Start() {
        try {
            if (File.Exists(settings)) {
                var lines = File.ReadAllLines(settings);
                full = bool.Parse(lines[1]);
                dockOn = bool.Parse(lines[2]);
                floating = bool.Parse(lines[3]);
                dockPinned = bool.Parse(lines[4]);
                if (lines.Length > 5) replace = bool.Parse(lines[5]);
                if (lines.Length > 6) localTasks = bool.Parse(lines[6]);
            }
        } catch { }
        try { if (nvmlInit_v2() == 0) nvmlDeviceGetHandleByIndex_v2(0,out gpu); } catch { gpu = IntPtr.Zero; }
        TrayMenu();
        SyncDisplays();
        Expand(false);
        Refresh();
        if (test) {
            await Task.Delay(700);
            Snap(box,"compact.png");
            ShowAssistant();
            await Task.Delay(250);
            Snap((FrameworkElement)assistant.Content, "assistant.png");
            assistant.PreviewFixture();
            await Task.Delay(160);
            Snap((FrameworkElement)assistant.Content, "guide.png");
            assistant.Close();
            File.WriteAllText(Path.Combine(Dir, "speech.txt"), Companion.SpeechTest());
            Expand(true);
            await Task.Delay(1200);
            Sample();
            Snap(box,"expanded.png");
            Snap(shelf,"dock.png");
            string report = "App " + sourceId + " sessions " + levels.Count + " level " + appPercent.Text + "\r\nVolume " + volume + " GPU " + temperature + " Media " + (manager != null) + "\r\n";
            var sample = list.OrderByDescending(row => row.handles.Count).FirstOrDefault(row => row.handles.Count > 0);
            if (sample != null) {
                flashing.Add(sample.handles[0]);
                RenderTasks();
                flashing.Clear();
                RenderTasks();
                dock.UpdateLayout();
                await Task.Delay(120);
                Preview(sample, (Border)shelf.Children[1], 0);
                await Task.Delay(200);
                report += "Live thumbnails " + thumbnails.Count + " of " + Math.Min(sample.handles.Count, (int)((screen.Bounds.Width * .94 - 16) / 222)) + "\r\n";
                ClearPreview();
                localTasks = true;
                foreach (var display in displays) {
                    display.RenderTasks();
                    report += "Local windows " + display.list.SelectMany(row => row.handles).All(h => F.Screen.FromHandle(h).DeviceName == display.monitor) + "\r\n";
                }
                localTasks = false;
                foreach (var display in displays) display.RenderTasks();
            }
            foreach (var d in displays) {
                d.Expand(false);
                d.Hide();
                d.UpdateDock();
            }
            foreach (var d in displays) {
                var b = d.screen.Bounds;
                TrackEdges(new D.Point(b.Left + 2, b.Top));
                bool compact = d.IsVisible && !d.expanded && displays.Count(w => w.IsVisible) == 1;
                d.Expand(true);
                d.topUntil = 0;
                TrackEdges(new D.Point(b.Left + 30, b.Top + 320));
                await Task.Delay(110);
                report += "Notch slides " + (d.upper.Slide.Y < 0 && d.Opacity < 1) + " ";
                await Task.Delay(240);
                bool dismissed = !d.IsVisible && !d.expanded;
                d.dock.Hide();
                TrackEdges(new D.Point(b.Right - 2, b.Bottom - 1));
                if (d.secondary) {
                    Snap(d.shelf, "portrait.png");
                    d.page = 1;
                    d.RenderTasks();
                    Snap(d.shelf, "overflow.png");
                    d.page = 0;
                    d.RenderTasks();
                }
                bool both = displays.All(w => w.dock.IsVisible);
                report += b + " Compact " + compact + " Dismissed " + dismissed + " All docks " + both +
                    " Position " + d.dock.Left + "," + d.dock.Top + " Width " + d.dock.Width + "\r\n";
            }
            foreach (var d in displays) {
                var preview = d.settingsMenu;
                var origin = new D.Point(d.screen.Bounds.Left + 30, d.screen.Bounds.Top + 55);
                preview.Open(origin);
                await Task.Delay(130);
                if (!d.secondary) Snap((FrameworkElement)preview.Content, "settings-preview.png");
                CheckPopup(new D.Point((int)preview.Left + 24, (int)preview.Top + 20), F.MouseButtons.Left);
                report += "Inside stays " + preview.IsVisible;
                CheckPopup(new D.Point((int)(preview.Left + preview.Width) + 20, (int)preview.Top + 20), F.MouseButtons.Left);
                report += " Outside closes " + !preview.IsVisible;
                d.Picker(d.list.FirstOrDefault(row => row.key != "explorer" && row.handles.Count > 0) ?? d.list[0]);
                await Task.Delay(100);
                if (!d.secondary && openMenu != null) Snap((FrameworkElement)openMenu.Content, "app-preview.png");
                CheckPopup(new D.Point(-32000, -32000), F.MouseButtons.Left);
                await Task.Delay(100);
                report += " App dismissed " + (!d.menuOpen && openMenu == null) + "\r\n";
            }
            AnimatePanel(dock, lower, false);
            await Task.Delay(110);
            bool sliding = lower.Slide.Y > 0 && dock.Opacity < 1;
            AnimatePanel(dock, lower, true);
            await Task.Delay(350);
            report += "Dock slides " + sliding + " Reverses " + (dock.IsVisible && dock.Opacity == 1 && !lower.Leaving) + "\r\n";
            report += string.Join(" ", list.Select(row => row.key + "=" + row.handles.Count));
            File.WriteAllText(Path.Combine(Dir,"report.txt"),report);
            await Task.Delay(550);
            Close();
            return;
        }
        try {
            var guard=Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location,"/guard "+own) { UseShellExecute=false, CreateNoWindow=true });
            guarded = guard!=null && !guard.HasExited;
        } catch { }
        Hide();
        WatchShell();
        RegisterAssistant();
        if (Environment.GetCommandLineArgs().Contains("/assistant")) {
            ShowAssistant();
        }
        edges.Interval=TimeSpan.FromMilliseconds(40);
        edges.Tick += (o,e) => TrackEdges(F.Cursor.Position);
        edges.Start();
        dockUntil = DateTime.UtcNow.AddSeconds(8).Ticks;
        clock.Interval = TimeSpan.FromMilliseconds(250);
        clock.Tick += (o,e) => RefreshAll();
        clock.Start();
    }
    Lorea(bool testing, bool isSecondary = false) {
        secondary = isSecondary;
        displays.Add(this);
        test = testing;
        Title = "Lorea";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Width = 196; Height = 36;
        Background = Brushes.Transparent;
        Content = box;
        LayoutUI();
        BuildDock();
        MouseRightButtonUp += (o,e) => MenuPopup();
        MouseWheel += (o,e) => {
            double y = expanded ? e.GetPosition(big).Y : -1;
            if (y >= 47 && y <= 154) {
                e.Handled = true;
                AdjustApp(appValue + .02 * Math.Sign(e.Delta));
            } else Key((byte)(e.Delta > 0 ? 175 : 174));
        };
        Loaded += (o,e) => { if (settingsMenu == null) Start(); };
        Closed += (o,e) => {
            edges.Stop();
            if (!secondary) {
                if (assistant != null) assistant.Close();
                if (listener != IntPtr.Zero) UnregisterHotKey(listener, AssistKey);
            }
            if (listener != IntPtr.Zero) DeregisterShellHookWindow(listener);
            if (!secondary) {
                if (!test && guarded) Native(true);
                foreach (var other in displays.Where(d => d.secondary).ToArray()) other.Close();
            }
            displays.Remove(this);
            clock.Stop();
            if (apps != null) apps.Close();
            ClearPreview();
            dock.Close();
            tray.Visible = false;
            if (settingsMenu != null) settingsMenu.Close();
            tray.Dispose();
            if (!secondary && gpu != IntPtr.Zero) nvmlShutdown();
        };
    }
    [STAThread]
    static void Main(string[] args) {
        if (args.Length==2 && args[0]=="/guard") {
            try { using(var parent=Process.GetProcessById(int.Parse(args[1]))) parent.WaitForExit(); }
            catch { }
            Native(true);
            return;
        }
        if (args.Contains("/bars")) {
            File.WriteAllText(Path.Combine(Dir,"bars.txt"),string.Join(",",Bars().Select(h => IsWindowVisible(h))));
            return;
        }
        bool testing = args.Contains("/test");
        bool first;
        using (var mutex = new Mutex(true, testing ? "Lorea.Test" : "Lorea.Desktop", out first)) {
            if (!first) return;
            AppDomain.CurrentDomain.UnhandledException += (o,e) => File.WriteAllText(Path.Combine(Dir,"Lorea-error.txt"),e.ExceptionObject.ToString());
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            var lorea = new Lorea(testing);
            app.MainWindow = lorea;
            app.Run(lorea);

        }
    }
}
