using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Speech.Recognition;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using F = System.Windows.Forms;
using D = System.Drawing;

partial class Lorea {
    sealed partial class Companion {
        [DllImport("user32")] static extern short GetAsyncKeyState(int key);
        readonly DispatcherTimer controls = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
        readonly Grid capsule = new Grid { Height = 46 };
        readonly TextBlock status = new TextBlock {
            Foreground = Brushes.White, FontSize = 14, FontWeight = FontWeights.Medium,
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
        };
        readonly Border bubble = new Border {
            Background = Paint("#FA191B21"), BorderBrush = Paint("#423E4650"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(17), Margin = new Thickness(0, 7, 0, 0), Padding = new Thickness(15, 10, 15, 10),
            Visibility = Visibility.Collapsed
        };
        readonly TextBlock feedback = new TextBlock {
            Foreground = Paint(White), FontSize = 14, TextWrapping = TextWrapping.Wrap, MaxWidth = 360,
            MaxHeight = 102, TextTrimming = TextTrimming.CharacterEllipsis
        };
        readonly TextBox input = new TextBox {
            Foreground = Brushes.White, FontSize = 15, MaxLength = 1200, BorderThickness = new Thickness(0),
            Background = Brushes.Transparent, CaretBrush = Brushes.White, VerticalContentAlignment = VerticalAlignment.Center
        };
        readonly Border run = new Border(), voice = new Border(), orb = new Border();
        readonly ScaleTransform pulse = new ScaleTransform();
        readonly TextBlock hint = new TextBlock {
            Text = "Ask Lorea", Foreground = Paint("#ADB2C0"), FontSize = 15, IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Center
        };
        bool previousEscape, sharing, editing, suppress, guideOnly;
        long escapeTime;
        D.Point baseline;
        string recentGoal = "", recentResult = "";
        IntPtr lastApp;
        double level;
        Window ghost;
        double arrowX, arrowY;
        LiveSession guided;
        static void Label(Border button, string text) {
            ((TextBlock)button.Child).Text = text;
            button.ToolTip = text;
        }

        void BuildBar() {
            var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var outline = new Border {
                Background = new LinearGradientBrush(Color.FromRgb(36, 38, 45), Color.FromRgb(15, 16, 20), 90),
                BorderBrush = Paint("#49FFFFFF"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(24), Child = capsule, HorizontalAlignment = HorizontalAlignment.Center
            };
            stack.Children.Add(outline);
            bubble.Child = feedback;
            bubble.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(bubble);
            Content = stack;
            SizeToContent = SizeToContent.WidthAndHeight;
            SizeChanged += (o,e) => Position();
            capsule.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            capsule.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < 3; i++) capsule.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var glow = new RadialGradientBrush {
                GradientOrigin = new System.Windows.Point(.3, .18), Center = new System.Windows.Point(.48, .49), RadiusX = .57, RadiusY = .57
            };
            glow.GradientStops.Add(new GradientStop(Colors.White, 0));
            glow.GradientStops.Add(new GradientStop(Color.FromRgb(201, 244, 255), .28));
            glow.GradientStops.Add(new GradientStop(Color.FromRgb(88, 186, 255), .6));
            glow.GradientStops.Add(new GradientStop(Color.FromRgb(30, 91, 246), .83));
            glow.GradientStops.Add(new GradientStop(Color.FromRgb(167, 213, 255), 1));
            orb.Width = orb.Height = 32;
            orb.Background = glow;
            orb.CornerRadius = new CornerRadius(16);
            orb.RenderTransformOrigin = new System.Windows.Point(.5, .5);
            orb.RenderTransform = pulse;
            capsule.Children.Add(orb);
            ActionOn(orb, "Real-time voice · Right-click for options", BeginRealtime);
            var entry = new Grid { Background = Brushes.Transparent };
            Grid.SetColumn(entry, 1);
            capsule.Children.Add(entry);
            entry.Children.Add(input);
            entry.Children.Add(hint);
            entry.Children.Add(status);
            status.MouseLeftButtonUp += (o,e) => Edit();
            status.ToolTip = "Type a request · Right-click for options";
            AddKey(voice, 2, "\uE720", "Dictate a request", Listen);
            AddKey(run, 3, "\uE74A", "Send", Submit);
            AddKey(new Border(), 4, "\uE711", "Close · " + binding, Close);
            capsule.MouseRightButtonUp += (o,e) => Options();
            feedback.MouseLeftButtonUp += (o,e) => {
                if (localAnswer != null) { MessageBox.Show(this, localAnswer, "Lorea", MessageBoxButton.OK); return; }
                if (guided != null && result != null && result.Marks.Count > 1) { NextHint(); return; }
                if (result != null) MessageBox.Show(this, result.Answer, "Lorea", MessageBoxButton.OK);
            };
            feedback.MouseRightButtonUp += (o,e) => Options();
            input.TextChanged += (o,e) => {
                if (suppress) return;
                if (live != null) Redirect("Paused. Edit your request.");
                if (!listening) SetMode("", true);
                hint.Visibility = editing && input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            };
            PreviewKeyDown += (o,e) => {
                if (e.Key == System.Windows.Input.Key.Escape) {
                    e.Handled = true;
                    if (e.IsRepeat) return;
                    if (approving || resolving || tags.Count > 0 || listening) {
                        StopVoice();
                        CancelLocal();
                        SetMode("Ready", false);
                        Say("");
                    } else if (live != null) {
                        previousEscape = true;
                        escapeTime = DateTime.UtcNow.Ticks;
                        Redirect("Paused. Press Esc again to close.");
                    } else Close();
                } else if (e.Key == System.Windows.Input.Key.Enter) {
                    e.Handled = true;
                    if (!e.IsRepeat && editing && live == null && !listening) Submit();
                } else if (e.Key == System.Windows.Input.Key.F3) {
                    e.Handled = true;
                    if (!e.IsRepeat) BeginRealtime();
                } else if (e.Key == System.Windows.Input.Key.F2) {
                    e.Handled = true;
                    if (!e.IsRepeat) Listen();
                }
            };
            PreviewTextInput += (o,e) => {
                if (editing || listening || string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0])) return;
                e.Handled = true;
                Edit();
                input.Text = e.Text;
                input.CaretIndex = input.Text.Length;
            };
            controls.Tick += TrackControl;
            idleCaption.Tick += (o,e) => {
                idleCaption.Stop();
                if (!approving && !editing && live == null && !resolving) {
                    Say("");
                    ClearPointer();
                }
            };
            SetMode("Ask Lorea", false);
        }

