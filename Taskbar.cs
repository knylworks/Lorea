using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using F = System.Windows.Forms;

partial class Lorea {
    [StructLayout(LayoutKind.Sequential)]
    struct Thumbnail {
        public uint flags;
        public RectI destination, source;
        public byte opacity;
        public int visible, client;
    }

    [DllImport("dwmapi")] static extern int DwmRegisterThumbnail(IntPtr host, IntPtr source, out IntPtr id);
    [DllImport("dwmapi")] static extern int DwmUnregisterThumbnail(IntPtr id);
    [DllImport("dwmapi")] static extern int DwmQueryThumbnailSourceSize(IntPtr id, out System.Drawing.Size size);
    [DllImport("dwmapi")] static extern int DwmUpdateThumbnailProperties(IntPtr id, ref Thumbnail properties);

    readonly List<IntPtr> thumbnails = new List<IntPtr>();
    Window preview;
    Border hovered;
    Item pending;
    long hoverAt, leaveAt;
    bool dragging;
    int page, pageSize;
    static long trayUntil;
    TextBlock speaker;
    Border volumeButton;

    static void Shortcut(byte code) {
        keybd_event(91, 0, 1, UIntPtr.Zero);
        Key(code);
        keybd_event(91, 0, 3, UIntPtr.Zero);
    }

    static void RevealTray() {
        foreach (var display in displays) {
            display.ClearPreview();
            display.dock.Hide();
        }
        trayUntil = DateTime.UtcNow.AddSeconds(6).Ticks;
        Native(true);
    }

    void ClearPreview() {
        pending = null;
        hovered = null;
        foreach (var id in thumbnails) DwmUnregisterThumbnail(id);
        thumbnails.Clear();
        if (preview != null) preview.Close();
        preview = null;
    }

    void CheckPreview() {
        if (pending == null) return;
        long now = DateTime.UtcNow.Ticks;
        if (openMenu != null || dragging || !dock.IsVisible || !dockOn || hidden) {
            ClearPreview();
            return;
        }
        if (hovered.IsMouseOver || (preview != null && preview.IsMouseOver)) {
            leaveAt = now + TimeSpan.TicksPerMillisecond * 260;
            if (preview == null && now >= hoverAt && F.Control.MouseButtons == F.MouseButtons.None)
                Preview(pending, hovered, 0);
        } else if (preview == null || now >= leaveAt) ClearPreview();
    }

    void AttachThumbnail(Window host, IntPtr target, Border slot) {
        IntPtr id;
        if (DwmRegisterThumbnail(new WindowInteropHelper(host).Handle, target, out id) != 0) return;
        thumbnails.Add(id);
        System.Drawing.Size size;
        if (DwmQueryThumbnailSourceSize(id, out size) != 0 || size.Width <= 0 || size.Height <= 0) return;
        var matrix = PresentationSource.FromVisual(host).CompositionTarget.TransformToDevice;
        var bounds = slot.TransformToAncestor(host).TransformBounds(new Rect(slot.RenderSize));
        bounds.Transform(matrix);
        double ratio = Math.Min(bounds.Width / size.Width, bounds.Height / size.Height);
        int w = (int)(size.Width * ratio), h = (int)(size.Height * ratio);
        int x = (int)(bounds.Left + (bounds.Width - w) / 2), y = (int)(bounds.Top + (bounds.Height - h) / 2);
        var props = new Thumbnail {
            flags = 13, visible = 1, opacity = 255,
            destination = new RectI { left = x, top = y, right = x + w, bottom = y + h }
        };
        if (DwmUpdateThumbnailProperties(id, ref props) == 0) slot.Child = null;
        else {
            thumbnails.Remove(id);
            DwmUnregisterThumbnail(id);
        }
    }

