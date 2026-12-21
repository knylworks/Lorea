using System;
using System.Drawing;
using System.IO;
using System.Threading;
class Probe {
    static void Main() {
        if (Freefall.Wheel("scroll down a lot") != -960 || Freefall.Wheel("scroll up 31") != 0 ||
            Freefall.AppName(Freefall.Normalize("Hey Lorea, open Discord please")) != "discord" ||
            Freefall.AppName("open x and y") != "" ||
            Freefall.Parse("answer \"hello\"\npoint 100 3 \"outside\"\nclick 1 2",100,100).Marks.Count != 0) throw new Exception("Parser");
        Console.WriteLine("Passed command and guide checks");
        using (var image = new Bitmap(600, 400))
        using (var graphics = Graphics.FromImage(image))
        using (var stream = new MemoryStream()) {
            graphics.Clear(Color.Black);
            graphics.FillRectangle(Brushes.Green, 200, 170, 200, 60);
            graphics.DrawString("Continue", SystemFonts.CaptionFont, Brushes.White, 265, 190);
            image.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
            var result = Freefall.Ask(stream.ToArray(), 600, 400, "Where is Continue?", CancellationToken.None);
            Console.WriteLine(result.Answer);
            if (result.Marks.Count == 0) throw new Exception("Missing marker");
            var mark = result.Marks[0];
            Console.WriteLine(mark.X + " " + mark.Y);
            if (mark.X < 200 || mark.X > 400 || mark.Y < 170 || mark.Y > 230) throw new Exception("Wrong position");
        }
    }
}
