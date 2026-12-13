using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace NormalScissors
{
    internal sealed partial class PreviewSurface
    {
        // Keep edits in the original bitmap's coordinates. Undo never copies the image.
        private struct CropStep
        {
            public Rectangle Bounds;
            public int Offset, StrokeCount;
        }

        [Flags]
        private enum HandlePart { None = 0, Left = 1, Top = 2, Right = 4, Bottom = 8, Move = 16, Draw = 32 }

        private readonly Stack<CropStep> crops = new Stack<CropStep>();
        private readonly Timer scrollTimer = new Timer { Interval = 30 };
        private Rectangle source, draft, initial;
        private Point origin, lastPointer;
        private HandlePart drag;
        public bool Cropping { get; private set; }

        public void StartCrop()
        {
            if (snapshot == null || Cropping) return;
            draft = source;
            Cropping = true;
            Cursor = Cursors.Cross;
            OnEditsChanged();
            Invalidate();
        }

        public void EndCrop(bool apply)
        {
            if (!Cropping) return;
            scrollTimer.Stop();
            drag = HandlePart.None;
            Capture = false;
            Cropping = false;
            Cursor = Cursors.Default;
            if (apply && draft != source)
            {
                crops.Push(new CropStep { Bounds = source, Offset = offset, StrokeCount = strokes.Count });
                source = draft;
                offset = 0;
            }
            OnEditsChanged();
            Invalidate();
        }

        private Rectangle Box
        {
            get
            {
                Rectangle image = ImageBounds;
                float sx = (float)image.Width / source.Width, sy = (float)image.Height / source.Height;
                int x = image.X + (int)Math.Round((draft.Left - source.Left) * sx);
                int y = image.Y + (int)Math.Round((draft.Top - source.Top) * sy);
                return Rectangle.FromLTRB(x, y,
                    Math.Max(x + 1, image.X + (int)Math.Round((draft.Right - source.Left) * sx)),
                    Math.Max(y + 1, image.Y + (int)Math.Round((draft.Bottom - source.Top) * sy)));
            }
        }

        private void DrawCrop(Graphics g)
        {
            Rectangle box = Box;
            using (var shade = new SolidBrush(Color.FromArgb(153, 10, 15, 20)))
            using (var region = new Region(ImageBounds))
            {
                region.Exclude(box);
                g.FillRegion(shade, region);
            }
            using (var dark = new Pen(Color.FromArgb(172, 14, 33, 38), 3))
                g.DrawRectangle(dark, box);
            g.DrawRectangle(Pens.White, box);
            if (drag != HandlePart.None)
            {
                using (var grid = new Pen(Color.FromArgb(125, Color.White)))
                    for (int i = 1; i < 3; i++)
                    {
                        int x = box.Left + box.Width * i / 3, y = box.Top + box.Height * i / 3;
                        g.DrawLine(grid, x, box.Top, x, box.Bottom);
                        g.DrawLine(grid, box.Left, y, box.Right, y);
                    }
            }
            int half = Math.Min(7, Math.Min(box.Width, box.Height) / 4);
            foreach (int x in new[] { box.Left, box.Right })
            foreach (int y in new[] { box.Top, box.Bottom })
            {
                var corner = new[] { new Point(x, y + (y == box.Top ? half * 2 : -half * 2)),
                    new Point(x, y), new Point(x + (x == box.Left ? half * 2 : -half * 2), y) };
                using (var shadow = new Pen(Color.FromArgb(200, 15, 38, 40), 6)) g.DrawLines(shadow, corner);
                using (var pen = new Pen(Color.White, 4)) g.DrawLines(pen, corner);
            }
        }

        private HandlePart Hit(Point p)
        {
            Rectangle r = Box;
            if (!Rectangle.Inflate(r, 8, 8).Contains(p))
                return ImageBounds.Contains(p) ? HandlePart.Draw : HandlePart.None;
            HandlePart h = HandlePart.None;
            if (Math.Min(Math.Abs(p.X - r.Left), Math.Abs(p.X - r.Right)) <= 8)
                h |= p.X < r.X + r.Width / 2 ? HandlePart.Left : HandlePart.Right;
            if (Math.Min(Math.Abs(p.Y - r.Top), Math.Abs(p.Y - r.Bottom)) <= 8)
                h |= p.Y < r.Y + r.Height / 2 ? HandlePart.Top : HandlePart.Bottom;
            if (h != HandlePart.None) return h;
            return draft == source ? HandlePart.Draw : HandlePart.Move;
        }

        private Point Pixel(Point p)
        {
            Rectangle image = ImageBounds;
            return new Point(source.X + (int)Math.Round((double)(p.X - image.X) * source.Width / image.Width),
                source.Y + (int)Math.Round((double)(p.Y - image.Y) * source.Height / image.Height));
        }

        private void BeginDrag(Point p)
        {
            drag = Hit(p);
            if (drag == HandlePart.None) return;
            origin = Pixel(p);
            lastPointer = p;
            initial = draft;
            Capture = true;
            scrollTimer.Start();
        }

        private void TrackCrop(Point p)
        {
            lastPointer = p;
            if (drag == HandlePart.None)
            {
                switch (Hit(p))
                {
                    case HandlePart.Left: case HandlePart.Right: Cursor = Cursors.SizeWE; break;
                    case HandlePart.Top: case HandlePart.Bottom: Cursor = Cursors.SizeNS; break;
                    case HandlePart.Left | HandlePart.Top: case HandlePart.Right | HandlePart.Bottom:
                        Cursor = Cursors.SizeNWSE; break;
                    case HandlePart.Left | HandlePart.Bottom: case HandlePart.Right | HandlePart.Top:
                        Cursor = Cursors.SizeNESW; break;
                    case HandlePart.Move: Cursor = Cursors.SizeAll; break;
                    case HandlePart.Draw: Cursor = Cursors.Cross; break;
                    default: Cursor = Cursors.Default; break;
                }
                return;
            }

            Point q = Pixel(p);
            int dx = q.X - origin.X, dy = q.Y - origin.Y;
            int l = initial.Left, t = initial.Top, r = initial.Right, b = initial.Bottom;
            if (drag == HandlePart.Move)
            {
                dx = Math.Max(source.Left - l, Math.Min(source.Right - r, dx));
                dy = Math.Max(source.Top - t, Math.Min(source.Bottom - b, dy));
                l += dx; r += dx; t += dy; b += dy;
            }
            else if (drag == HandlePart.Draw)
            {
                if (dx == 0 || dy == 0) return;
                l = Math.Min(origin.X, q.X); r = Math.Max(origin.X, q.X);
                t = Math.Min(origin.Y, q.Y); b = Math.Max(origin.Y, q.Y);
            }
            else
            {
                if ((drag & HandlePart.Left) != 0) l = Math.Min(r - 1, l + dx);
                if ((drag & HandlePart.Right) != 0) r = Math.Max(l + 1, r + dx);
                if ((drag & HandlePart.Top) != 0) t = Math.Min(b - 1, t + dy);
                if ((drag & HandlePart.Bottom) != 0) b = Math.Max(t + 1, b + dy);
            }
            Rectangle next = Rectangle.Intersect(source, Rectangle.FromLTRB(l, t, r, b));
            if (next.Width < 1 || next.Height < 1 || next == draft) return;
            draft = next;
            OnEditsChanged();
            Invalidate();
        }

        private void AutoScrollCrop()
        {
            int y = lastPointer.Y;
            if (y >= 16 && y <= Height - 16) return;
            int old = offset;
            ScrollTo(offset + (y < 16 ? -18 : 18));
            if (old != offset) TrackCrop(lastPointer);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) scrollTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
