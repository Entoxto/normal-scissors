using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace NormalScissors
{
    internal sealed class PreviewSurface : Control
    {
        private const int Inset = 30;
        private Bitmap snapshot;
        private int offset;
        private int thumbGrab = -1;
        private readonly List<InkStroke> strokes = new List<InkStroke>();
        private InkStroke activeStroke;
        private bool penEnabled;

        public Color PenColor { get; set; }
        public bool HasInk { get { return strokes.Count != 0; } }
        public event EventHandler InkChanged;

        public PreviewSurface()
        {
            SetStyle(ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            BackColor = Palette.Canvas;
            TabStop = true;
            AccessibleName = "Предпросмотр снимка";
            PenColor = Color.Crimson;
        }

        public void ShowImage(Bitmap image)
        {
            snapshot = image;
            strokes.Clear();
            activeStroke = null;
            Capture = false;
            offset = 0;
            OnInkChanged();
            Invalidate();
        }

        public void SetPenEnabled(bool enabled)
        {
            penEnabled = enabled;
            Cursor = enabled ? Cursors.Cross : Cursors.Default;
        }

        public void UndoInk()
        {
            if (!HasInk) return;
            activeStroke = null;
            Capture = false;
            strokes.RemoveAt(strokes.Count - 1);
            OnInkChanged();
            Invalidate();
        }

        public Bitmap RenderWithInk()
        {
            var result = snapshot.Clone(new Rectangle(0, 0, snapshot.Width, snapshot.Height),
                PixelFormat.Format32bppRgb);
            try
            {
                using (var graphics = Graphics.FromImage(result)) DrawInk(graphics);
                return result;
            }
            catch
            {
                result.Dispose();
                throw;
            }
        }

        private Rectangle ImageBounds
        {
            get
            {
                if (snapshot == null) return Rectangle.Empty;
                int width = Math.Max(1, Math.Min(snapshot.Width, ClientSize.Width - Inset * 2));
                int height = Math.Max(1, (int)Math.Round((double)snapshot.Height * width / snapshot.Width));
                int top = height + Inset * 2 <= Height ? (Height - height) / 2 : Inset - offset;
                return new Rectangle((Width - width) / 2, top, width, height);
            }
        }

        private int ScrollLimit { get { return snapshot == null ? 0 : Math.Max(0, ImageBounds.Height + Inset * 2 - Height); } }
        private Rectangle Track { get { return new Rectangle(Width - 14, 12, 6, Math.Max(1, Height - 24)); } }

        private Rectangle Thumb
        {
            get
            {
                Rectangle track = Track;
                int limit = ScrollLimit;
                if (limit == 0) return Rectangle.Empty;
                int height = Math.Min(track.Height, Math.Max(28, (int)((long)track.Height * Height / (limit + Height))));
                int top = track.Top + (int)((long)(track.Height - height) * offset / limit);
                return new Rectangle(track.Left, top, track.Width, height);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (snapshot == null) return;
            Rectangle image = ImageBounds;
            using (var shade = new SolidBrush(Color.FromArgb(Palette.Dark ? 50 : 14, 12, 45, 37)))
                e.Graphics.FillRectangle(shade, image.X - 2, image.Y + 3, image.Width + 4, image.Height + 4);
            using (var edge = new Pen(Palette.Line))
                e.Graphics.DrawRectangle(edge, Rectangle.Inflate(image, 1, 1));
            e.Graphics.InterpolationMode = image.Width == snapshot.Width
                ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
            e.Graphics.DrawImage(snapshot, image, new Rectangle(0, 0, snapshot.Width, snapshot.Height), GraphicsUnit.Pixel);
            if (HasInk)
            {
                GraphicsState state = e.Graphics.Save();
                e.Graphics.SetClip(image, CombineMode.Intersect);
                e.Graphics.TranslateTransform(image.Left, image.Top);
                e.Graphics.ScaleTransform((float)image.Width / snapshot.Width, (float)image.Height / snapshot.Height);
                DrawInk(e.Graphics);
                e.Graphics.Restore(state);
            }

            Rectangle thumb = Thumb;
            if (thumb.IsEmpty) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var shape = Palette.Rounded(thumb, Math.Min(3, thumb.Height / 2f)))
            using (var fill = new SolidBrush(thumbGrab >= 0 ? Palette.AccentInk : Palette.ScrollThumb))
                e.Graphics.FillPath(fill, shape);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            offset = Math.Min(offset, ScrollLimit);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            ScrollTo(offset - e.Delta * 90 / 120);
            base.OnMouseWheel(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            Rectangle thumb = Thumb;
            Rectangle target = Rectangle.Inflate(Track, 7, 0);
            if (!thumb.IsEmpty && target.Contains(e.Location))
            {
                thumbGrab = e.Y >= thumb.Top && e.Y < thumb.Bottom ? e.Y - thumb.Top : thumb.Height / 2;
                Capture = true;
                MoveThumb(e.Y);
                return;
            }
            Rectangle image = ImageBounds;
            if (!penEnabled || !image.Contains(e.Location)) return;
            activeStroke = new InkStroke(PenColor, 4f * snapshot.Width / image.Width);
            activeStroke.Points.Add(ImagePoint(e.Location));
            strokes.Add(activeStroke);
            Capture = true;
            OnInkChanged();
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (thumbGrab >= 0) MoveThumb(e.Y);
            if (activeStroke != null) AddInkPoint(e.Location);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || (thumbGrab < 0 && activeStroke == null)) return;
            if (activeStroke != null) AddInkPoint(e.Location);
            activeStroke = null;
            thumbGrab = -1;
            Capture = false;
            Invalidate();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (Capture) return;
            activeStroke = null;
            thumbGrab = -1;
            Invalidate();
        }

        protected override bool ProcessDialogKey(Keys key)
        {
            switch (key)
            {
                case Keys.Up: ScrollTo(offset - 40); return true;
                case Keys.Down: ScrollTo(offset + 40); return true;
                case Keys.PageUp: ScrollTo(offset - Height); return true;
                case Keys.PageDown: ScrollTo(offset + Height); return true;
                case Keys.Home: ScrollTo(0); return true;
                case Keys.End: ScrollTo(ScrollLimit); return true;
                default: return base.ProcessDialogKey(key);
            }
        }

        private void MoveThumb(int pointerY)
        {
            int range = Math.Max(1, Track.Height - Thumb.Height);
            ScrollTo((int)((long)(pointerY - Track.Top - thumbGrab) * ScrollLimit / range));
            Invalidate();
        }

        private void ScrollTo(int position)
        {
            if (activeStroke != null) return;
            int next = Math.Max(0, Math.Min(position, ScrollLimit));
            if (next == offset) return;
            offset = next;
            Invalidate();
        }

        private PointF ImagePoint(Point point)
        {
            Rectangle image = ImageBounds;
            float x = (float)(point.X - image.Left) * snapshot.Width / image.Width;
            float y = (float)(point.Y - image.Top) * snapshot.Height / image.Height;
            return new PointF(Math.Max(0, Math.Min(snapshot.Width - 1, x)),
                Math.Max(0, Math.Min(snapshot.Height - 1, y)));
        }

        private void AddInkPoint(Point point)
        {
            PointF imagePoint = ImagePoint(point);
            List<PointF> points = activeStroke.Points;
            if (points[points.Count - 1] == imagePoint) return;
            points.Add(imagePoint);
            Invalidate();
        }

        private void DrawInk(Graphics graphics)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (InkStroke stroke in strokes)
            {
                using (var pen = new Pen(stroke.Color, stroke.Width)
                {
                    StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round
                })
                {
                    if (stroke.Points.Count > 1)
                        graphics.DrawLines(pen, stroke.Points.ToArray());
                    else
                    {
                        PointF point = stroke.Points[0];
                        using (var fill = new SolidBrush(stroke.Color))
                            graphics.FillEllipse(fill, point.X - stroke.Width / 2, point.Y - stroke.Width / 2,
                                stroke.Width, stroke.Width);
                    }
                }
            }
        }

        private void OnInkChanged()
        {
            if (InkChanged != null) InkChanged(this, EventArgs.Empty);
        }

        private sealed class InkStroke
        {
            public readonly Color Color;
            public readonly float Width;
            public readonly List<PointF> Points = new List<PointF>();

            public InkStroke(Color color, float width)
            {
                Color = color;
                Width = width;
            }
        }
    }
}
