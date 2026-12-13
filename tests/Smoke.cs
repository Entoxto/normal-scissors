using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Windows.Forms;
using NormalScissors;

internal static class Smoke
{
    private static void Require(bool ok, string error)
    {
        if (!ok) throw new Exception(error);
    }

    [STAThread]
    public static void Main()
    {
        foreach (bool sticky in new[] { false, true })
        using (var page = new Bitmap(600, 1500, PixelFormat.Format32bppRgb))
        {
            using (var font = new Font("Segoe UI", 13))
            using (var g = Graphics.FromImage(page))
            {
                g.Clear(Color.White);
                for (int i = 0; i < 30; i++)
                {
                    int y = i * 50;
                    g.DrawLine(Pens.LightGray, 0, y, 599, y);
                    g.DrawString("File " + (100 + i), font, Brushes.Black, 12, y + 12);
                    g.DrawString("Completed", font, Brushes.DarkGreen, 228, y + 12);
                    g.DrawString("12/13/2026", font, Brushes.Gray, 450, y + 12);
                }
            }

            Func<int, Bitmap> frame = delegate(int start)
            {
                var image = page.Clone(new Rectangle(0, start, 600, 500), page.PixelFormat);
                if (sticky)
                    using (var g = Graphics.FromImage(image))
                        g.FillRectangle(Brushes.LightGray, 0, 0, image.Width, 58);
                return image;
            };
            foreach (int shift in new[] { 20, 50, 90, 120, 150, 180, 210, 240, 270, 330 })
            using (var first = frame(0))
            using (var next = frame(shift))
            using (var scroll = new ScrollImage(first))
            {
                Require(scroll.Sample(first, 1) == ScrollImage.SampleResult.Same, "Static frame changed");
                scroll.Sample(next, 1);
                Require(scroll.Travel == shift, "Expected " + shift + ", got " + scroll.Travel + ", sticky=" + sticky);
            }

            foreach (int step in new[] { 30, 120, 240 })
            using (var first = frame(500))
            using (var scroll = new ScrollImage(first))
            {
                for (int pos = 500 + step; pos <= 740; pos += step)
                    using (var f = frame(pos)) scroll.Sample(f, 1);
                for (int pos = 740 - step; pos >= 260; pos -= step)
                    using (var f = frame(pos)) scroll.Sample(f, -1);

                using (var result = scroll.Finish())
                {
                    Require(result.Height == 980, "Incorrect height after reversal");
                    for (int y = sticky ? 58 : 0; y < result.Height; y++)
                        for (int x = 0; x < result.Width; x++)
                            Require(result.GetPixel(x, y) == page.GetPixel(x, y + 260), "Broken seam");
                }
            }
        }
        CheckEditing();
        Console.WriteLine("Passed scrolling, reversal, cropping, pen and undo checks.");
    }

    private static void Mouse(PreviewSurface view, string action, int x, int y)
    {
        typeof(PreviewSurface).GetMethod("OnMouse" + action, BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(view, new object[] { new MouseEventArgs(MouseButtons.Left, 1, x, y, 0) });
    }

    private static void Drag(PreviewSurface view, int x, int y, int endX, int endY)
    {
        Mouse(view, "Down", x, y);
        Mouse(view, "Move", endX, endY);
        Mouse(view, "Up", endX, endY);
    }

    private static void CheckEditing()
    {
        using (var image = new Bitmap(300, 200, PixelFormat.Format32bppRgb))
        using (var view = new PreviewSurface { Size = new Size(400, 300) })
        {
            view.CreateControl();
            view.ShowImage(image);
            view.SetPenEnabled(true);
            view.PenColor = Color.Red;
            view.PenWidth = 20;
            Drag(view, 100, 120, 220, 120);
            view.SetPenEnabled(false);
            view.StartCrop();
            Drag(view, 265, 190, 85, 90);
            view.EndCrop(true);
            using (Bitmap result = view.RenderOutput())
            {
                Require(result.Size == new Size(180, 100), "Incorrect crop size");
                Require(result.GetPixel(70, 37).R == 255, "Stroke shifted or too narrow");
                Require(result.GetPixel(70, 45).R == 0, "Stroke too wide");
            }
            view.StartCrop();
            Drag(view, 110, 100, 140, 120);
            Require(view.OutputSize == new Size(150, 80), "Corner drag failed");
            view.EndCrop(false);
            Require(view.OutputSize == new Size(180, 100), "Cancel failed");
            view.Undo();
            Require(view.OutputSize == image.Size && view.HasEdits, "Undo crop failed");
            view.Undo();
            Require(!view.HasEdits, "Undo stroke failed");
        }
    }
}
