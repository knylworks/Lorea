using System;
using System.Diagnostics;
using System.Threading;
using System.Drawing;
using System.Windows.Forms;
using System.Reflection;

class LiveTest {
    [System.Runtime.InteropServices.DllImport("user32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string name);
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
                form.Controls.Add(new Button { Text = "Options", Location = new Point(40, 210), Size = new Size(150, 50) });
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