    void Preview(Item app, Border anchor, int start) {
        ClearPreview();
        if (!anchor.IsLoaded || app.handles.Count == 0) return;
        pending = app;
        hovered = anchor;
        leaveAt = DateTime.UtcNow.AddMilliseconds(400).Ticks;
        var matrix = PresentationSource.FromVisual(dock).CompositionTarget.TransformFromDevice;
        var bounds = screen.Bounds;
        double available = bounds.Width * matrix.M11 * .94;
        int count = Math.Max(1, (int)((available - 16) / 222));
        var targets = app.handles.Skip(start).Take(count).ToArray();
        bool more = app.handles.Count > count;
        var panel = new Canvas { Width = 16 + targets.Length * 222, Height = more ? 208 : 170 };
        var slots = new List<Border>();
        for (int i = 0; i < targets.Length; i++) {
            var h = targets[i];
            int x = 10 + i * 222;
            var card = Tile(panel, x, 9, 214, 152, 10, "#242631");
            var title = Text(panel, Caption(h), x + 10, 17, 12, White, true);
            title.Width = 168;
            title.IsHitTestVisible = false;
            var slot = Tile(panel, x + 7, 43, 200, 110, 6, "#13151C");
            slot.IsHitTestVisible = false;
            slot.Child = Symbol("\uE737", Gray);
            slots.Add(slot);
            card.Cursor = Cursors.Hand;
            card.MouseEnter += (o,e) => card.Background = Paint("#393D4B");
            card.MouseLeave += (o,e) => card.Background = Paint("#242631");
            card.MouseLeftButtonUp += (o,e) => { ClearPreview(); Switch(h, false); };
            var close = Tile(panel, x + 180, 12, 29, 28, 7, "#383944");
            close.Child = Symbol("\uE711", White);
            ((TextBlock)close.Child).FontSize = 12;
            ActionOn(close, "Close window", () => {
                ClearPreview();
                PostMessage(h, 16, IntPtr.Zero, IntPtr.Zero);
                taskSnapshot = null;
            });
        }
        if (more) {
            Text(panel, (start + 1) + " – " + (start + targets.Length) + " of " + app.handles.Count, 18, 175, 13, Gray);
            if (start > 0) ActionOn(Text(panel, "Previous", panel.Width - 148, 175, 13, Accent, true),
                "Previous windows", () => Preview(app, anchor, start - count));
            if (start + count < app.handles.Count) ActionOn(Text(panel, "Next", panel.Width - 65, 175, 13, Accent, true),
                "Next windows", () => Preview(app, anchor, start + count));
        }
        double scale = Math.Min(1, Math.Min(available / panel.Width, bounds.Height * matrix.M22 * .55 / panel.Height));
        var host = preview = new Window {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false,
            ShowInTaskbar = false, Topmost = true, Background = Paint("#16171E"),
            Width = panel.Width * scale, Height = panel.Height * scale, Content = new Viewbox { Child = panel }
        };
        double center = anchor.PointToScreen(new System.Windows.Point(anchor.ActualWidth / 2, 0)).X * matrix.M11;
        host.Left = Math.Max(bounds.Left * matrix.M11, Math.Min(center - host.Width / 2, bounds.Right * matrix.M11 - host.Width));
        host.Top = dock.Top - host.Height - 2;
        host.SourceInitialized += (o,e) => {
            var handle = new WindowInteropHelper(host).Handle;
            SetWindowLong(handle, -20, GetWindowLong(handle, -20) | 0x08000080);
        };
        host.Show();
        host.UpdateLayout();
        for (int i = 0; i < targets.Length; i++) AttachThumbnail(host, targets[i], slots[i]);
    }