        void Position() {
            if (!IsLoaded) return;
            var dpi = VisualTreeHelper.GetDpi(host);
            Left = Math.Round((area.Left + area.Width * .5) / dpi.DpiScaleX - ActualWidth * .5);
            Top = area.Top / dpi.DpiScaleY + (host.IsVisible ? host.Height + 9 : 14);
        }

        void AddKey(Border key, int column, string glyph, string tip, Action click) {
            key.Height = 32;
            key.Padding = new Thickness(8, 0, 8, 0);
            key.Margin = new Thickness(1, 0, column == 4 ? 7 : 1, 0);
            key.CornerRadius = new CornerRadius(16);
            key.Background = key == run ? Paint("#2677EC") : Brushes.Transparent;
            key.Child = new TextBlock {
                Text = glyph, FontFamily = new FontFamily(Symbols), FontSize = 14, Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
            };
            ActionOn(key, tip, click);
            Grid.SetColumn(key, column);
            capsule.Children.Add(key);
        }

        void SetMode(string text, bool edit, string accept = null) {
            editing = edit;
            status.Text = text;
            status.Visibility = edit ? Visibility.Collapsed : Visibility.Visible;
            status.Cursor = Cursors.Hand;
            input.Visibility = edit ? Visibility.Visible : Visibility.Collapsed;
            hint.Visibility = edit && input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            run.Visibility = edit || accept != null ? Visibility.Visible : Visibility.Collapsed;
            voice.Visibility = listening ? Visibility.Collapsed : Visibility.Visible;
            var label = (TextBlock)run.Child;
            label.FontFamily = new FontFamily(edit ? Symbols : "Segoe UI");
            label.FontSize = edit ? 15 : 13;
            Label(run, edit ? "\uE74A" : accept ?? "");
            if (edit) run.ToolTip = "Send";
            var dpi = VisualTreeHelper.GetDpi(host);
            double cap = area.Width / dpi.DpiScaleX * .93;
            feedback.MaxWidth = Math.Min(360, cap - 36);
            double width = Math.Min(cap, edit ? 438 : accept != null ? 362 : Math.Max(193, 130 + text.Length * 7.4));
            if (capsule.Width != width) {
                double from = capsule.ActualWidth > 0 ? capsule.ActualWidth : width;
                capsule.Width = width;
                capsule.BeginAnimation(WidthProperty, new DoubleAnimation(from, width, TimeSpan.FromMilliseconds(160)) {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop
                });
            }
        }

        void Say(string message) {
            feedback.Text = message;
            feedback.ToolTip = message;
            bubble.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
        }

        void Edit() {
            if (listening) StopVoice();
            if (approving || resolving || planning != null) CancelLocal();
            if (live != null) Redirect("Paused. Edit your request.");
            else Say("");
            ClearPointer();
            SetMode("", true);
            input.Focus();
            input.SelectAll();
        }

