using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Speech.Recognition;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using A = System.Windows.Automation;
using F = System.Windows.Forms;

partial class Lorea {
    internal static void CheckLocalSpeech() { Companion.SpeechCheck(); }

    internal sealed partial class LiveSession {
        internal sealed class Target {
            internal A.AutomationElement Element;
            internal Rect Bounds;
            internal string Name;
            internal A.ControlType Kind;
        }

        internal static string Words(string value) {
            return Regex.Replace(value.ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ").Trim();
        }

        A.AutomationElement localElement;
        Rect expectedRect;

        internal List<Target> Scan() {
            Check();
            var root = A.AutomationElement.FromHandle(window);
            var items = new List<Target>();
            var props = new A.CacheRequest();
            props.TreeScope = A.TreeScope.Element;
            foreach (var property in new[] {
                A.AutomationElement.NameProperty, A.AutomationElement.ControlTypeProperty,
                A.AutomationElement.BoundingRectangleProperty, A.AutomationElement.IsPasswordProperty,
                A.AutomationElement.IsEnabledProperty, A.AutomationElement.ProcessIdProperty,
                A.AutomationElement.IsOffscreenProperty
            }) props.Add(property);
            var roles = new[] { A.ControlType.TabItem, A.ControlType.Button, A.ControlType.MenuItem,
                A.ControlType.Hyperlink, A.ControlType.ListItem, A.ControlType.TreeItem, A.ControlType.Edit,
                A.ControlType.RadioButton, A.ControlType.CheckBox, A.ControlType.ComboBox };
            var kinds = new A.OrCondition(roles.Select(role => (A.Condition)new A.PropertyCondition(
                A.AutomationElement.ControlTypeProperty, role)).ToArray());
            var filter = new A.AndCondition(kinds, new A.PropertyCondition(A.AutomationElement.ProcessIdProperty, pid),
                new A.PropertyCondition(A.AutomationElement.IsOffscreenProperty, false));
            var outer = root.Current.BoundingRectangle;
            using (props.Activate()) {
                foreach (A.AutomationElement el in root.FindAll(A.TreeScope.Descendants, filter)) {
                    Stop.Token.ThrowIfCancellationRequested();
                    var info = el.Cached;
                    if (!info.IsEnabled || info.IsPassword || info.IsOffscreen || info.ProcessId != pid) continue;
                    var rect = info.BoundingRectangle;
                    string name = (info.Name ?? "").Trim();
                    if (rect.IsEmpty || rect.Width < 6 || rect.Height < 6 || !outer.IntersectsWith(rect)) continue;
                    if (name.Length == 0 && info.ControlType == A.ControlType.Edit) name = "Text field";
                    if (name.Length == 0 || name.Length > 150) continue;
                    items.Add(new Target { Element = el, Bounds = rect, Name = name, Kind = info.ControlType });
                    if (items.Count >= 160) break;
                }
            }
            return items.OrderBy(t => Math.Round(t.Bounds.Top / 10)).ThenBy(t => t.Bounds.Left).ToList();
        }

        internal static Target MatchTarget(List<Target> items, string phrase) {
            string key = Words(phrase);
            if (key.Length == 0) return null;
            var matches = items.Where(t => Words(t.Name) == key).ToArray();
            if (matches.Length == 0 && key.Length > 2)
                matches = items.Where(t => Words(t.Name).StartsWith(key + " ", StringComparison.Ordinal)).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }

        internal void Prepare(Target item, string draft) {
            Check();
            var info = item.Element.Current;
            if (info.IsOffscreen || info.ProcessId != pid || !info.IsEnabled || info.IsPassword ||
                info.BoundingRectangle != item.Bounds ||
                (info.Name.Trim() != item.Name && !(item.Kind == A.ControlType.Edit && info.Name.Trim() == "")))
                throw new InvalidOperationException("The control changed. Ask again.");
            var frame = A.AutomationElement.FromHandle(window).Current.BoundingRectangle;
            Width = (int)frame.Width;
            Height = (int)frame.Height;
            X = (int)(item.Bounds.Left + item.Bounds.Width / 2 - frame.Left);
            Y = (int)(item.Bounds.Top + item.Bounds.Height / 2 - frame.Top);
            expectedRect = item.Bounds;
            localElement = item.Element;
            Parse((draft == null ? "click " : "fill ") + X + " " + Y + " " + (draft ?? "target"));
        }

        internal void ScrollLocal(bool up) {
            Parse(up ? "scroll up" : "scroll down");
            Apply(false);
        }
    }

