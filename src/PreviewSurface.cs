using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace NormalScissors
{
    internal sealed class PreviewSurface : Control
    {
        private const int Inset = 30;
        private Bitmap snapshot;
        private int offset;
        private int thumbGrab = -1;

        public PreviewSurface()
        {
            SetStyle(ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            BackColor = Palette.Canvas;
            TabStop = true;
            AccessibleName = "Предпросмотр снимка";
        }

        public void ShowImage(Bitmap image)
        {
            snapshot = image;
            offset = 0;
            Invalidate();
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
            if (thumb.IsEmpty || !target.Contains(e.Location)) return;
            thumbGrab = e.Y >= thumb.Top && e.Y < thumb.Bottom ? e.Y - thumb.Top : thumb.Height / 2;
            Capture = true;
            MoveThumb(e.Y);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (thumbGrab >= 0) MoveThumb(e.Y);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || thumbGrab < 0) return;
            thumbGrab = -1;
            Capture = false;
            Invalidate();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (Capture || thumbGrab < 0) return;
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
            int next = Math.Max(0, Math.Min(position, ScrollLimit));
            if (next == offset) return;
            offset = next;
            Invalidate();
        }
    }
}
