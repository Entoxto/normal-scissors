using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NormalScissors
{
    internal static class Palette
    {
        public static bool Dark { get; set; }
        public static Color Chrome { get { return Dark ? Color.FromArgb(29, 33, 39) : Color.FromArgb(249, 251, 250); } }
        public static Color Ink { get { return Dark ? Color.FromArgb(241, 245, 248) : Color.FromArgb(31, 48, 47); } }
        public static Color Muted { get { return Dark ? Color.FromArgb(174, 187, 195) : Color.FromArgb(83, 106, 103); } }
        public static Color Canvas { get { return Dark ? Color.FromArgb(21, 25, 30) : Color.FromArgb(236, 242, 240); } }
        public static Color Accent { get { return Dark ? Color.FromArgb(156, 233, 206) : Color.FromArgb(218, 243, 232); } }
        public static Color AccentHover { get { return Dark ? Color.FromArgb(184, 245, 224) : Color.FromArgb(202, 235, 222); } }
        public static Color AccentPressed { get { return Dark ? Color.FromArgb(122, 215, 187) : Color.FromArgb(183, 224, 209); } }
        public static Color Line { get { return Dark ? Color.FromArgb(61, 71, 79) : Color.FromArgb(210, 225, 221); } }
        public static Color AccentInk { get { return Dark ? Color.FromArgb(14, 43, 35) : Color.FromArgb(22, 79, 64); } }
        public static Color Hover { get { return Dark ? Color.FromArgb(43, 51, 60) : Color.FromArgb(234, 241, 238); } }
        public static Color Pressed { get { return Dark ? Color.FromArgb(53, 63, 72) : Color.FromArgb(223, 235, 230); } }
        public static Color ScrollThumb { get { return Dark ? Color.FromArgb(108, 126, 137) : Color.FromArgb(137, 163, 156); } }

        static Palette()
        {
            Dark = Equals(Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1), 0);
        }

        public static void RefreshToolbarButtons(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                var button = child as ToolbarButton;
                if (button != null) button.ApplyTheme();
                else RefreshToolbarButtons(child);
            }
        }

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

    internal enum ToolbarGlyph { New, Copy, Save, More, Pen, Undo, Settings, Tray }

    internal sealed class AppMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Palette.Chrome; } }
        public override Color ImageMarginGradientBegin { get { return Palette.Chrome; } }
        public override Color ImageMarginGradientMiddle { get { return Palette.Chrome; } }
        public override Color ImageMarginGradientEnd { get { return Palette.Chrome; } }
        public override Color MenuItemSelected { get { return Palette.Hover; } }
        public override Color MenuItemBorder { get { return Palette.Line; } }
        public override Color MenuBorder { get { return Palette.Line; } }
        public override Color SeparatorDark { get { return Palette.Line; } }
        public override Color SeparatorLight { get { return Palette.Line; } }
    }

    internal sealed class PenSwatch : RadioButton
    {
        private readonly Color color;

        public PenSwatch(Color color)
        {
            this.color = color;
            Appearance = Appearance.Button;
            FlatStyle = FlatStyle.Flat;
            Size = new Size(32, 30);
            Margin = new Padding(4, 0, 0, 0);
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
            using (var shape = Palette.Rounded(bounds, 9f))
            using (var background = new SolidBrush(Checked ? Palette.Accent : Palette.Hover))
            using (var dot = new SolidBrush(color))
            using (var outline = new Pen(Checked ? Palette.AccentInk : Palette.Muted))
            {
                e.Graphics.FillPath(background, shape);
                if (Checked || (Focused && ShowFocusCues)) e.Graphics.DrawPath(outline, shape);
                e.Graphics.FillEllipse(dot, (Width - 14f) / 2f, (Height - 14f) / 2f, 14f, 14f);
            }
        }
    }

    internal sealed class ToolbarButton : Button
    {
        private Image glyph;
        private readonly bool primary;
        private readonly ToolbarGlyph symbol;
        private readonly string caption;
        private bool hot;
        private bool pressed;
        internal bool RoundLeft = true;
        internal bool RoundRight = true;
        internal bool Active { get; set; }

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
            ApplyTheme();
            TextImageRelation = TextImageRelation.ImageBeforeText;
            ImageAlign = ContentAlignment.MiddleCenter;
        }

        internal void ApplyTheme()
        {
            Color color = primary ? Palette.AccentInk : Palette.Ink;
            BackColor = Palette.Chrome;
            if (glyph != null && ForeColor == color) return;
            ForeColor = color;
            Image previous = glyph;
            Image = glyph = DrawGlyph(symbol, color);
            if (previous != null) previous.Dispose();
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
            if (compact) Width = 38;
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
                : (pressed && hot ? Palette.Pressed : Active || (hot && Enabled) ? Palette.Hover : Palette.Chrome)))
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
                    case ToolbarGlyph.Pen:
                        graphics.DrawPolygon(pen, new[] { new Point(3, 13), new Point(4, 9), new Point(12, 1),
                            new Point(15, 4), new Point(7, 12) });
                        graphics.DrawLine(pen, 10, 3, 13, 6);
                        break;
                    case ToolbarGlyph.Undo:
                        graphics.DrawLines(pen, new[] { new Point(7, 3), new Point(2, 7), new Point(7, 11) });
                        graphics.DrawBezier(pen, new Point(2, 7), new Point(9, 7), new Point(15, 5), new Point(15, 13));
                        break;
                    case ToolbarGlyph.Settings:
                        var teeth = new PointF[32];
                        for (int i = 0; i < teeth.Length; i++)
                        {
                            double angle = (i - 0.5) * Math.PI / 16;
                            float radius = i % 4 == 0 || i % 4 == 3 ? 5.2f : 6.7f;
                            teeth[i] = new PointF(9 + radius * (float)Math.Cos(angle), 8 + radius * (float)Math.Sin(angle));
                        }
                        graphics.DrawPolygon(pen, teeth);
                        graphics.DrawEllipse(pen, 6.7f, 5.7f, 4.6f, 4.6f);
                        break;
                    case ToolbarGlyph.Tray:
                        graphics.DrawLines(pen, new[] { new Point(2, 9), new Point(2, 13), new Point(15, 13), new Point(15, 9) });
                        graphics.DrawLine(pen, 8.5f, 2, 8.5f, 9);
                        graphics.DrawLines(pen, new[] { new PointF(5.5f, 6), new PointF(8.5f, 9), new PointF(11.5f, 6) });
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