    sealed partial class Companion {
        static readonly string[] Numbers = ("zero one two three four five six seven eight nine ten eleven twelve " +
            "thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty").Split(' ').ToArray();
        readonly List<Window> tags = new List<Window>();
        List<LiveSession.Target> numbered;
        LiveSession local;
        bool approving, resolving;
        int generation;
        long tagsUntil, nextUpdate;
        bool updating;
        RectI taggedBounds;
        readonly DispatcherTimer idleCaption = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };

        static Grammar FastGrammar(RecognizerInfo language) {
            var fixedWords = new Choices("next track", "previous track", "play pause", "volume up", "volume down",
                "toggle mute", "show desktop", "task view", "open settings", "open notepad", "open calculator",
                "open downloads", "open task manager", "open apps", "show numbers", "hide numbers", "stop",
                "cancel", "stop listening", "close assistant", "next tab", "previous tab", "new tab", "zoom in",
                "zoom out", "go back", "go forward", "scroll down", "scroll up", "maximize window",
                "minimize window", "restore window", "refresh numbers");
            var numberedCommand = new GrammarBuilder { Culture = language.Culture };
            numberedCommand.Append(new Choices("select", "click", "point to", "show"));
            numberedCommand.Append(new Choices(Numbers.Skip(1).ToArray()));
            var options = new Choices();
            options.Add(fixedWords.ToGrammarBuilder());
            options.Add(numberedCommand);
            var grammar = new GrammarBuilder { Culture = language.Culture };
            grammar.Append("computer", 0, 1);
            grammar.Append(options);
            return new Grammar(grammar) { Name = "Instant" };
        }

        static void ConfigureSpeech(SpeechRecognitionEngine engine, RecognizerInfo english) {
            engine.LoadGrammar(FastGrammar(english));
            engine.LoadGrammar(new DictationGrammar { Name = "Free speech", Weight = .45f });
            var named = new GrammarBuilder { Culture = english.Culture };
            named.Append(new Choices("click", "point to", "select", "switch to", "open", "show me"));
            named.AppendDictation();
            engine.LoadGrammar(new Grammar(named) { Name = "Named" });
            engine.EndSilenceTimeout = TimeSpan.FromMilliseconds(180);
            engine.EndSilenceTimeoutAmbiguous = TimeSpan.FromMilliseconds(340);
        }

        public static void SpeechCheck() {
            var language = SpeechRecognitionEngine.InstalledRecognizers().First(r => r.Culture.TwoLetterISOLanguageName == "en");
            using (var engine = new SpeechRecognitionEngine(language)) {
                ConfigureSpeech(engine, language);
                foreach (var text in new[] { "show numbers", "select three", "computer next track", "stop listening" }) {
                    var result = engine.EmulateRecognize(text);
                    if (result == null) throw new InvalidOperationException("Grammar failed on " + text);
                    Console.WriteLine("Speech " + result.Text);
                }
            }
        }

