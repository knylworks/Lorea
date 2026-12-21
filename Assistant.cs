using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using D = System.Drawing;
using F = System.Windows.Forms;

partial class Lorea {
    [DllImport("user32")] static extern bool RegisterHotKey(IntPtr h, int id, uint modifiers, uint key);
    [DllImport("user32")] static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32")] static extern void mouse_event(uint flags, int x, int y, int data, UIntPtr extra);
    [DllImport("user32")] static extern IntPtr WindowFromPoint(D.Point point);
    [DllImport("user32")] static extern IntPtr GetAncestor(IntPtr h, uint flags);

    static Companion assistant;
    const int AssistKey = 4811;

    static string binding = "Use the lightning button";

    void RegisterAssistant() {
        var h = new WindowInteropHelper(this).Handle;
        if (RegisterHotKey(h, AssistKey, 0x4003, 90)) binding = "Ctrl + Alt + Z";
        else {
            tray.ShowBalloonTip(4000, "Lorea", "Shortcuts in use. Open Assistant from the notch.", F.ToolTipIcon.Info);
            return;
        }
        HwndSource.FromHwnd(h).AddHook((IntPtr hwnd, int message, IntPtr id, IntPtr data, ref bool handled) => {
            if (message == 0x312 && id.ToInt32() == AssistKey) {
                handled = true;
                if (assistant != null) assistant.Close();
                else {
                    var monitorHere = F.Screen.FromPoint(F.Cursor.Position).DeviceName;
                    (displays.Find(d => d.monitor == monitorHere) ?? this).ShowAssistant();
                }
            }
            return IntPtr.Zero;
        });
    }

    void ShowAssistant() {
        ClosePopup();
        ClearPreview();
        if (assistant != null) {
            assistant.Activate();
            return;
        }
        assistant = new Companion(this);
        assistant.Show();
        assistant.Activate();
    }

    sealed partial class Companion : Window {
        readonly Lorea host;
        readonly D.Rectangle area;
        readonly IntPtr target;
        readonly D.Point pointer;
        readonly Canvas panel = new Canvas { Width = 560 };
        readonly TextBox input;
        readonly TextBlock feedback;
        readonly Border voice, run, guide, handsFree;
        bool continuous;
        readonly Canvas canvas = new Canvas { Width = 524, Height = 276, Background = Paint("#090A0E") };
        readonly List<Window> badges = new List<Window>();
        SpeechRecognitionEngine recognizer;
        SpeechSynthesizer narrator;
        readonly Border speak;
        CancellationTokenSource operation;
        BitmapSource frame;
        Freefall.Mark next;
        IntPtr under;
        List<KeyValuePair<IntPtr, RectI>> targets;
        string question = "";
        bool closed, listening;
        int step;
        double scale;

