using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace NormalScissors
{
    internal sealed class SettingsPopup : ToolStripDropDown
    {
        private readonly SettingsToggle darkTheme;
        private readonly ToolbarButton tray;
        private readonly Font headingFont;
        private readonly TableLayoutPanel layout;
        private readonly Label exportDetail;
        private readonly Panel divider;
        public event Action<bool> AutoCloseChanged;
        public event Action<bool> DarkThemeChanged;
        public event Action HideInTrayRequested;

        public SettingsPopup(bool closeAfterExport)
        {
            AccessibleName = "Настройки";
            Font = SystemFonts.MessageBoxFont;
            BackColor = Palette.Chrome;
            Padding = new Padding(1);
            Renderer = new SettingsRenderer();
            headingFont = new Font(Font, FontStyle.Bold);

            const string detail = "После копирования или сохранения";
            int width = Math.Max(310, TextRenderer.MeasureText(detail, Font).Width + 79);
            layout = new TableLayoutPanel
            {
                ColumnCount = 2, RowCount = 4,
                Size = new Size(width, 167), Margin = Padding.Empty, Padding = new Padding(14, 8, 14, 8)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 55));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            layout.Controls.Add(new Label
            {
                Text = "Тёмная тема", Font = headingFont, Anchor = AnchorStyles.Left,
                AutoSize = true, Margin = Padding.Empty
            }, 0, 0);
            darkTheme = new SettingsToggle
            {
                Checked = Palette.Dark, Anchor = AnchorStyles.Right, AccessibleName = "Тёмная тема"
            };
            darkTheme.CheckedChanged += delegate { if (DarkThemeChanged != null) DarkThemeChanged(darkTheme.Checked); };
            layout.Controls.Add(darkTheme, 1, 0);

            var text = new FlowLayoutPanel
            {
                AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false,
                Anchor = AnchorStyles.Left, Margin = Padding.Empty
            };
            text.Controls.Add(new Label
            {
                Text = "Автозакрытие", Font = headingFont,
                AutoSize = true, Margin = Padding.Empty
            });
            exportDetail = new Label
            {
                Text = detail, AutoSize = true, Margin = new Padding(0, 3, 0, 0)
            };
            text.Controls.Add(exportDetail);
            var autoClose = new SettingsToggle
            {
                Checked = closeAfterExport, Anchor = AnchorStyles.Right,
                AccessibleName = "Автозакрытие после копирования или сохранения"
            };
            autoClose.CheckedChanged += delegate { if (AutoCloseChanged != null) AutoCloseChanged(autoClose.Checked); };
            layout.Controls.Add(text, 0, 1);
            layout.Controls.Add(autoClose, 1, 1);

            divider = new Panel
            {
                Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 5)
            };
            layout.Controls.Add(divider, 0, 2);
            layout.SetColumnSpan(divider, 2);
            tray = new ToolbarButton("Убрать в трей", ToolbarGlyph.Tray, false)
            {
                Anchor = AnchorStyles.Left, Margin = Padding.Empty
            };
            tray.Click += delegate
            {
                Close(ToolStripDropDownCloseReason.ItemClicked);
                if (HideInTrayRequested != null) HideInTrayRequested();
            };
            layout.Controls.Add(tray, 0, 3);
            layout.SetColumnSpan(tray, 2);

            Items.Add(new ToolStripControlHost(layout)
            {
                AutoSize = false, Size = layout.Size, Margin = Padding.Empty, Padding = Padding.Empty
            });
            ApplyTheme();
        }

        public void ApplyTheme()
        {
            BackColor = layout.BackColor = Palette.Chrome;
            layout.ForeColor = Palette.Ink;
            exportDetail.ForeColor = Palette.Muted;
            divider.BackColor = Palette.Line;
            tray.ApplyTheme();
            Invalidate(true);
        }

        public void Open(Control anchor, bool hasSnapshot)
        {
            if (Visible)
            {
                Close();
                return;
            }
            tray.Enabled = hasSnapshot;
            Show(anchor, new Point(anchor.Width, anchor.Height + 4), ToolStripDropDownDirection.BelowLeft);
            darkTheme.Focus();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (Width < 24 || Height < 24) return;
            using (var shape = Palette.Rounded(ClientRectangle, 11))
            {
                Region previous = Region;
                Region = new Region(shape);
                if (previous != null) previous.Dispose();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) headingFont.Dispose();
            base.Dispose(disposing);
        }

        private sealed class SettingsRenderer : ToolStripRenderer
        {
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                e.Graphics.Clear(Palette.Chrome);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var bounds = new RectangleF(0.5f, 0.5f, e.ToolStrip.Width - 1f, e.ToolStrip.Height - 1f);
                using (var border = Palette.Rounded(bounds, 11))
                using (var pen = new Pen(Palette.Line))
                    e.Graphics.DrawPath(pen, border);
            }
        }
    }

    internal sealed class SettingsToggle : CheckBox
    {
        public SettingsToggle()
        {
            Size = new Size(46, 34);
            Margin = Padding.Empty;
            Cursor = Cursors.Hand;
            FlatStyle = FlatStyle.Flat;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var track = new RectangleF(2f, (Height - 22f) / 2f, Width - 4f, 22f);
            Color on = Palette.Dark ? Palette.Accent : Palette.AccentInk;
            using (var shape = Palette.Rounded(track, 11f))
            using (var fill = new SolidBrush(Checked ? on : Palette.Hover))
            using (var outline = new Pen(Focused && ShowFocusCues ? Palette.Muted : Palette.Line))
            using (var knob = new SolidBrush(Checked ? (Palette.Dark ? Palette.AccentInk : Color.White) : Palette.Muted))
            {
                e.Graphics.FillPath(fill, shape);
                if (!Checked || (Focused && ShowFocusCues)) e.Graphics.DrawPath(outline, shape);
                float x = Checked ? track.Right - 18f : track.Left + 4f;
                e.Graphics.FillEllipse(knob, x, track.Top + 4f, 14f, 14f);
            }
        }
    }
}