        void BeginRealtime() {
            if (listening) { StopVoice(); CancelLocal(); Say(""); return; }
            if (live != null) Redirect("");
            ResetView();
            try {
                var english = SpeechRecognitionEngine.InstalledRecognizers().First(r => r.Culture.TwoLetterISOLanguageName == "en");
                var engine = recognizer = new SpeechRecognitionEngine(english);
                ConfigureSpeech(engine, english);
                MonitorVoice(engine);
                engine.SetInputToDefaultAudioDevice();
                engine.SpeechHypothesized += (o,e) => Dispatcher.BeginInvoke(new Action(() => {
                    if (closed || engine != recognizer || approving || resolving) return;
                    Say(e.Result.Text);
                    if (numbered == null) return;
                    var partial = Regex.Match(e.Result.Text.ToLowerInvariant(), @"(?:select|point to|click|show) (.+)$");
                    if (!partial.Success) return;
                    int index = Number(partial.Groups[1].Value);
                    if (index <= 0 || index > numbered.Count || index == hoverNumber || !tags[index - 1].IsVisible) return;
                    hoverNumber = index;
                    var item = numbered[index - 1];
                    MovePointer(item.Bounds.Left + item.Bounds.Width / 2, item.Bounds.Top + item.Bounds.Height / 2, item.Name);
                }));
                engine.SpeechRecognized += (o,e) => Dispatcher.BeginInvoke(new Action(() => {
                    if (closed || engine != recognizer) return;
                    ReceiveSpeech(e.Result);
                }));
                engine.RecognizeCompleted += (o,e) => Dispatcher.BeginInvoke(new Action(() => {
                    if (recognizer == engine) { StopVoice(); CancelLocal(); Say("Listening ended."); }
                }));
                listening = continuous = true;
                realtime = true;
                SetMode("Listening", false);
                ReadyLocal("Ask in your own words. Say “stop listening” to finish.");
                engine.RecognizeAsync(RecognizeMode.Multiple);
            } catch {
                StopVoice();
                Say("Check your English speech pack and default microphone. Typed commands are available.");
            }
        }

        void ReceiveSpeech(RecognitionResult recognized) {
            string text = Regex.Replace(recognized.Text.ToLowerInvariant(), @"^computer\s+", "").Trim();
            if (text == "stop listening" || text == "close assistant") {
                StopVoice();
                CancelLocal();
                Say("");
                if (text == "close assistant") Close();
                return;
            }
            if (text == "stop" || text == "cancel") { CancelLocal(); ReadyLocal("Stopped"); return; }
            if (approving || resolving) return;
            if (recognized.Confidence < .72f) { ReadyLocal("Please repeat that"); return; }
            if (guideOnly && !text.StartsWith("point to ") && !text.StartsWith("show ") && !text.StartsWith("select ") && !text.StartsWith("click ") && text != "hide numbers") {
                Think(recognized.Text, null, true);
                return;
            }
            input.Text = Regex.Replace(recognized.Text, @"^computer\s+", "", RegexOptions.IgnoreCase);
            Execute(true);
        }

        bool realtime;
        int hoverNumber;

        static int Number(string phrase) {
            int index;
            return int.TryParse(phrase, out index) ? index : Array.IndexOf(Numbers, phrase);
        }
        void ReadyLocal(string text) {
            if (closed) return;
            SetMode(listening ? "Listening" : "Ready", false);
            Say(text);
            idleCaption.Stop();
            idleCaption.Start();
        }

        void ClearNumbers() {
            foreach (var tag in tags) tag.Close();
            tags.Clear();
            numbered = null;
            hoverNumber = 0;
        }

        void CancelLocal() {
            generation++;
            localAnswer = null;
            reviewedStep = null;
            if (planning != null) {
                planning.Cancel();
                planning.Dispose();
                planning = null;
            }
            resolving = approving = false;
            if (local != null) local.Stop.Cancel();
            local = null;
            idleCaption.Stop();
            ClearNumbers();
            ClearPointer();
        }

        void PaintNumbers(List<LiveSession.Target> items) {
            ClearNumbers();
            numbered = items.Take(20).ToList();
            if (numbered.Count == 0) { ReadyLocal("No named controls in this window."); return; }
            GetWindowRect(target, out taggedBounds);
            var dpi = VisualTreeHelper.GetDpi(host);
            for (int i = 0; i < numbered.Count; i++) {
                var bounds = numbered[i].Bounds;
                var tag = new Window {
                    WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                    ShowActivated = false, Topmost = true, ShowInTaskbar = false, AllowsTransparency = true,
                    IsHitTestVisible = false, Background = Brushes.Transparent,
                    Width = 25, Height = 23,
                    Left = Math.Round((bounds.Left + Math.Min(11, bounds.Width / 2)) / dpi.DpiScaleX - 10),
                    Top = Math.Round((bounds.Top + Math.Min(8, bounds.Height / 2)) / dpi.DpiScaleY - 8),
                    Content = new Border {
                        Background = Paint("#1561DA"), BorderBrush = Brushes.White, BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(9), Child = new TextBlock {
                            Text = (i + 1).ToString(), Foreground = Brushes.White, FontSize = 12,
                            FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    }
                };
                tag.SourceInitialized += (o,e) => {
                    var h = new WindowInteropHelper(tag).Handle;
                    SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x080000A0);
                };
                tag.Show();
                tags.Add(tag);
            }
            tagsUntil = DateTime.UtcNow.AddSeconds(22).Ticks;
            nextUpdate = DateTime.UtcNow.AddSeconds(1).Ticks;
            ReadyLocal(listening ? "Say “select three” or “point to three”." : "Type “select 3” or “point to 3”.");
        }