        void Submit() {
            if (approving) { ApproveLocal(); return; }
            if (live != null) { AdvanceLive(); return; }
            if (listening || !editing) return;
            if (string.IsNullOrWhiteSpace(input.Text)) { input.Focus(); return; }
            Say("");
            ClearPointer();
            if (guideOnly) {
                if (!TryLocal(Freefall.Normalize(input.Text))) Think(input.Text.Trim(), null, true);
            } else Execute();
        }

        void Options() {
            if (working) Redirect("Paused.");
            var menu = new PopupMenu { Width = 255 };
            menu.Add(realtime ? "Stop real-time voice" : "Real-time voice   F3", BeginRealtime);
            menu.Add("Show numbers", () => { if (live == null) TryLocal("show numbers"); });
            menu.Add("Type a request", Edit);
            menu.Add("Choose a window", ChooseWindow);
            menu.Add("Guide only", () => { StopVoice(); ResetView(); guideOnly = !guideOnly; Edit(); Say(guideOnly ? "Guide only · I’ll point without acting." : "Action mode"); }, guideOnly);
            menu.Add("One-shot dictation   F2", Listen);
            if (localAnswer != null) menu.Add("Read full answer", () => MessageBox.Show(this, localAnswer, "Lorea", MessageBoxButton.OK));
            if (guided != null && result != null && result.Marks.Count > 1) menu.Add("Next hint", NextHint);
            if (result != null) {
                menu.Add("Read answer aloud", ReadAloud);
                menu.Add("Full answer", () => MessageBox.Show(this, result.Answer, "Lorea", MessageBoxButton.OK));
            }
            menu.Divider();
            menu.Add("Reset session", Reset);
            menu.Add("Close", Close);
            menu.Dismiss = () => Dispatcher.BeginInvoke(new Action(menu.Close));
            menu.Open(F.Cursor.Position);
        }

        void ClearPointer() {
            guided = null;
            if (ghost != null) ghost.Close();
            ghost = null;
        }

        void PointAt(LiveSession session, int x, int y, string name) {
            RectI rect;
            if (!session.Bounds(out rect)) return;
            double px = rect.left + (rect.right - rect.left) * (double)x / session.Width;
            double py = rect.top + (rect.bottom - rect.top) * (double)y / session.Height;
            MovePointer(px, py, name);
        }

        public async System.Threading.Tasks.Task CheckPointer() {
            if (!host.test) return;
            var initial = F.Cursor.Position;
            double x = area.Left + area.Width * .45, y = area.Top + 125;
            MovePointer(x, y, "Lorea");
            await System.Threading.Tasks.Task.Delay(560);
            if (closed || ghost == null) return;
            var dpi = VisualTreeHelper.GetDpi(host);
            var h = new WindowInteropHelper(ghost).Handle;
            RectI rect;
            bool landed = GetWindowRect(h, out rect) && Math.Abs(rect.left + 2 * dpi.DpiScaleX - x) < 3 &&
                Math.Abs(rect.top + 2 * dpi.DpiScaleY - y) < 3;
            bool transparent = (GetWindowLong(h, -20) & 0x08000020) == 0x08000020;
            System.IO.File.WriteAllText(System.IO.Path.Combine(Dir, "cursor-report.txt"),
                "Landed " + landed + " Transparent " + transparent + " Pointer unchanged " + (F.Cursor.Position == initial));
            host.Snap((FrameworkElement)ghost.Content, "pointer.png");
            ClearPointer();
        }

