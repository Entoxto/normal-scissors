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
        public static Color Chrome { get { return Dark ? Color.FromArgb(32, 35, 41) : Color.FromArgb(252, 253, 253); } }
        public static Color Ink { get { return Dark ? Color.FromArgb(241, 245, 248) : Color.FromArgb(31, 48, 47); } }
        public static Color Muted { get { return Dark ? Color.FromArgb(174, 187, 195) : Color.FromArgb(83, 106, 103); } }
        public static Color Canvas { get { return Dark ? Color.FromArgb(22, 24, 29) : Color.FromArgb(239, 242, 245); } }
        public static Color Accent { get { return Dark ? Color.FromArgb(135, 231, 203) : Color.FromArgb(13, 118, 100); } }
        public static Color AccentHover { get { return Dark ? Color.FromArgb(184, 245, 224) : Color.FromArgb(17, 132, 112); } }
        public static Color AccentPressed { get { return Dark ? Color.FromArgb(122, 215, 187) : Color.FromArgb(10, 98, 83); } }
        public static Color Line { get { return Dark ? Color.FromArgb(61, 71, 79) : Color.FromArgb(210, 225, 221); } }
        public static Color AccentInk { get { return Dark ? Color.FromArgb(14, 43, 35) : Color.White; } }
        public static Color Hover { get { return Dark ? Color.FromArgb(43, 51, 60) : Color.FromArgb(234, 241, 238); } }
        public static Color Pressed { get { return Dark ? Color.FromArgb(53, 63, 72) : Color.FromArgb(223, 235, 230); } }
        public static Color Highlight { get { return Dark ? Accent : Color.FromArgb(9, 112, 94); } }
        public static Color Selected { get { return Dark ? Color.FromArgb(42, 69, 67) : Color.FromArgb(218, 244, 235); } }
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

    internal enum ToolbarGlyph
    {
        New = 0xE710, Copy = 0xE8C8, Save = 0xE896, More = 0xE70D, Pen = 0xE70F,
        Undo = 0xE7A7, Settings = 0xE713, Tray = 0xE921, Crop = 0xE7A8, Check = 0xE73E, Cancel = 0xE711
    }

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

    internal sealed class ToolShelf : FlowLayoutPanel
    {
        public ToolShelf()
        {
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            WrapContents = false;
            Anchor = AnchorStyles.None;
            Margin = new Padding(0, 10, 0, 0);
            Padding = new Padding(7, 4, 7, 4);
            DoubleBuffered = true;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Palette.Canvas);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var shape = Palette.Rounded(new RectangleF(.5f, .5f, Width - 1, Height - 1), 14))
            using (var fill = new SolidBrush(Palette.Chrome))
            using (var outline = new Pen(Palette.Line))
            {
                e.Graphics.FillPath(fill, shape);
                e.Graphics.DrawPath(outline, shape);
            }
        }
    }

    internal sealed class PenSwatch : RadioButton
    {
        private readonly Color color;
        private readonly int diameter;
        public PenSwatch(Color color, int diameter)
        {
            this.color = color;
            this.diameter = diameter;
            Appearance = Appearance.Button;
            FlatStyle = FlatStyle.Flat;
            Size = new Size(29, 32);
            Margin = Padding.Empty;
            Cursor = Cursors.Hand;
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Palette.Chrome);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float size = diameter == 0 ? 17 : diameter;
            var dot = new RectangleF((Width - size) / 2f, (Height - size) / 2f, size, size);
            if (diameter > 0 && Checked)
                using (var path = Palette.Rounded(new RectangleF(1, 2, Width - 2, Height - 4), 8))
                using (var fill = new SolidBrush(Palette.Selected)) g.FillPath(fill, path);
            using (var brush = new SolidBrush(diameter == 0 ? color : Checked ? Palette.Highlight : Palette.Ink))
                g.FillEllipse(brush, dot);
            if (diameter == 0)
            {
                using (var outline = new Pen(Color.FromArgb(50, Palette.Ink))) g.DrawEllipse(outline, dot);
                if (Checked)
                    using (var ring = new Pen(Palette.Ink, 1.6f))
                        g.DrawEllipse(ring, RectangleF.Inflate(dot, 3.3f, 3.3f));
            }
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -1, -1), Palette.Ink, Palette.Chrome);
        }
    }

    internal sealed class ToolbarButton : Button
    {
        private static readonly Font icons = CreateIcons();
        private static Font CreateIcons()
        {
            Font font = new Font("Segoe Fluent Icons", 19, GraphicsUnit.Pixel);
            if (font.Name == "Segoe Fluent Icons") return font;
            font.Dispose();
            return new Font("Segoe MDL2 Assets", 19, GraphicsUnit.Pixel);
        }
        internal bool Confirmed { get; set; }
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
            Padding = new Padding(12, 0, 12, 0);
            MinimumSize = new Size(0, 38);
            ApplyTheme();
        }

        internal void ApplyTheme()
        {
            Color color = primary ? Palette.AccentInk : Palette.Ink;
            BackColor = Palette.Chrome;
            ForeColor = color;
            Invalidate();
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            return new Size(Text.Length == 0 ? 36 : ExpandedWidth, Math.Max(38, Font.Height + 12));
        }

        internal int ExpandedWidth
        {
            get { return TextRenderer.MeasureText(caption, Font, Size.Empty, TextFormatFlags.NoPadding).Width + 26 + Padding.Horizontal; }
        }

        internal void SetCompact(bool compact)
        {
            string label = compact ? "" : caption;
            if (Text == label) return;
            AutoSize = !compact;
            Text = label;
            if (compact) Width = 36;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Palette.Chrome);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float leftEdge = RoundLeft ? 0.5f : 0f;
            float rightEdge = RoundRight ? Width - 0.5f : Width;
            var bounds = new RectangleF(leftEdge, 0.5f, rightEdge - leftEdge, Height - 1f);
            using (var shape = Palette.Rounded(bounds, 9, RoundLeft, RoundRight))
            using (var brush = new SolidBrush(primary && Enabled
                ? (pressed && hot ? Palette.AccentPressed : hot ? Palette.AccentHover : Palette.Accent)
                : (pressed && hot ? Palette.Pressed : Active ? Palette.Selected : (hot && Enabled) ? Palette.Hover : Palette.Chrome)))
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
            int gap = textWidth == 0 ? 0 : 8;
            int left = (Width - (18 + gap + textWidth)) / 2;
            Color ink = !Enabled ? Palette.Muted : Active || (Confirmed && !primary) ? Palette.Highlight : ForeColor;
            char icon = (char)(Confirmed ? ToolbarGlyph.Check : symbol);
            TextRenderer.DrawText(e.Graphics, icon.ToString(), icons, new Rectangle(left - 2, 0, 22, Height),
                ink, flags | TextFormatFlags.HorizontalCenter);
            var textBounds = new Rectangle(left + 18 + gap, 0, textWidth + 2, Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, textBounds, ink, flags);
            if (Active)
                using (var mark = new Pen(Palette.Highlight, 2))
                    e.Graphics.DrawLine(mark, Width / 2 - 7, Height - 2, Width / 2 + 7, Height - 2);
        }

        protected override void OnMouseEnter(System.EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(System.EventArgs e) { hot = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
    }
}