        async void ScrollTarget(bool up) {
            CancelLocal();
            int version = generation;
            try {
                var session = local = new LiveSession(target, "scroll");
                await Task.Run(() => session.ScrollLocal(up), session.Stop.Token);
                if (!closed && version == generation) ReadyLocal(up ? "Scrolled up" : "Scrolled down");
            } catch (Exception ex) {
                if (!closed && version == generation) ReadyLocal(ex.Message);
            }
        }

        async void RefreshTags() {
            if (updating || numbered == null || local == null) return;
            var session = local;
            var previous = numbered;
            updating = true;
            try {
                var current = await Task.Run(() => session.Scan(), session.Stop.Token);
                if (closed || previous != numbered || local != session) return;
                for (int i = 0; i < previous.Count; i++) {
                    var old = previous[i];
                    var matches = current.Where(t => t.Name == old.Name && t.Kind == old.Kind).ToList();
                    var hit = matches.FirstOrDefault(t => old.Element.Equals(t.Element));
                    if (hit == null) {
                        tags[i].Hide();
                        continue;
                    }
                    if (old.Bounds != hit.Bounds || !tags[i].IsVisible) {
                        var dpi = VisualTreeHelper.GetDpi(host);
                        var bounds = hit.Bounds;
                        tags[i].Left = Math.Round((bounds.Left + Math.Min(11, bounds.Width / 2)) / dpi.DpiScaleX - 10);
                        tags[i].Top = Math.Round((bounds.Top + Math.Min(8, bounds.Height / 2)) / dpi.DpiScaleY - 8);
                        tags[i].Show();
                    }
                    previous[i] = hit;
                }
            } catch {
                if (previous == numbered) ClearNumbers();
            } finally {
                updating = false;
                nextUpdate = DateTime.UtcNow.AddSeconds(1).Ticks;
            }
        }

        void CheckLocal() {
            if (tags.Count > 0) {
                RectI bounds;
                if (DateTime.UtcNow.Ticks > tagsUntil || !GetWindowRect(target, out bounds) ||
                    !bounds.Equals(taggedBounds) || IsIconic(target)) {
                    ClearNumbers();
                    ClearPointer();
                } else if (!updating && DateTime.UtcNow.Ticks > nextUpdate) RefreshTags();
            }
            if (resolving && planning == null && Moved()) {
                CancelLocal();
                ReadyLocal("Paused for mouse control.");
            }
        }

        bool Moved() {
            var p = F.Cursor.Position;
            return Math.Abs(p.X - baseline.X) + Math.Abs(p.Y - baseline.Y) > 24;
        }