        void MovePointer(double px, double py, string name) {
            var screen = F.Screen.FromPoint(new D.Point((int)px, (int)py)).Bounds;
            var dpi = VisualTreeHelper.GetDpi(host);
            bool flip = screen.Right - px < 180 * dpi.DpiScaleX;
            bool above = screen.Bottom - py < 57 * dpi.DpiScaleY;
            double offsetX = flip ? 170 : 2, offsetY = above ? 56 : 2;
            var surface = new Canvas { Width = 172, Height = 58 };
            var arrow = new System.Windows.Shapes.Path {
                Data = Geometry.Parse("M 0,0 L 5,24 L 10,16 L 17,24 L 21,20 L 14,13 L 24,10 Z"),
                Fill = Paint("#267CFF"), Stroke = Brushes.White, StrokeThickness = 1.6,
                StrokeLineJoin = PenLineJoin.Round, RenderTransform = new ScaleTransform(flip ? -1 : 1, above ? -1 : 1)
            };
            Place(surface, arrow, offsetX, offsetY);
            var tag = new Border {
                Background = Paint("#1869E7"), CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 4, 10, 4),
                Child = new TextBlock { Text = name, MaxWidth = 122, FontSize = 12, FontWeight = FontWeights.SemiBold,
                    Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis }
            };
            tag.Measure(new System.Windows.Size(145, 28));
            Place(surface, tag, flip ? 148 - tag.DesiredSize.Width : 23, above ? 3 : 29);
            double destX = px / dpi.DpiScaleX, destY = py / dpi.DpiScaleY;
            if (ghost == null) {
                arrowX = Left + ActualWidth / 2;
                arrowY = Top + 44;
                ghost = new Window {
                    WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = false, Topmost = true,
                    ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = Brushes.Transparent,
                    Width = 172, Height = 58, IsHitTestVisible = false
                };
                ghost.SourceInitialized += (o,e) => {
                    var h = new WindowInteropHelper(ghost).Handle;
                    SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x080000A0);
                };
            }
            var cursor = ghost;
            cursor.Content = surface;
            cursor.BeginAnimation(LeftProperty, null);
            cursor.BeginAnimation(TopProperty, null);
            cursor.Left = destX - offsetX;
            cursor.Top = destY - offsetY;
            var span = TimeSpan.FromMilliseconds(135);
            var easing = new CubicEase { EasingMode = EasingMode.EaseInOut };
            cursor.BeginAnimation(LeftProperty, new DoubleAnimation(arrowX - offsetX, cursor.Left, span) { EasingFunction = easing });
            cursor.BeginAnimation(TopProperty, new DoubleAnimation(arrowY - offsetY, cursor.Top, span) { EasingFunction = easing });
            tag.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(105)));
            arrowX = destX;
            arrowY = destY;
            cursor.Show();
        }

        void ChooseWindow() {
            if (listening) StopVoice();
            CancelLocal();
            if (live != null || ghost != null)
                Redirect("Choose the next window.");

            var menu = new PopupMenu { Width = 340 };
            int count = 0;
            foreach (var app in host.Tasks()) {
                foreach (var handle in app.handles) {
                    var h = handle;
                    if (!IsWindowVisible(h)) continue;
                    count++;
                    menu.Add(Caption(h), () => {
                        target = h;
                        Edit();
                        if (IsIconic(h)) ShowWindowAsync(h, 9);
                        Activate();
                        input.Focus();
                        Say("Window selected. Type “show numbers” or press F3 for voice.");
                    }, h == target);
                }
            }
            if (count == 0) { Say("Open an app first."); return; }
            menu.Dismiss = () => Dispatcher.BeginInvoke(new Action(menu.Close));
            menu.Open(F.Cursor.Position);
        }

        void Redirect(string message) {
            if (live != null) {
                recentGoal = live.Goal;
                lastApp = target;
                recentResult = "Paused after " + live.Count + " actions.";
            }
            ResetView();
            SetMode("", true);
            Say(message);
            input.Focus();
            input.SelectAll();
        }

        void TrackControl(object sender, EventArgs args) {
            CheckLocal();
            bool down = (GetAsyncKeyState(27) & 0x8000) != 0;
            if (down && !previousEscape) {
                long now = DateTime.UtcNow.Ticks;
                if (now - escapeTime < TimeSpan.TicksPerMillisecond * 750) { Close(); return; }
                escapeTime = now;
                if (live != null) Redirect("Paused. Change the request or press Esc again to close.");
                else if (listening || approving || resolving) { StopVoice(); CancelLocal(); Say(""); }
            }
            previousEscape = down;
            if (live != null && sharing && working) {
                var point = F.Cursor.Position;
                if (Math.Abs(point.X - baseline.X) + Math.Abs(point.Y - baseline.Y) > 24)
                    Redirect("Paused for mouse control. Edit the task or press Enter for a new preview.");
            }
            double wave = .5 + .5 * Math.Sin(DateTime.UtcNow.TimeOfDay.TotalMilliseconds / (working ? 140 : 340));
            double radius = listening ? .83 + level * .25 + wave * .1 : working ? .82 + .16 * wave : .96 + .04 * wave;
            pulse.ScaleX = pulse.ScaleY = radius;
        }

        void MonitorVoice(SpeechRecognitionEngine engine) {
            engine.AudioLevelUpdated += (o,e) => level = Math.Min(1, e.AudioLevel / 50.0);
        }

        void NextHint() {
            if (guided == null || result == null || result.Marks.Count == 0) return;
            var mark = result.Marks[guideIndex++ % result.Marks.Count];
            PointAt(guided, mark.X, mark.Y, mark.Label);
        }

        void Remember(LiveSession session, string answer) {
            recentGoal = session.Goal;
            recentResult = answer;
            lastApp = target;
        }

        string ContextFor(string request) {
            if (lastApp != target || string.IsNullOrEmpty(recentGoal) || request == recentGoal) return "";
            return "Earlier request: " + recentGoal + "\nEarlier result: " + recentResult +
                "\nUse this only as context. The new user instruction takes priority.\n";
        }
    }
}
