using System;
using System.Diagnostics;
using System.Threading;
using System.Drawing;
using System.Windows.Forms;
using System.Reflection;

class LiveTest {
    [System.Runtime.InteropServices.DllImport("user32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string name);
    static void CheckToggle(IntPtr window, System.Collections.Generic.List<Lorea.LiveSession.Target> controls) {
        var item = Lorea.LiveSession.MatchTarget(controls, "Read aloud");
        if (item == null) throw new Exception("Missing toggle");
        var toggle = (System.Windows.Automation.TogglePattern)item.Element.GetCurrentPattern(
            System.Windows.Automation.TogglePattern.Pattern);
        var initial = toggle.Current.ToggleState;
        var request = new Lorea.LiveSession(window, "Read aloud");
        request.Prepare(item, null);
        bool blocked = false;
        try { request.Apply(false); } catch (InvalidOperationException) { blocked = true; }
        if (!blocked || toggle.Current.ToggleState != initial) throw new Exception("Unapproved toggle");
        request.Apply(true);
        if (!SpinWait.SpinUntil(() => toggle.Current.ToggleState != initial, 1500))
            throw new Exception("Toggle did not change");
        blocked = false;
        try { request.Apply(true); } catch (InvalidOperationException) { blocked = true; }
        if (!blocked || toggle.Current.ToggleState == initial) throw new Exception("Stale toggle");
        var reverse = new Lorea.LiveSession(window, "Read aloud");
        reverse.Prepare(item, null);
        reverse.Apply(true);
        if (!SpinWait.SpinUntil(() => toggle.Current.ToggleState == initial, 1500))
            throw new Exception("Toggle did not reset");
        Console.WriteLine("Read aloud toggle, approval and stale state passed");
    }

    [STAThread]
    static int Main(string[] args) {
        if (args.Length > 0 && args[0] == "fixture") {
            using (var form = new Form {
                Text = "Lorea sample " + Process.GetCurrentProcess().Id, ClientSize = new Size(540, 340),
                StartPosition = FormStartPosition.CenterScreen, Font = new Font("Segoe UI", 13)
            }) {
                var tabs = new TabControl { Size = new Size(540, 185), Padding = new Point(30, 12) };
                foreach (string name in new[] { "Home", "Library", "Details" }) {
                    var page = new TabPage(name);
                    page.Controls.Add(new Label { Text = "This is " + name, AutoSize = true, Location = new Point(40, 40) });

                    tabs.TabPages.Add(page);
                }
                var options = new Button { Text = "Options", Location = new Point(40, 210), Size = new Size(150, 50) };
                options.Click += (sender, e) => options.Hide();
                form.Controls.Add(options);
                form.Controls.Add(new CheckBox {
                    Text = "Read aloud", Appearance = Appearance.Button,
                    Location = new Point(40, 270), Size = new Size(150, 45)
                });
                form.Controls.Add(new TextBox { AccessibleName = "Title", Location = new Point(218, 217), Width = 260 });
                form.Controls.Add(new TextBox { AccessibleName = "Password", UseSystemPasswordChar = true, Location = new Point(218, 270), Width = 260 });
                form.Controls.Add(tabs);
                Application.Run(form);
            }
            return 0;
        }
        using (var app = Process.Start(Assembly.GetExecutingAssembly().Location, "fixture")) {
            try {

                string title = "Lorea sample " + app.Id;
                for (int i = 0; i < 80 && FindWindow(null, title) == IntPtr.Zero; i++) Thread.Sleep(100);
                Thread.Sleep(500);
                var handle = FindWindow(null, title);
                if (handle == IntPtr.Zero) throw new Exception("Missing fixture");
                var session = new Lorea.LiveSession(handle, "Switch to the Library tab and tell me what text appears on the page.");
                session.Capture();
                Console.WriteLine("Captured synthetic window " + session.Width + " x " + session.Height);
                session.Parse("click 118 265 Options");
                if (session.Safe) throw new Exception("Approval missing");
                bool rejected = false;
                try { session.Apply(false); } catch (InvalidOperationException) { rejected = true; }
                if (!rejected) throw new Exception("Unexpected activation");
                Console.WriteLine("Unapproved button blocked");
                if (args.Length > 0 && args[0] == "offline") {
                    Lorea.CheckLocalSpeech();
                    var timer = Stopwatch.StartNew();
                    var controls = session.Scan();
                    Console.WriteLine("Found " + controls.Count + " targets in " + timer.ElapsedMilliseconds + " ms");
                    CheckToggle(handle, controls);
                    var measurements = new System.Collections.Generic.List<long>();
                    for (int i = 0; i < 8; i++) {
                        string label = (i % 2 == 0) ? "Library" : "Home";
                        var fast = new Lorea.LiveSession(handle, label);
                        timer.Restart();
                        var hit = Lorea.LiveSession.MatchTarget(fast.Scan(), label);
                        if (hit == null) throw new Exception("Missing local target " + label);
                        fast.Prepare(hit, null);
                        if (!fast.Safe) throw new Exception("Expected tab");
                        fast.Apply(false);
                        measurements.Add(timer.ElapsedMilliseconds);
                        var selected = (System.Windows.Automation.SelectionItemPattern)hit.Element.GetCurrentPattern(
                            System.Windows.Automation.SelectionItemPattern.Pattern);
                        if (!selected.Current.IsSelected) throw new Exception("Tab switch failed");
                    }
                    Console.WriteLine("Verified tab selections in ms " + string.Join(", ", measurements));
                    Lorea.CheckFlow(handle);
                    var edit = new Lorea.LiveSession(handle, "Type this exact text: Blue sky");
                    edit.Capture();
                    bool blocked = false;
                    try { edit.Parse("fill 317 265 different words"); } catch (InvalidOperationException) { blocked = true; }
                    if (!blocked) throw new Exception("Unexpected draft");
                    blocked = false;
                    try { edit.Parse("fill 317 315 Blue sky"); } catch (InvalidOperationException) { blocked = true; }
                    if (!blocked) throw new Exception("Password field accepted");
                    edit.Parse("fill 317 265 Blue sky");
                    blocked = false;
                    try { edit.Apply(false); } catch (InvalidOperationException) { blocked = true; }
                    if (!blocked) throw new Exception("Approval not enforced");
                    edit.Apply(true);
                    blocked = false;
                    try { edit.Parse("fill 317 265 Blue sky"); } catch (InvalidOperationException) { blocked = true; }
                    if (!blocked) throw new Exception("Nonempty field accepted");
                    Console.WriteLine("Text review, approved input, password and overwrite checks passed");
                    session.Parse("click 180 56 Library");
                    session.Apply(false);
                    session.Stop.Cancel();
                    try { session.Capture(); } catch (OperationCanceledException) { Console.WriteLine("Tab and stop checks passed"); return 0; }
                    throw new Exception("Stop failed");
                }
                session.Plan();
                Console.WriteLine(session.Action + " " + session.Description + " " + session.Safe);
                if (!session.Safe || session.Description != "Library") throw new Exception("Tab was not selected");
                session.Apply(false);
                Thread.Sleep(700);
                session.Capture();
                session.Plan();
                Console.WriteLine(session.Action + " " + session.Description);
                if (session.Action != "done" || !session.Description.Contains("Library")) throw new Exception("Verification failed");
                session.Stop.Cancel();
                try { session.Capture(); } catch (OperationCanceledException) { Console.WriteLine("Stop passed"); return 0; }
                throw new Exception("Stop failed");
            } catch (Exception ex) { Console.WriteLine(ex.ToString()); return 1; }
            finally { if (!app.HasExited) app.Kill(); }
        }
    }
}

partial class Lorea {
    internal static void CheckFlow(IntPtr fixture) {
        var owner = new Lorea(true);
        owner.screen = System.Windows.Forms.Screen.FromHandle(fixture);
        var panel = new Companion(owner);
        Exception failure = null;
        var frame = new System.Windows.Threading.DispatcherFrame();
        panel.Loaded += async (o,e) => {
            try { await panel.RunFlow(fixture); }
            catch (Exception ex) { failure = ex; }
            finally { panel.Close(); frame.Continue = false; }
        };
        panel.Show();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
        owner.Close();
        if (failure != null) throw failure;
    }

    sealed partial class Companion {
        public async System.Threading.Tasks.Task RunFlow(IntPtr fixture) {
            target = fixture;
            var language = System.Linq.Enumerable.First(System.Speech.Recognition.SpeechRecognitionEngine.InstalledRecognizers(),
                r => r.Culture.TwoLetterISOLanguageName == "en");
            using (var engine = new System.Speech.Recognition.SpeechRecognitionEngine(language)) {
                ConfigureSpeech(engine, language);
                listening = continuous = realtime = true;
                var show = engine.EmulateRecognize("show numbers");
                if (show == null) throw new Exception("No recognition");
                ReceiveSpeech(show);
                for (int i = 0; i < 150 && resolving; i++) await System.Threading.Tasks.Task.Delay(20);
                if (numbered == null || tags.Count == 0) throw new Exception("No tags " + feedback.Text);
                int index = numbered.FindIndex(t => t.Name == "Library");
                if (index == -1) throw new Exception("No visible Library tab");
                var tab = numbered[index];
                int button = numbered.FindIndex(t => t.Name == "Options");
                if (button < 0 || !tags[button].IsVisible) throw new Exception("Missing Options tag");
                var invoke = (System.Windows.Automation.InvokePattern)numbered[button].Element.GetCurrentPattern(
                    System.Windows.Automation.InvokePattern.Pattern);
                invoke.Invoke();
                await System.Threading.Tasks.Task.Delay(120);
                RefreshTags();
                for (int i = 0; i < 100 && updating; i++) await System.Threading.Tasks.Task.Delay(15);
                if (tags.Count == 0 || !tags[index].IsVisible) throw new Exception("Refresh lost the target");
                if (tags[button].IsVisible) throw new Exception("Disappeared button still numbered");
                Console.WriteLine("Number refresh and stale tag removal passed");
                var watch = Stopwatch.StartNew();
                var phrase = engine.EmulateRecognize("select " + Numbers[index + 1]);
                ReceiveSpeech(phrase);
                for (int i = 0; i < 150 && resolving; i++) await System.Threading.Tasks.Task.Delay(10);
                long duration = watch.ElapsedMilliseconds;
                var selected = (System.Windows.Automation.SelectionItemPattern)tab.Element.GetCurrentPattern(
                    System.Windows.Automation.SelectionItemPattern.Pattern);
                if (!selected.Current.IsSelected || tags.Count != 0) throw new Exception("Failed tab " + feedback.Text);
                Console.WriteLine("Simulated phrase through selected tab " + duration + " ms");
                ReceiveSpeech(engine.EmulateRecognize("stop listening"));
                if (listening || ghost != null || local != null) throw new Exception("Stop did not clean up");
                Console.WriteLine("Voice stop and cursor cleanup passed");
                if (Environment.GetEnvironmentVariable("LOREA_TEST_OLLAMA") == "1") {
                    input.Text = "I'd like to get back to the home page, can you take me there?";
                    watch.Restart();
                    Execute();
                    while (resolving) await System.Threading.Tasks.Task.Delay(50);
                    Console.WriteLine("Local plan " + watch.ElapsedMilliseconds + " ms " + feedback.Text);
                    if (!approving || reviewedStep == null || !selected.Current.IsSelected || !feedback.Text.Contains("Home"))
                        throw new Exception("Unexpected proposed step");
                    ApproveLocal();
                    for (int i = 0; i < 100 && selected.Current.IsSelected; i++) await System.Threading.Tasks.Task.Delay(25);
                    if (selected.Current.IsSelected) throw new Exception("Tab did not change");
                    input.Text = "What is the capital of Japan?";
                    Execute();
                    while (resolving) await System.Threading.Tasks.Task.Delay(50);
                    if (approving || localAnswer == null || !localAnswer.Contains("Tokyo"))
                        throw new Exception("Unexpected reply " + feedback.Text);
                    Console.WriteLine("Free-form control review and question passed");
                    Think("What country is it in?");
                    while (resolving) await System.Threading.Tasks.Task.Delay(50);
                    if (approving || localAnswer == null || !localAnswer.Contains("Japan"))
                        throw new Exception("Unexpected follow-up " + feedback.Text);
                    Console.WriteLine("Same-window follow-up passed");
                }
            }
        }
    }
}