        public Companion(Lorea owner) {
            host = owner;
            area = owner.screen.Bounds;
            pointer = F.Cursor.Position;
            target = GetForegroundWindow();
            Title = "Lorea Assistant";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            Content = new Viewbox { Stretch = Stretch.Uniform, Child = new Border {
                CornerRadius = new CornerRadius(22), Background = Paint("#FA111318"),
                BorderThickness = new Thickness(1), BorderBrush = Paint("#48505C"), Child = panel
            }};
            var light = Tile(panel, 20, 21, 9, 9, 5, Accent);
            light.BeginAnimation(OpacityProperty, new DoubleAnimation(.45, 1, TimeSpan.FromSeconds(1.5)) {
                AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever
            });
            Text(panel, "L O R E A", 38, 15, 14, White, true);
            Text(panel, "ASSISTANT", 123, 17, 11, Gray, true);
            handsFree = ButtonAt(213, 9, 121, "Hands-free", StartCommands, false, false);
            handsFree.ToolTip = "Listen for local commands beginning with Computer";
            Text(panel, owner.test ? "Ctrl + Alt + Z" : binding, 365, 16, 12, Gray).Width = 136;
            ButtonAt(510, 9, 34, "\uE711", Close, false, true).ToolTip = "Close and cancel";
            var field = Tile(panel, 16, 50, 528, 52, 15, "#242832");
            input = new TextBox {
                Background = Brushes.Transparent, Foreground = Brushes.White, CaretBrush = Paint(Accent),
                BorderThickness = new Thickness(0), FontSize = 17, MaxLength = 1200,
                VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(14, 0, 54, 0)
            };
            field.Child = input;
            voice = ButtonAt(497, 59, 36, "\uE720", Listen, false, true);
            voice.ToolTip = "Dictate one request with Windows speech recognition";
            feedback = Text(panel, "Try “open Discord”, “next track” or ask about this screen.", 21, 115, 13, Gray);
            feedback.Width = 516;
            feedback.Height = 40;
            feedback.TextWrapping = TextWrapping.Wrap;
            Place(panel, canvas, 18, 167);
            canvas.Visibility = Visibility.Collapsed;
            ButtonAt(17, 161, 92, "Reset", Reset, false, false);
            speak = ButtonAt(116, 161, 39, "\uE995", ReadAloud, false, true);
            speak.ToolTip = "Read the answer aloud or stop speaking";
            speak.Visibility = Visibility.Hidden;
            feedback.MouseLeftButtonUp += (o,e) => {
                if (live != null) return;
                if (result != null) MessageBox.Show(this, result.Answer, "Lorea", MessageBoxButton.OK, MessageBoxImage.Information);
            };
            guide = ButtonAt(248, 161, 145, "Preview screen", GuideButton, false, false);
            run = ButtonAt(401, 161, 142, "Run locally", Execute, true, false);
            liveButton = ButtonAt(161, 161, 80, "Live", LiveButton, false, false);
            liveButton.ToolTip = "Work through a task in the app you opened Lorea over";
            input.TextChanged += (o,e) => { if (frame != null || badges.Count > 0) ResetView(); };
            PreviewKeyDown += (o,e) => {
                if (e.Key == System.Windows.Input.Key.Escape) { Close(); return; }
                if (e.Key == System.Windows.Input.Key.Enter) {
                    e.Handled = true;
                    if (live == null && frame == null && operation == null && !listening) Execute();
                }
            };
            panel.MouseLeftButtonDown += (o,e) => {
                var pt = e.GetPosition(panel);
                if (pt.Y < 46 && pt.X < 205) DragMove();
            };
            Loaded += (o,e) => {
                var dpi = VisualTreeHelper.GetDpi(owner);
                scale = Math.Min(1, Math.Min(area.Width / dpi.DpiScaleX * .94 / 562, area.Height / dpi.DpiScaleY * .91 / 526));
                Resize(false);
                Activate();
                input.Focus();
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(165)));
            };
            Width = 562;
            Height = 216;
            Closed += (o,e) => {
                closed = true;
                StopLive();
                assistant = null;
                Silence();
                StopVoice();
                CancelGuide();
                ClearBadges();
            };
        }

        Border ButtonAt(double x, double y, double width, string title, Action action, bool primary, bool symbol) {
            var button = Tile(panel, x, y, width, 34, 11, primary ? Accent : "#303440");
            button.Child = new TextBlock {
                Text = title, Foreground = Paint(primary ? "#10241C" : White), FontSize = symbol ? 15 : 13,
                FontFamily = new FontFamily(symbol ? Symbols : "Segoe UI"), FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
            };
            ActionOn(button, title, action);
            return button;
        }

        static void Label(Border button, string text) {
            ((TextBlock)button.Child).Text = text;
            button.ToolTip = text;
        }

        void Resize(bool review) {
            var dpi = VisualTreeHelper.GetDpi(host);
            panel.Height = review ? 506 : 211;
            canvas.Visibility = review ? Visibility.Visible : Visibility.Collapsed;
            foreach (var button in panel.Children.OfType<Border>().Where(b => Canvas.GetTop(b) >= 160))
                Canvas.SetTop(button, review ? 455 : 161);
            Width = 562 * scale;
            Height = (panel.Height + 2) * scale;
            Left = (area.Left + area.Width * .5) / dpi.DpiScaleX - Width / 2;
            Top = area.Top / dpi.DpiScaleY + (area.Height / dpi.DpiScaleY - Height) * (review ? .5 : .8);
        }

        void Say(string message) {
            feedback.Text = message;
            feedback.ToolTip = message;
        }

        void Silence() {
            if (narrator == null) return;
            try { narrator.SpeakAsyncCancelAll(); narrator.Dispose(); } catch { }
            narrator = null;
        }

        void ReadAloud() {
            if (result == null) return;
            if (narrator != null && narrator.State == SynthesizerState.Speaking) { Silence(); return; }
            try {
                if (narrator == null) narrator = new SpeechSynthesizer();
                narrator.SpeakAsync(result.Answer);
            } catch { Say("Speech output unavailable. Click here to read the full answer."); }
        }

        public static string SpeechTest() {
            try {
                var english = SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == "en");
                if (english == null) return "Windows voice typing fallback";
                using (var engine = new SpeechRecognitionEngine(english)) {
                    engine.LoadGrammar(new DictationGrammar());
                    engine.UnloadAllGrammars();
                    engine.LoadGrammar(VoiceGrammar(english));
                    var result = engine.EmulateRecognize("computer next track");
                    if (result == null || result.Text != "computer next track") return "Voice grammar failed";
                    return english.Culture.Name + " dictation and command grammar passed";
                }
            } catch { return "Speech load failed"; }
        }

        void StopVoice() {
            listening = false;
            continuous = false;
            Label(handsFree, "Hands-free");
            handsFree.Background = Paint("#303440");
            if (recognizer == null) return;
            var previous = recognizer;
            recognizer = null;
            try { previous.RecognizeAsyncCancel(); previous.Dispose(); } catch { }
            voice.Background = Paint("#303440");
        }

        static Grammar VoiceGrammar(RecognizerInfo language) {
            var commands = new Choices("play pause", "next track", "previous track", "volume up", "volume down",
                "toggle mute", "show desktop", "task view", "open settings", "open notepad", "open calculator",
                "open downloads", "open task manager", "open apps", "stop listening", "close assistant");
            var grammar = new GrammarBuilder { Culture = language.Culture };
            grammar.Append("computer");
            grammar.Append(commands);
            return new Grammar(grammar);
        }

        void StartCommands() {
            if (live != null || operation != null) return;
            if (listening) { StopVoice(); Say("Microphone off."); return; }
            ResetView();
            try {
                var language = SpeechRecognitionEngine.InstalledRecognizers().First(r => r.Culture.TwoLetterISOLanguageName == "en");
                var current = recognizer = new SpeechRecognitionEngine(language);
                current.LoadGrammar(VoiceGrammar(language));
                current.SetInputToDefaultAudioDevice();
                current.SpeechRecognized += (o,e) => Dispatcher.BeginInvoke(new Action(() => {
                    if (closed || current != recognizer || e.Result.Confidence < .75f) return;
                    var command = e.Result.Text.Substring("computer ".Length).Trim().ToLowerInvariant();
                    if (command == "stop listening") { StopVoice(); Say("Microphone off."); return; }
                    if (command == "close assistant") { Close(); return; }
                    input.Text = command;
                    Execute(true);
                }));
                current.RecognizeCompleted += (o,e) => Dispatcher.BeginInvoke(new Action(() => {
                    if (current == recognizer) { StopVoice(); Say("Voice session ended."); }
                }));
                listening = continuous = true;
                handsFree.Background = Paint("#93394B");
                Label(handsFree, "Stop listening");
                Say("Listening locally. Say “Computer, next track” or “Computer, stop listening”.");
                current.RecognizeAsync(RecognizeMode.Multiple);
            } catch {
                StopVoice();
                Say("Voice commands unavailable. Check the default microphone and English speech pack.");
            }
        }

        void Listen() {
            if (live != null) return;
            if (operation != null) return;
            if (listening) { StopVoice(); Say("Microphone off."); return; }
            ResetView();
            try {
                var installed = SpeechRecognitionEngine.InstalledRecognizers();
                var english = installed.FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == "en");
                if (english == null) {
                    input.Focus();
                    Say("Use Windows voice typing, then review the text before running it.");
                    Shortcut(72);
                    return;
                }
                var current = recognizer = new SpeechRecognitionEngine(english);
                current.LoadGrammar(new DictationGrammar());
                current.SetInputToDefaultAudioDevice();
                current.InitialSilenceTimeout = TimeSpan.FromSeconds(6);
                current.RecognizeCompleted += (o,e) => Dispatcher.BeginInvoke(new Action(() => {
                    if (closed || current != recognizer) return;
                    StopVoice();
                    if (e.Cancelled || e.Error != null || e.Result == null) Say("No speech detected. Try again or type your request.");
                    else {
                        input.Text = e.Result.Text;
                        Say("Review the text, then choose Run locally or Preview screen.");
                        input.Focus();
                    }
                }));
                listening = true;
                voice.Background = Paint("#A13C55");
                Say("Listening for one request. Tap the microphone to cancel.");
                current.RecognizeAsync(RecognizeMode.Single);
            } catch {
                StopVoice();
                Say("Speech unavailable. Use Windows voice typing with Win + H.");
                input.Focus();
            }
        }

        void CancelGuide() {
            if (operation != null) operation.Cancel();
            operation = null;
            input.IsReadOnly = false;
        }

        void ClearBadges() {
            foreach (var badge in badges) badge.Close();
            badges.Clear();
        }

        void ResetView() {
            StopLive();
            Silence();
            result = null;
            targets = null;
            speak.Visibility = Visibility.Hidden;
            ClearBadges();
            CancelGuide();
            frame = null;
            next = null;
            step = 0;
            question = "";
            canvas.Children.Clear();
            Label(guide, "Preview screen");
            Label(run, "Run locally");
            Resize(false);
        }

        void Reset() {
            StopVoice();
            ResetView();
            input.Clear();
            Say("Type a command or use the microphone. Screen sharing is off.");
            input.Focus();
        }

        void Execute() { Execute(false); }

        void Execute(bool spoken) {
            if (live != null) { AdvanceLive(); return; }
            if ((listening && !spoken) || operation != null) return;
            if (frame != null) {
                if (next != null) ApplyClick();
                else if (canvas.Tag as string == "ready") SendFrame();
                else ShowMarks();
                return;
            }
            var text = Freefall.Normalize(input.Text);
            Action action = null;
            switch (text) {
                case "play": case "pause": case "play pause": action = () => host.Media(179); break;
                case "next track": case "next song": action = () => host.Media(176); break;
                case "previous track": action = () => host.Media(177); break;
                case "volume up": action = () => Lorea.Key(175); break;
                case "volume down": action = () => Lorea.Key(174); break;
                case "toggle mute": action = () => Lorea.Key(173); break;
                case "show desktop": action = () => Shortcut(68); break;
                case "task view": action = () => Shortcut(9); break;
                case "open task manager": action = host.OpenTaskManager; break;
                case "open settings": action = () => host.Launch("ms-settings:"); break;
                case "open downloads": action = () => host.Launch("shell:Downloads"); break;
                case "open notepad": action = () => host.Launch(Path.Combine(Environment.SystemDirectory, "notepad.exe")); break;
                case "open calculator": action = () => host.Launch(Path.Combine(Environment.SystemDirectory, "calc.exe")); break;
                case "open apps": action = host.ShowApps; break;
            }
            if (action == null && target != IntPtr.Zero) {
                var appTarget = host.Tasks().FirstOrDefault(row => row.handles.Contains(target));
                if (appTarget != null) {
                    if (text == "minimize window") action = () => ShowWindowAsync(target, 6);
                    if (text == "maximize window") action = () => ShowWindowAsync(target, 3);
                    if (text == "restore window") action = () => ShowWindowAsync(target, 9);
                    if (new[] { "chrome", "msedge", "opera", "firefox", "brave" }.Contains(appTarget.key)) {
                        string keys;
                        if (Freefall.BrowserKeys.TryGetValue(text, out keys)) action = () => {
                            SetForegroundWindow(target);
                            if (GetForegroundWindow() == target) F.SendKeys.SendWait(keys);
                        };
                    }
                }
            }
            string app = Freefall.AppName(text);
            if (action == null && app.Length > 0) {
                var item = host.Tasks().FirstOrDefault(i => i.key == app || i.name.ToLowerInvariant() == app);
                if (item != null) action = () => {
                    if (item.handles.Count > 0) host.Switch(item.handles[0], false);
                    else host.Launch(item.file);
                };
            }
            int wheel = Freefall.Wheel(text);
            if (action == null && wheel != 0 && target != IntPtr.Zero && area.Contains(pointer)) {
                action = () => {
                    if (GetAncestor(WindowFromPoint(pointer), 2) != target) return;
                    F.Cursor.Position = pointer;
                    mouse_event(0x800, 0, 0, wheel, UIntPtr.Zero);
                };
            }
            if (action == null) {
                Say("Try an open or pinned app name. For other requests, choose Preview screen.");
                return;
            }
            if (spoken && continuous) {
                Say("Listening locally · " + text + " · Say “Computer, stop listening” to finish.");
            } else Close();
            action();
        }

        Freefall.Guide result;
        long received;
        double fit, leftInset, topInset;

        public void PreviewFixture() {
            Resize(true);
            Text(canvas, "Example window", 18, 18, 14, Gray);
            var sample = Tile(canvas, 198, 117, 128, 42, 10, "#313C50");
            sample.Child = new TextBlock {
                Text = "Continue", Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, FontSize = 15
            };
            AddMarker(new Freefall.Mark { Number = 1, Label = "Continue" }, 262, 138);
            input.Text = "Where is Continue?";
            Say("Click Continue in the center of the window.");
            speak.Visibility = Visibility.Visible;
            Label(run, "Review click");
            Label(guide, "Show hints");
        }

        async void PreviewScreen() {
            if (operation != null || listening || live != null) return;
            Silence();
            speak.Visibility = Visibility.Hidden;
            if (string.IsNullOrWhiteSpace(input.Text)) { Say("First type a question about this display."); return; }
            ClearBadges();
            next = null;
            result = null;
            canvas.Children.Clear();
            Hide();
            await Task.Delay(220);
            if (closed) return;
            try {
                using (var bitmap = new D.Bitmap(area.Width, area.Height))
                using (var graphics = D.Graphics.FromImage(bitmap)) {
                    graphics.CopyFromScreen(area.Location, D.Point.Empty, area.Size);
                    var handle = bitmap.GetHbitmap();
                    try {
                        frame = Imaging.CreateBitmapSourceFromHBitmap(handle, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        frame.Freeze();
                    } finally { DeleteObject(handle); }
                }
                targets = new List<KeyValuePair<IntPtr, RectI>>();
                var allowed = new HashSet<IntPtr>(host.Tasks().SelectMany(row => row.handles));
                EnumWindows((h, state) => {
                    RectI bounds;
                    if (allowed.Contains(h) && !IsIconic(h) && GetWindowRect(h, out bounds))
                        targets.Add(new KeyValuePair<IntPtr, RectI>(h, bounds));
                    return true;
                }, IntPtr.Zero);
                fit = Math.Min(canvas.Width / area.Width, canvas.Height / area.Height);
                leftInset = (canvas.Width - area.Width * fit) / 2;
                topInset = (canvas.Height - area.Height * fit) / 2;
                Place(canvas, new Image { Source = frame, Width = area.Width * fit, Height = area.Height * fit }, leftInset, topInset);
                canvas.Tag = "ready";
                Resize(true);
                Label(run, "Send to Codex");
                Label(guide, "Recapture");
                Say("Review this display. Send shares this image and your request with OpenAI via Codex. Reset discards it.");
            } catch {
                ResetView();
                Say("Could not capture this display. Try again.");
            } finally {
                if (!closed) { Show(); Activate(); }
            }
        }

        [DllImport("gdi32")] static extern bool DeleteObject(IntPtr handle);

        async void SendFrame() {
            if (operation != null || frame == null) return;
            var source = operation = new CancellationTokenSource();
            input.IsReadOnly = true;
            Label(run, "Working...");
            Say("Checking this screen with Codex. Reset stops the request.");
            try {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(frame));
                byte[] data;
                using (var stream = new MemoryStream()) {
                    encoder.Save(stream);
                    data = stream.ToArray();
                }
                string prompt = input.Text.Trim();
                if (question != prompt) step = 0;
                question = prompt;
                if (step > 0) prompt += "\nI completed " + step + " approved clicks. Check this new screen for the next step.";
                var token = source.Token;
                var answer = await Task.Run(() => Freefall.Ask(data, area.Width, area.Height, prompt, token));
                if (closed || operation != source) return;
                result = answer;
                speak.Visibility = Visibility.Visible;
                received = DateTime.UtcNow.Ticks;
                canvas.Tag = "answered";
                Say(result.Answer);
                foreach (var mark in result.Marks) {
                    AddMarker(mark, leftInset + mark.X * fit, topInset + mark.Y * fit);
                }
                next = result.Marks.OrderBy(m => m.Number).FirstOrDefault();
                if (next != null) {
                    var point = new D.Point(area.Left + next.X, area.Top + next.Y);
                    under = targets.FirstOrDefault(pair => {
                        RectI r = pair.Value;
                        return r.left <= point.X && r.right > point.X && r.top <= point.Y && r.bottom > point.Y;
                    }).Key;
                    Label(run, "Review click");
                    Label(guide, "Show hints");
                } else {
                    Label(run, "Read answer");
                    Label(guide, "Recapture");
                }
            } catch (Exception ex) {
                if (!closed && operation == source) {
                    Say(ex.Message);
                    Label(run, "Send to Codex");
                }
            } finally {
                if (operation == source) {
                    operation = null;
                    input.IsReadOnly = false;
                }
                source.Dispose();
            }
        }

        void AddMarker(Freefall.Mark mark, double x, double y) {
            var ring = Tile(canvas, x - 9, y - 9, 18, 18, 9, "Transparent");
            ring.BorderThickness = new Thickness(1.5);
            ring.BorderBrush = Paint(Accent);
            var dot = Tile(canvas, x > canvas.Width - 34 ? x - 30 : x + 10, y < 30 ? y + 8 : y - 28, 20, 20, 10, Accent);
            dot.Child = Number(mark);
            dot.ToolTip = mark.Label;
        }

        static TextBlock Number(Freefall.Mark mark) {
            return new TextBlock {
                Text = mark.Number.ToString(), Foreground = Paint("#112D22"), FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
            };
        }

        void GuideButton() {
            if (live != null) { Reset(); return; }
            if (next != null) ShowMarks();
            else PreviewScreen();
        }

        void ShowMarks() {
            if (result == null) return;
            if (result.Marks.Count == 0 || canvas.Tag as string == "hints") {
                MessageBox.Show(this, result.Answer, "Lorea", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            ClearBadges();
            Resize(false);
            var dpi = VisualTreeHelper.GetDpi(host);
            foreach (var mark in result.Marks) {
                var circle = new Border {
                    Child = Number(mark), Background = Paint(Accent), CornerRadius = new CornerRadius(15),
                    BorderThickness = new Thickness(2), BorderBrush = Paint("#142B23")
                };
                var badge = new Window {
                    WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false,
                    Topmost = true, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false,
                    Width = 30, Height = 30, Content = circle,
                    Left = (area.Left + mark.X) / dpi.DpiScaleX - 15,
                    Top = (area.Top + mark.Y) / dpi.DpiScaleY - 15
                };
                badge.SourceInitialized += (o,e) => {
                    var h = new WindowInteropHelper(badge).Handle;
                    SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x080000A0);
                };
                badge.Show();
                badge.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
                badges.Add(badge);
            }
            next = null;
            Label(guide, "Recapture");
            Label(run, "Read answer");
            canvas.Tag = "hints";
            Say(result.Answer);
        }

        async void ApplyClick() {
            var mark = next;
            if (mark == null || frame == null) return;
            Silence();
            var point = new D.Point(area.Left + mark.X, area.Top + mark.Y);
            if (MessageBox.Show(this, "Click marker " + mark.Number + " (" + mark.Label + ") once?\n\n" +
                result.Answer + "\n\nCheck the marked position before approving. Never approve a sensitive action.",
                "Lorea · Review click", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            if (closed || next != mark) return;
            Hide();
            await Task.Delay(180);
            if (closed) return;
            bool sent = false;
            try {
                var current = GetAncestor(WindowFromPoint(point), 2);
                int pid;
                GetWindowThreadProcessId(current, out pid);
                if (DateTime.UtcNow.Ticks - received > TimeSpan.FromSeconds(45).Ticks ||
                    current == IntPtr.Zero || current != under || pid == host.own || !Matches(point) ||
                    F.Control.MouseButtons != F.MouseButtons.None || F.Control.ModifierKeys != F.Keys.None) return;
                F.Cursor.Position = point;
                if (F.Cursor.Position != point || GetAncestor(WindowFromPoint(point), 2) != current) return;
                mouse_event(2, 0, 0, 0, UIntPtr.Zero);
                mouse_event(4, 0, 0, 0, UIntPtr.Zero);
                step++;
                sent = true;
            } catch { }
            finally {
                next = null;
                result = null;
                speak.Visibility = Visibility.Hidden;
                frame = null;
                canvas.Children.Clear();
                Resize(false);
                Label(guide, "Preview next");
                Label(run, "Run locally");
                Say(sent ? "Click sent. Check the result and preview the next step." : "Target changed or obscured. No click sent. Recapture the screen.");
                Show();
                Activate();
            }
        }

        bool Matches(D.Point point) {
            const int radius = 18;
            if (!area.Contains(point.X - radius, point.Y - radius) || !area.Contains(point.X + radius, point.Y + radius)) return false;
            var pixels = new byte[radius * radius * 16];
            var formatted = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            formatted.CopyPixels(new Int32Rect(next.X - radius, next.Y - radius, radius * 2, radius * 2), pixels, radius * 8, 0);
            using (var bitmap = new D.Bitmap(radius * 2, radius * 2))
            using (var graphics = D.Graphics.FromImage(bitmap)) {
                graphics.CopyFromScreen(point.X - radius, point.Y - radius, 0, 0, bitmap.Size);
                for (int y = 0; y < bitmap.Height; y++) {
                    for (int x = 0; x < bitmap.Width; x++) {
                        var color = bitmap.GetPixel(x, y);
                        int i = (y * bitmap.Width + x) * 4;
                        if (color.B != pixels[i] || color.G != pixels[i + 1] || color.R != pixels[i + 2]) return false;
                    }
                }
            }
            return true;
        }
    }
}
