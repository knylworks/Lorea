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
        IntPtr target;
        readonly D.Point pointer;
        bool continuous, closed, listening;
        SpeechRecognitionEngine recognizer;
        SpeechSynthesizer narrator;
        Freefall.Guide result;
        int guideIndex;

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
            BuildBar();
            Loaded += (o,e) => {
                Position();
                controls.Start();
                Activate();
                Focus();
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
            };
            Closed += (o,e) => {
                closed = true;
                controls.Stop();
                StopLive();
                assistant = null;
                Silence();
                StopVoice();
                ClearPointer();
            };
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
            if (!closed) SetMode("Ask Lorea", false);
            if (recognizer == null) return;
            var previous = recognizer;
            recognizer = null;
            try { previous.RecognizeAsyncCancel(); previous.Dispose(); } catch { }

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
            if (live != null) return;
            if (listening) { StopVoice(); Say("Microphone off."); return; }
            ResetView();
            try {
                var language = SpeechRecognitionEngine.InstalledRecognizers().First(r => r.Culture.TwoLetterISOLanguageName == "en");
                var current = recognizer = new SpeechRecognitionEngine(language);
                current.LoadGrammar(VoiceGrammar(language));
                MonitorVoice(current);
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
                SetMode("Listening", false);
                Say("Listening locally. Say “Computer, next track” or “Computer, stop listening”.");
                current.RecognizeAsync(RecognizeMode.Multiple);
            } catch {
                StopVoice();
                Say("Voice commands unavailable. Check the default microphone and English speech pack.");
            }
        }

        void Listen() {
            if (live != null) Redirect("Paused for a new voice instruction.");
            if (listening) { StopVoice(); Say("Microphone off."); return; }
            ResetView();
            try {
                var installed = SpeechRecognitionEngine.InstalledRecognizers();
                var english = installed.FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == "en");
                if (english == null) {
                    Edit();
                    Say("Use Windows voice typing, then review the text before running it.");
                    Shortcut(72);
                    return;
                }
                var current = recognizer = new SpeechRecognitionEngine(english);
                current.LoadGrammar(new DictationGrammar());
                MonitorVoice(current);
                current.SetInputToDefaultAudioDevice();
                current.InitialSilenceTimeout = TimeSpan.FromSeconds(6);
                current.RecognizeCompleted += (o,e) => Dispatcher.BeginInvoke(new Action(() => {
                    if (closed || current != recognizer) return;
                    StopVoice();
                    if (e.Cancelled || e.Error != null || e.Result == null) Say("No speech detected. Try again or type your request.");
                    else {
                        input.Text = e.Result.Text;
                        SetMode("", true);
                        Say("");
                        input.Focus();
                    }
                }));
                listening = true;
                SetMode("Listening", false);
                Say("");
                current.RecognizeAsync(RecognizeMode.Single);
            } catch {
                StopVoice();
                Say("Speech unavailable. Use Windows voice typing with Win + H.");
                input.Focus();
            }
        }

        void ResetView() {
            StopLive();
            Silence();
            ClearPointer();
            result = null;
            SetMode("Ask Lorea", false);
            Say("");
        }

        void Reset() {
            StopVoice();
            ResetView();
            recentGoal = recentResult = "";
            suppress = true;
            input.Clear();
            suppress = false;
        }

        void Execute() { Execute(false); }

        void Execute(bool spoken) {
            if (live != null) return;
            if (listening && !spoken) return;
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
                    var under = WindowFromPoint(pointer);
                    int position = (pointer.X & 65535) | (pointer.Y << 16);
                    PostMessage(under, 0x20A, new IntPtr(wheel << 16), new IntPtr(position));
                };
            }
            if (action == null) {
                if (!spoken) LiveButton();
                return;
            }
            if (spoken && continuous) {
                Say("Listening locally · " + text + " · Say “Computer, stop listening” to finish.");
            } else {
                suppress = true;
                input.Clear();
                suppress = false;
                SetMode("Ready", false);
                Say("");
            }
            action();
        }

    }
}