    void BindTask(Border cell, Item app, int index) {
        FileHover(cell, app);
        if (app.handles.Count > 0) cell.ToolTip = null;
        cell.MouseEnter += (o,e) => {
            if (dragging || openMenu != null) return;
            ClearPreview();
            if (app.handles.Count == 0) return;
            hovered = cell;
            pending = app;
            hoverAt = DateTime.UtcNow.AddMilliseconds(350).Ticks;
        };
        cell.MouseDown += (o,e) => {
            ClearPreview();
            if (e.ChangedButton == MouseButton.Middle && File.Exists(app.file)) {
                e.Handled = true;
                Launch(app.file);
            }
        };
        if (!pins.Contains(app.file)) return;
        double start = 0;
        var move = new TranslateTransform();
        cell.RenderTransform = move;
        cell.PreviewMouseLeftButtonDown += (o,e) => {
            start = e.GetPosition(shelf).X;
            cell.CaptureMouse();
        };
        cell.MouseMove += (o,e) => {
            if (!cell.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
            double delta = e.GetPosition(shelf).X - start;
            if (!dragging && Math.Abs(delta) < SystemParameters.MinimumHorizontalDragDistance) return;
            dragging = true;
            System.Windows.Controls.Panel.SetZIndex(cell, 3);
            move.X = delta;
            cell.Background = Paint("#454957");
        };
        cell.LostMouseCapture += (o,e) => {
            dragging = false;
            move.X = 0;
            System.Windows.Controls.Panel.SetZIndex(cell, 0);
            cell.Background = Brushes.Transparent;
        };
        cell.PreviewMouseLeftButtonUp += (o,e) => {
            if (!cell.IsMouseCaptured) return;
            bool moved = dragging;
            int to = Math.Max(0, Math.Min(fixedItems.Count - 1, index + (int)Math.Round(move.X / 42)));
            cell.ReleaseMouseCapture();
            if (!moved) {
                if (!cell.IsMouseOver) e.Handled = true;
                return;
            }
            e.Handled = true;
            if (to == index || fixedItems.Count == 0) return;
            string other = fixedItems[to].file;
            int dest = pins.IndexOf(other);
            if (dest < 0 || !pins.Remove(app.file)) return;
            pins.Insert(dest, app.file);
            SavePins();
        };
    }

    void UpdateSpeaker() {
        if (speaker == null) return;
        speaker.Text = volume < 1 ? "\uE74F" : volume < 34 ? "\uE993" : volume < 67 ? "\uE994" : "\uE995";
        volumeButton.ToolTip = (volume < 0 ? "Muted" : "Volume " + volume + "%") + " · Quick Settings\nScroll for volume · Middle-click to mute";
    }

    void StatusArea(int x) {
        Tile(shelf, x + 2, 18, 1, 24, .5, "#45FFFFFF");
        DockButton(x + 5, "Show Windows tray temporarily", Symbol("\uE70E", Gray), RevealTray);
        speaker = Symbol("\uE995", White);
        volumeButton = DockButton(x + 45, "Quick Settings", speaker, () => Shortcut(65));
        volumeButton.MouseWheel += (o,e) => { Key((byte)(e.Delta > 0 ? 175 : 174)); e.Handled = true; };
        volumeButton.MouseDown += (o,e) => { if (e.ChangedButton == MouseButton.Middle) Key(173); };
        volumeButton.MouseRightButtonUp += (o,e) => { e.Handled = true; Launch("ms-settings:apps-volume"); };
        UpdateSpeaker();
        var clockFace = new Canvas { Width = 82, Height = 42 };
        digital = Text(clockFace, DateTime.Now.ToString("HH:mm"), 0, 1, 15, White, true, "Consolas");
        dockDate = Text(clockFace, DateTime.Now.ToString("dd MMM yyyy"), 0, 21, 11, "#CDD0DA", true);
        digital.Width = dockDate.Width = clockFace.Width;
        digital.TextAlignment = dockDate.TextAlignment = TextAlignment.Center;
        var dateButton = DockButton(x + 88, "Notifications and calendar", clockFace, () => Shortcut(78));
        dateButton.Width = clockFace.Width;
        var desktopButton = DockButton(x + 171, "Show or restore desktop", new Border {
            Width = 2, Height = 23, Background = Paint("#80FFFFFF"), CornerRadius = new CornerRadius(1)
        }, () => Shortcut(68));
        desktopButton.Width = 18;
    }
    [DllImport("user32")] static extern bool RegisterShellHookWindow(IntPtr handle);
    [DllImport("user32")] static extern bool DeregisterShellHookWindow(IntPtr handle);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string message);
    static readonly HashSet<IntPtr> flashing = new HashSet<IntPtr>();
    int shellMessage;
    IntPtr listener;
    static bool localTasks;

    void WatchShell() {
        listener = new WindowInteropHelper(this).Handle;
        shellMessage = RegisterWindowMessage("SHELLHOOK");
        if (shellMessage != 0 && RegisterShellHookWindow(listener))
            HwndSource.FromHwnd(listener).AddHook(ShellEvent);
    }

    IntPtr ShellEvent(IntPtr hwnd, int message, IntPtr code, IntPtr target, ref bool handled) {
        if (message != shellMessage) return IntPtr.Zero;
        switch (code.ToInt32()) {
            case 0x8006:
                if (target != GetForegroundWindow() && flashing.Add(target)) {
                    foreach (var display in displays) {
                        if (!display.dock.IsVisible && !display.Fullscreen())
                            display.dockUntil = DateTime.UtcNow.AddSeconds(3).Ticks;
                    }
                }
                break;
            case 2:
            case 4:
            case 0x8004:
                flashing.Remove(target);
                taskSnapshot = null;
                break;
            case 1:
                taskSnapshot = null;
                break;
        }
        return IntPtr.Zero;
    }

    List<Item> OnDisplay(List<Item> tasks) {
        if (!localTasks) return tasks;
        return tasks.Select(task => new Item {
            name = task.name, key = task.key, file = task.file,
            handles = task.handles.Where(h => F.Screen.FromHandle(h).DeviceName == monitor).ToList()
        }).Where(task => task.handles.Count > 0 || pins.Contains(task.file)).ToList();
    }

    void FileHover(Border cell, Item app) {
        if (app.handles.Count == 0) return;
        long activateAt = 0;
        cell.AllowDrop = true;
        cell.DragEnter += (o,e) => {
            ClearPreview();
            activateAt = DateTime.UtcNow.AddMilliseconds(550).Ticks;
            e.Effects = DragDropEffects.None;
            e.Handled = true;
        };
        cell.DragOver += (o,e) => {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            if (activateAt == 0 || DateTime.UtcNow.Ticks < activateAt) return;
            activateAt = 0;
            Switch(app.handles[0], false);
        };
    }
}