        bool TryLocal(string command) {
            var fill = Regex.Match(input.Text.Trim(), @"^(?:type|enter) (.{1,300}) into (?:the )?(.+)$", RegexOptions.IgnoreCase);
            if (fill.Success && !guideOnly && !listening) {
                LocalCommand("fill", fill.Groups[2].Value, null, fill.Groups[1].Value);
                return true;
            }
            if (command == "hide numbers" || command == "cancel" || command == "stop") {
                CancelLocal();
                ReadyLocal("");
                return true;
            }
            if (command == "show numbers" || command == "refresh numbers") {
                LocalCommand("numbers", "", null);
                return true;
            }
            var match = Regex.Match(command, @"^(point to|show me|show|where is|click|select|switch to|go to|find the|press)\s+(?:the\s+)?(.+?)\s*(?:\s+tab|\s+button)?$");
            if (!match.Success) return false;
            string verb = match.Groups[1].Value, phrase = match.Groups[2].Value;
            bool point = guideOnly || verb == "point to" || verb == "show" || verb == "show me" || verb == "where is" || verb == "find the";
            int index = Number(phrase);
            LiveSession.Target item = null;
            if (index > 0) {
                if (numbered == null || index > numbered.Count || !tags[index - 1].IsVisible) {
                    ReadyLocal("Say “show numbers” first.");
                    return true;
                }
                item = numbered[index - 1];
            }
            LocalCommand(point ? "point" : "select", phrase, item);
            return true;
        }

        async void LocalCommand(string verb, string phrase, LiveSession.Target selected, string draft = null) {
            CancelLocal();
            int version = generation;
            baseline = F.Cursor.Position;
            resolving = true;
            try {
                var session = local = new LiveSession(target, draft ?? phrase);
                var token = session.Stop.Token;
                SetMode("Finding", false);
                var lookup = Task.Run(() => {
                    var items = selected == null ? session.Scan() : null;
                    if (verb == "numbers") return items;
                    var item = selected ?? LiveSession.MatchTarget(items, phrase);
                    if (item == null) return items;
                    if (selected != null && (item.Element.Current.IsOffscreen || item.Element.Current.BoundingRectangle != item.Bounds))
                        throw new InvalidOperationException("Control moved. Show numbers again.");
                    if (verb != "point") session.Prepare(item, draft);
                    return new List<LiveSession.Target> { item };
                }, token);
                if (await Task.WhenAny(lookup, Task.Delay(2500, token)) != lookup) {
                    if (version == generation) { CancelLocal(); ReadyLocal("This window is slow to respond."); }
                    return;
                }
                var matches = await lookup;
                if (version != generation || closed) return;
                if (Moved()) { CancelLocal(); ReadyLocal("Paused."); return; }
                if (verb == "numbers" || matches.Count != 1 ||
                    (selected == null && LiveSession.MatchTarget(matches, phrase) == null)) {
                    resolving = false;
                    if (verb == "numbers") PaintNumbers(matches);
                    else Think(input.Text.Trim(), null, verb == "point");
                    return;
                }
                var hit = matches[0];
                var box = hit.Bounds;
                MovePointer(box.Left + box.Width / 2, box.Top + box.Height / 2, hit.Name);
                if (verb == "point") { resolving = false; ReadyLocal(hit.Name); return; }
                if (!session.Safe) {
                    resolving = false;
                    approving = true;
                    SetMode("Review", false, "Approve once");
                    Say(session.App + " · " + hit.Name + (draft == null ? "" : " · " + draft));
                    return;
                }
                await Task.Delay(45, token);
                if (version != generation || Moved()) {
                    if (version == generation) { CancelLocal(); ReadyLocal("Paused."); }
                    return;
                }
                await Task.Run(() => session.Apply(false), token);
                if (version == generation) ReadyLocal(hit.Name);
            } catch (Exception ex) {
                if (version == generation && !closed) ReadyLocal(ex.Message);
            } finally {
                if (version == generation) resolving = false;
            }
        }

        async void ApproveLocal() {
            if (!approving || (local == null && reviewedStep == null)) return;
            var session = local;
            if (session != null && session.Draft != null) {
                var answer = MessageBox.Show(this, session.App + " · " + session.Description + "\n\nEnter without submitting?\n\n" + session.Draft,
                    "Lorea · Check text", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
                if (answer != MessageBoxResult.Yes || local != session) return;
            }
            approving = false;
            int version = generation;
            SetMode("Working", false);
            try {
                var step = reviewedStep;
                reviewedStep = null;
                if (step != null) await step();
                else await Task.Run(() => session.Apply(true), session.Stop.Token);
                if (version == generation) ReadyLocal(session == null ? "Ready" : session.Description);
            } catch (Exception ex) {
                if (version == generation && !closed) ReadyLocal(ex.Message);
            }
        }
    }
}
