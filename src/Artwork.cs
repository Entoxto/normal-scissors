using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NormalScissors
{
    internal static class Palette
    {
        public static readonly bool Dark = Equals(Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme", 1), 0);
        public static readonly Color Chrome = Dark ? Color.FromArgb(29, 33, 39) : Color.FromArgb(249, 251, 250);
        public static readonly Color Ink = Dark ? Color.FromArgb(241, 245, 248) : Color.FromArgb(31, 48, 47);
        public static readonly Color Muted = Dark ? Color.FromArgb(174, 187, 195) : Color.FromArgb(83, 106, 103);
        public static readonly Color Canvas = Dark ? Color.FromArgb(21, 25, 30) : Color.FromArgb(236, 242, 240);
        public static readonly Color Accent = Dark ? Color.FromArgb(156, 233, 206) : Color.FromArgb(218, 243, 232);
        public static readonly Color AccentHover = Dark ? Color.FromArgb(184, 245, 224) : Color.FromArgb(202, 235, 222);
        public static readonly Color AccentPressed = Dark ? Color.FromArgb(122, 215, 187) : Color.FromArgb(183, 224, 209);
        public static readonly Color Line = Dark ? Color.FromArgb(61, 71, 79) : Color.FromArgb(210, 225, 221);
        public static readonly Color AccentInk = Dark ? Color.FromArgb(14, 43, 35) : Color.FromArgb(22, 79, 64);
        public static readonly Color Hover = Dark ? Color.FromArgb(43, 51, 60) : Color.FromArgb(234, 241, 238);
        public static readonly Color Pressed = Dark ? Color.FromArgb(53, 63, 72) : Color.FromArgb(223, 235, 230);
        public static readonly Color ScrollThumb = Dark ? Color.FromArgb(108, 126, 137) : Color.FromArgb(137, 163, 156);

        public static GraphicsPath Rounded(RectangleF bounds, float radius, bool left = true, bool right = true)
        {
            var path = new GraphicsPath();
            float d = radius * 2;
            if (left) path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
            else path.AddLine(bounds.Left, bounds.Top, bounds.Left, bounds.Top);
            if (right)
            {
                path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
                path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            }
            else path.AddLine(bounds.Right, bounds.Top, bounds.Right, bounds.Bottom);
            if (left) path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
            else path.AddLine(bounds.Left, bounds.Bottom, bounds.Left, bounds.Top);
            path.CloseFigure();
            return path;
        }
    }

    internal enum ToolbarGlyph { New, Copy, Save, More }

    internal sealed class ToolbarButton : Button
    {
        private readonly Image glyph;
        private readonly bool primary;
        private readonly ToolbarGlyph symbol;
        private readonly string caption;
        private bool hot;
        private bool pressed;
        internal bool RoundLeft = true;
        internal bool RoundRight = true;

        public ToolbarButton(string caption, ToolbarGlyph symbol, bool primary)
        {
            Text = caption;
            this.caption = caption;
            this.primary = primary;
            this.symbol = symbol;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            FlatStyle = FlatStyle.Flat;
            UseVisualStyleBackColor = false;
            Margin = new Padding(0, 0, 8, 0);
            Padding = new Padding(9, 0, 9, 0);
            MinimumSize = new Size(0, 38);
            BackColor = Palette.Chrome;
            ForeColor = primary ? Palette.AccentInk : Palette.Ink;
            Image = glyph = DrawGlyph(symbol, ForeColor);
            TextImageRelation = TextImageRelation.ImageBeforeText;
            ImageAlign = ContentAlignment.MiddleCenter;
        }

        internal int ExpandedWidth
        {
            get { return TextRenderer.MeasureText(caption, Font).Width + Padding.Horizontal + glyph.Width + 12; }
        }

        internal void SetCompact(bool compact)
        {
            string label = compact ? "" : caption;
            if (Text == label) return;
            AutoSize = !compact;
            Text = label;
            if (compact) Width = Math.Max(42, Padding.Horizontal + glyph.Width + 6);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : Palette.Chrome);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float leftEdge = RoundLeft ? 0.5f : 0f;
            float rightEdge = RoundRight ? Width - 0.5f : Width;
            var bounds = new RectangleF(leftEdge, 0.5f, rightEdge - leftEdge, Height - 1f);
            using (var shape = Palette.Rounded(bounds, 10, RoundLeft, RoundRight))
            using (var brush = new SolidBrush(primary && Enabled
                ? (pressed && hot ? Palette.AccentPressed : hot ? Palette.AccentHover : Palette.Accent)
                : (pressed && hot ? Palette.Pressed : hot && Enabled ? Palette.Hover : Palette.Chrome)))
            {
                e.Graphics.FillPath(brush, shape);
                if (Focused && ShowFocusCues)
                    using (var focus = new Pen(primary ? Palette.AccentInk : Palette.Muted))
                        e.Graphics.DrawPath(focus, shape);
            }
            if (symbol == ToolbarGlyph.More && primary && Enabled)
                using (var separator = new Pen(Color.FromArgb(50, Palette.AccentInk)))
                    e.Graphics.DrawLine(separator, 0, 9, 0, Height - 10);

            var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
                TextFormatFlags.VerticalCenter;
            int textWidth = Text.Length == 0 ? 0
                : TextRenderer.MeasureText(e.Graphics, Text, Font, Size.Empty, flags).Width;
            int glyphWidth = (int)Math.Round(glyph.Width * e.Graphics.DpiX / 96f);
            int glyphHeight = (int)Math.Round(glyph.Height * e.Graphics.DpiY / 96f);
            int gap = textWidth == 0 ? 0 : 5;
            int left = (Width - (glyphWidth + gap + textWidth)) / 2;
            var iconBounds = new Rectangle(left, (Height - glyphHeight) / 2, glyphWidth, glyphHeight);
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            if (Enabled) e.Graphics.DrawImage(glyph, iconBounds);
            else ControlPaint.DrawImageDisabled(e.Graphics, glyph, iconBounds.X, iconBounds.Y, Palette.Chrome);
            var textBounds = new Rectangle(left + glyphWidth + gap, 0, textWidth + 2, Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, textBounds, Enabled ? ForeColor : Palette.Muted, flags);
        }

        protected override void OnMouseEnter(System.EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(System.EventArgs e) { hot = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }

        private static Bitmap DrawGlyph(ToolbarGlyph symbol, Color color)
        {
            var image = new Bitmap(19, 16);
            using (var graphics = Graphics.FromImage(image))
            using (var pen = new Pen(color, 1.45f))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                switch (symbol)
                {
                    case ToolbarGlyph.New:
                        graphics.DrawLines(pen, new[] { new Point(2, 6), new Point(2, 2), new Point(6, 2) });
                        graphics.DrawLines(pen, new[] { new Point(11, 2), new Point(15, 2), new Point(15, 6) });
                        graphics.DrawLines(pen, new[] { new Point(2, 10), new Point(2, 14), new Point(6, 14) });
                        graphics.DrawLines(pen, new[] { new Point(11, 14), new Point(15, 14), new Point(15, 10) });
                        graphics.DrawLine(pen, 6, 8, 11, 8);
                        graphics.DrawLine(pen, 8.5f, 5.5f, 8.5f, 10.5f);
                        break;
                    case ToolbarGlyph.Copy:
                        graphics.DrawLines(pen, new[] { new Point(3, 10), new Point(3, 2), new Point(11, 2) });
                        graphics.DrawRectangle(pen, 6, 5, 9, 9);
                        break;
                    case ToolbarGlyph.Save:
                        graphics.DrawLine(pen, 8.5f, 2, 8.5f, 10);
                        graphics.DrawLines(pen, new[] { new PointF(5.5f, 7), new PointF(8.5f, 10), new PointF(11.5f, 7) });
                        graphics.DrawLines(pen, new[] { new Point(2, 10), new Point(2, 14), new Point(15, 14), new Point(15, 10) });
                        break;
                    case ToolbarGlyph.More:
                        graphics.DrawLines(pen, new[] { new Point(5, 6), new Point(9, 10), new Point(13, 6) });
                        break;
                }
            }
            return image;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) glyph.Dispose();
            base.Dispose(disposing);
        }
    }
}
