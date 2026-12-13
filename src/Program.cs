using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Нормальные ножницы")]
[assembly: System.Reflection.AssemblyProduct("Нормальные ножницы")]
[assembly: System.Reflection.AssemblyVersion("2.5.0.0")]

namespace NormalScissors
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool first;
            using (var startCapture = new EventWaitHandle(false, EventResetMode.AutoReset,
                @"Local\NormalScissors.Run", out first))
            {
                if (!first)
                {
                    startCapture.Set();
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var window = new MainWindow())
                {
                    var handle = window.Handle;
                    window.FormClosed += delegate { Application.ExitThread(); };
                    RegisteredWaitHandle registration = ThreadPool.RegisterWaitForSingleObject(startCapture,
                        delegate { window.RequestActivation(); }, null, Timeout.Infinite, false);
                    try
                    {
                        window.StartCaptureSession();
                        Application.Run();
                    }
                    finally { registration.Unregister(null); }
                }
            }
        }
    }

    internal sealed class MainWindow : Form
    {
        private const string SettingsKey = @"HKEY_CURRENT_USER\Software\NormalScissors";
        private const string AutoCloseSetting = "CloseAfterExport";
        private const string DarkThemeSetting = "DarkTheme";
        private readonly System.Windows.Forms.Timer startTimer = new System.Windows.Forms.Timer { Interval = 140 };
        private readonly ContextMenuStrip saveMenu = new ContextMenuStrip();
        private readonly SettingsPopup settingsPopup;
        private readonly ToolTip tooltips = new ToolTip();
        private readonly Icon appIcon;
        private readonly ToolbarButton copy;
        private readonly ToolbarButton quickSave;
        private readonly ToolbarButton pen;
        private readonly FlowLayoutPanel penPalette;
        private readonly TableLayoutPanel shelfRow;
        private readonly ToolbarButton crop;
        private readonly ToolbarButton undo;
        private readonly Label scale;
        private readonly System.Windows.Forms.Timer feedback = new System.Windows.Forms.Timer { Interval = 1450 };
        private string captureNote;
        private readonly Button saveOptions;
        private readonly PreviewSurface preview;
        private readonly Label welcome;
        private readonly Label status;
        private CaptureSession capture;
        private Bitmap snapshot;
        private NotifyIcon tray;
        private ContextMenuStrip trayMenu;
        private bool closeAfterExport = ReadPreference(AutoCloseSetting, false);

        public MainWindow()
        {
            Palette.Dark = ReadPreference(DarkThemeSetting, Palette.Dark);
            Text = "Нормальные ножницы";
            Font = SystemFonts.MessageBoxFont;
            appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Icon = appIcon ?? SystemIcons.Application;
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(880, 600);
            MinimumSize = new Size(320, 248);
            BackColor = Palette.Chrome;
            KeyPreview = true;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty
            };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);

            var toolbar = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty, ColumnCount = 2,
                Padding = new Padding(16, 8, 16, 11)
            };
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var newCapture = new ToolbarButton("Новый", ToolbarGlyph.New, false)
            {
                Anchor = AnchorStyles.Left, AccessibleName = "Новый снимок"
            };
            newCapture.Click += delegate { BeginCapture(); };
            pen = new ToolbarButton("Перо", ToolbarGlyph.Pen, false)
            {
                Margin = Padding.Empty, AccessibleName = "Перо", AccessibleRole = AccessibleRole.CheckButton
            };
            pen.Click += delegate { SetPenEnabled(!pen.Active); };
            crop = new ToolbarButton("Обрезать", ToolbarGlyph.Crop, false)
            {
                AccessibleName = "Обрезать", Margin = Padding.Empty, AccessibleRole = AccessibleRole.CheckButton
            };
            crop.Click += delegate { ToggleCrop(); };
            undo = new ToolbarButton("", ToolbarGlyph.Undo, false)
            {
                AccessibleName = "Отменить действие", AutoSize = false, Size = new Size(36, 38),
                Padding = Padding.Empty, Margin = Padding.Empty, Visible = false
            };
            undo.Click += delegate { preview.Undo(); preview.Focus(); };
            var editActions = new FlowLayoutPanel
            {
                AutoSize = true, WrapContents = false, Margin = Padding.Empty, Anchor = AnchorStyles.Left
            };
            var separator = new Panel { BackColor = Palette.Line, Size = new Size(1, 20), Margin = new Padding(3, 9, 10, 0) };
            editActions.Controls.AddRange(new Control[] { newCapture, separator, crop, pen, undo });
            toolbar.Controls.Add(editActions, 0, 0);
            var actions = new FlowLayoutPanel
            {
                AutoSize = true, WrapContents = false, Margin = Padding.Empty, Anchor = AnchorStyles.Right
            };
            copy = new ToolbarButton("Копировать", ToolbarGlyph.Copy, false) { AccessibleName = "Копировать" };
            copy.Click += delegate { Copy(); };
            quickSave = new ToolbarButton("Сохранить", ToolbarGlyph.Save, true)
            {
                Margin = Padding.Empty, RoundRight = false, AccessibleName = "Сохранить в Загрузки"
            };
            quickSave.Click += delegate { SaveToDownloads(); };
            saveOptions = new ToolbarButton("", ToolbarGlyph.More, true)
            {
                AccessibleName = "Варианты сохранения", AutoSize = false, Size = new Size(34, 38),
                Padding = Padding.Empty, Margin = Padding.Empty, RoundLeft = false
            };
            saveMenu.ShowImageMargin = false;
            saveMenu.Renderer = new ToolStripProfessionalRenderer(new AppMenuColors());
            saveMenu.ForeColor = Palette.Ink;
            saveMenu.Items.Add("Сохранить как…", null, delegate { SaveAs(); });
            saveOptions.Click += delegate { saveMenu.Show(saveOptions, new Point(saveOptions.Width, saveOptions.Height),
                ToolStripDropDownDirection.BelowLeft); };
            var settings = new ToolbarButton("", ToolbarGlyph.Settings, false)
            {
                AccessibleName = "Настройки", AutoSize = false, Size = new Size(36, 38),
                Padding = Padding.Empty, Margin = new Padding(8, 0, 0, 0)
            };
            settingsPopup = new SettingsPopup(closeAfterExport);
            settingsPopup.AutoCloseChanged += SaveAutoClose;
            settingsPopup.DarkThemeChanged += SetDarkTheme;
            settingsPopup.HideInTrayRequested += HideToTray;
            settings.Click += delegate { settingsPopup.Open(settings, snapshot != null); };
            actions.Controls.AddRange(new Control[] { copy, quickSave, saveOptions, settings });
            toolbar.Controls.Add(actions, 1, 0);
            tooltips.SetToolTip(newCapture, "Новый снимок (Ctrl + N)");
            tooltips.SetToolTip(copy, "Скопировать в буфер обмена (Ctrl + C)");
            tooltips.SetToolTip(quickSave, "Сохранить PNG в «Загрузки» (Ctrl + S)");
            tooltips.SetToolTip(saveOptions, "Выбрать папку и имя файла (Ctrl + Shift + S)");
            tooltips.SetToolTip(pen, "Рисовать на снимке");
            tooltips.SetToolTip(crop, "Обрезать (Ctrl + Shift + X)");
            tooltips.SetToolTip(undo, "Отменить действие (Ctrl + Z)");
            tooltips.SetToolTip(settings, "Настройки");
            ClientSizeChanged += delegate
            {
                const int normalSide = 16;
                const int normalGap = 8;
                // Reserve space for the undo button before the first stroke appears.
                int normalWidth = 2 * normalSide + 3 * normalGap + saveOptions.Width + settings.Width +
                    undo.Width + crop.ExpandedWidth + separator.Width + separator.Margin.Horizontal +
                    newCapture.ExpandedWidth + pen.ExpandedWidth + copy.ExpandedWidth + quickSave.ExpandedWidth;
                bool compact = ClientSize.Width < normalWidth;
                int side = compact ? 4 : normalSide;
                int gap = compact ? 2 : normalGap;
                separator.Visible = !compact;
                toolbar.Padding = new Padding(side, 8, side, 11);
                newCapture.Margin = copy.Margin = new Padding(0, 0, gap, 0);
                settings.Margin = new Padding(gap, 0, 0, 0);
                newCapture.SetCompact(compact);
                pen.SetCompact(compact);
                crop.SetCompact(compact);
                copy.SetCompact(compact);
                quickSave.SetCompact(compact);
            };
            layout.Controls.Add(toolbar, 0, 0);

            preview = new PreviewSurface { Dock = DockStyle.Fill, Margin = Padding.Empty };
            shelfRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Margin = Padding.Empty, AutoSize = true, ColumnCount = 1, RowCount = 1,
                BackColor = Palette.Canvas, Visible = false
            };
            shelfRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            penPalette = new ToolShelf { AccessibleName = "Цвет и толщина пера" };
            AddPenSwatch("Красный", Color.FromArgb(238, 58, 83));
            AddPenSwatch("Синий", Color.FromArgb(52, 126, 249));
            AddPenSwatch("Жёлтый", Color.FromArgb(255, 190, 25));
            AddPenSwatch("Чёрный", Color.Black);
            AddPenSwatch("Белый", Color.White);
            var divider = new Panel { BackColor = Palette.Line, Size = new Size(1, 20), Margin = new Padding(5, 6, 5, 0) };
            penPalette.Controls.Add(divider);
            var thickness = new FlowLayoutPanel
            {
                AutoSize = true, WrapContents = false, Margin = Padding.Empty, AccessibleName = "Толщина пера"
            };
            foreach (int width in new[] { 2, 4, 9, 20 })
            {
                int value = width;
                var choice = new PenSwatch(Color.Empty, width == 20 ? 16 : width + 1)
                {
                    AccessibleName = "Толщина пера " + width, Checked = width == preview.PenWidth
                };
                choice.CheckedChanged += delegate { if (choice.Checked) preview.PenWidth = value; };
                tooltips.SetToolTip(choice, "Толщина пера · " + width);
                thickness.Controls.Add(choice);
            }
            penPalette.Controls.Add(thickness);
            var cropTools = new ToolShelf { Visible = false };
            var accept = new ToolbarButton("Готово", ToolbarGlyph.Check, true) { Margin = new Padding(0, 0, 4, 0) };
            var cancel = new ToolbarButton("Отмена", ToolbarGlyph.Cancel, false) { Margin = Padding.Empty };
            accept.Click += delegate { preview.EndCrop(true); };
            cancel.Click += delegate { preview.EndCrop(false); };
            tooltips.SetToolTip(accept, "Применить обрезку (Enter)");
            tooltips.SetToolTip(cancel, "Отменить обрезку (Esc)");
            cropTools.Controls.AddRange(new Control[] { accept, cancel });
            var shelves = new FlowLayoutPanel { Anchor = AnchorStyles.None, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false, Margin = Padding.Empty };
            shelves.Controls.AddRange(new Control[] { penPalette, cropTools });
            shelfRow.Controls.Add(shelves, 0, 0);
            layout.Controls.Add(shelfRow, 0, 1);
            BackColorChanged += delegate
            {
                divider.BackColor = separator.BackColor = Palette.Line;
                shelfRow.BackColor = Palette.Canvas;
            };
            welcome = new Label
            {
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Palette.Ink,
                Text = "Выделите область и отпустите кнопку.\r\nДля длинного снимка крутите колесо, пока кнопка зажата."
            };
            preview.Controls.Add(welcome);
            layout.Controls.Add(preview, 0, 2);
            preview.EditsChanged += delegate
            {
                crop.Active = preview.Cropping;
                crop.AccessibleDescription = preview.Cropping ? "Применить обрезку" : "Выбрать часть снимка";
                crop.Invalidate();
                pen.Enabled = snapshot != null && !preview.Cropping;
                undo.Visible = preview.HasEdits && !preview.Cropping;
                cropTools.Visible = preview.Cropping;
                penPalette.Visible = !preview.Cropping;
                shelfRow.Visible = pen.Active || preview.Cropping;
                RefreshStatus();
            };
            preview.Resize += delegate { RefreshScale(); };
            ClientSizeChanged += delegate { if (preview.Cropping) RefreshStatus(); };
            feedback.Tick += delegate { RefreshStatus(); };

            status = new Label
            {
                Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty,
                ForeColor = Palette.Muted, Padding = new Padding(16, 8, 0, 9), AccessibleName = "Статус снимка"
            };
            var footer = new TableLayoutPanel
            {
                ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty, AutoSize = true
            };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            scale = new Label
            {
                AutoSize = true, Anchor = AnchorStyles.Right, ForeColor = Palette.Muted,
                Margin = new Padding(8, 0, 16, 0), AccessibleName = "Масштаб предпросмотра"
            };
            footer.Controls.Add(status, 0, 0);
            footer.Controls.Add(scale, 1, 0);
            layout.Controls.Add(footer, 0, 3);
            SetButtons(false);

            startTimer.Tick += delegate { StartCaptureSession(); };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetWindowAppearance(Handle, Palette.Chrome, Palette.Ink, Palette.Line, Palette.Dark);
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keys)
        {
            switch (keys)
            {
                case Keys.Control | Keys.Shift | Keys.X: ToggleCrop(); return true;
                case Keys.Enter:
                case Keys.Escape:
                    if (!preview.Cropping) return base.ProcessCmdKey(ref message, keys);
                    if (keys == Keys.Enter && ActiveControl is Button) return base.ProcessCmdKey(ref message, keys);
                    preview.EndCrop(keys == Keys.Enter);
                    return true;
                case Keys.Control | Keys.N: BeginCapture(); return true;
                case Keys.Control | Keys.C: if (snapshot != null) Copy(); return true;
                case Keys.Control | Keys.S: if (snapshot != null) SaveToDownloads(); return true;
                case Keys.Control | Keys.Shift | Keys.S: if (snapshot != null) SaveAs(); return true;
                case Keys.Control | Keys.Z: preview.Undo(); return true;
                default: return base.ProcessCmdKey(ref message, keys);
            }
        }

        public void RequestActivation()
        {
            try { BeginInvoke((Action)ShowMain); }
            catch (InvalidOperationException) { }
        }

        private void ShowMain()
        {
            if (capture != null || startTimer.Enabled) return;
            if (tray != null) tray.Visible = false;
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        private void SetButtons(bool enabled)
        {
            copy.Enabled = enabled;
            crop.Enabled = pen.Enabled = enabled;
            quickSave.Enabled = enabled;
            saveOptions.Enabled = enabled;
        }

        private void HideToTray()
        {
            if (tray == null)
            {
                trayMenu = new ContextMenuStrip
                {
                    Renderer = new ToolStripProfessionalRenderer(new AppMenuColors()), ForeColor = Palette.Ink
                };
                trayMenu.Items.Add("Открыть снимок", null, delegate { ShowMain(); });
                trayMenu.Items.Add("Выход", null, delegate { Close(); });
                tray = new NotifyIcon { Text = Text, Icon = Icon, ContextMenuStrip = trayMenu };
                tray.DoubleClick += delegate { ShowMain(); };
            }
            tray.Visible = true;
            Hide();
        }

        private void SetPenEnabled(bool enabled)
        {
            pen.Active = enabled;
            pen.AccessibleDescription = enabled ? "Режим рисования включён" : "Рисовать от руки на снимке";
            pen.Invalidate();
            preview.SetPenEnabled(enabled);
            shelfRow.Visible = enabled;
            if (enabled) preview.Focus();
        }

        private void AddPenSwatch(string label, Color color)
        {
            if (penPalette.Controls.Count == 0) preview.PenColor = color;
            var swatch = new PenSwatch(color, 0) { Checked = color == preview.PenColor, AccessibleName = label };
            swatch.CheckedChanged += delegate
            {
                if (swatch.Checked) preview.PenColor = color;
            };
            tooltips.SetToolTip(swatch, label);
            penPalette.Controls.Add(swatch);
        }

        private static bool ReadPreference(string name, bool fallback)
        {
            try
            {
                object value = Registry.GetValue(SettingsKey, name, null);
                return value is int ? (int)value == 1 : fallback;
            }
            catch (Exception) { return fallback; }
        }

        private void SaveAutoClose(bool enabled)
        {
            closeAfterExport = enabled;
            SavePreference(AutoCloseSetting, enabled);
        }

        private void SetDarkTheme(bool enabled)
        {
            Palette.Dark = enabled;
            BackColor = Palette.Chrome;
            preview.BackColor = Palette.Canvas;
            welcome.ForeColor = saveMenu.ForeColor = Palette.Ink;
            status.ForeColor = scale.ForeColor = Palette.Muted;
            if (trayMenu != null) trayMenu.ForeColor = Palette.Ink;
            Palette.RefreshToolbarButtons(this);
            settingsPopup.ApplyTheme();
            Native.SetWindowAppearance(Handle, Palette.Chrome, Palette.Ink, Palette.Line, Palette.Dark);
            Invalidate(true);
            SavePreference(DarkThemeSetting, enabled);
        }

        private void SavePreference(string name, bool enabled)
        {
            try { Registry.SetValue(SettingsKey, name, enabled ? 1 : 0, RegistryValueKind.DWord); }
            catch (Exception exception) { status.Text = "Не удалось запомнить настройку. " + exception.Message; }
        }

        private void ToggleCrop()
        {
            if (snapshot == null) return;
            if (preview.Cropping) preview.EndCrop(true);
            else
            {
                SetPenEnabled(false);
                preview.StartCrop();
            }
            preview.Focus();
        }

        private void RefreshScale()
        {
            if (scale != null && snapshot != null) scale.Text = preview.ScalePercent + " %";
        }

        private void RefreshStatus()
        {
            feedback.Stop();
            copy.Confirmed = quickSave.Confirmed = false;
            copy.Invalidate();
            quickSave.Invalidate();
            if (snapshot == null || status == null) return;
            Size size = preview.OutputSize;
            status.Text = String.Format("{0} × {1} пикс.   ·   {2}", size.Width, size.Height,
                preview.Cropping ? "Обрезка" : "PNG");
            if (preview.Cropping && ClientSize.Width >= 740) status.Text += "   ·   Потяните за край или выделите область";
            else if (captureNote != null) status.Text += "   ·   " + captureNote;
            RefreshScale();
        }

        private void ExportCompleted(string message, ToolbarButton action)
        {
            if (closeAfterExport) Close();
            else
            {
                RefreshStatus();
                action.Confirmed = true;
                action.Invalidate();
                status.Text = message;
                feedback.Start();
            }
        }

        public void BeginCapture()
        {
            if (capture != null || startTimer.Enabled) return;
            Hide();
            startTimer.Start();
        }

        public void StartCaptureSession()
        {
            startTimer.Stop();
            capture = new CaptureSession(CaptureCompleted);
            try { capture.Start(); }
            catch (Exception exception) { CaptureCompleted(null, exception.Message); }
        }

        private void CaptureCompleted(Bitmap image, string note)
        {
            CaptureSession session = capture;
            capture = null;
            session.Dispose();

            if (image == null)
            {
                if (note == null)
                {
                    if (snapshot == null) Close();
                    else ShowMain();
                    return;
                }
                status.Text = note;
                ShowMain();
                return;
            }

            Bitmap previous = snapshot;
            snapshot = image;
            captureNote = note;
            preview.EndCrop(false);
            SetPenEnabled(false);
            preview.ShowImage(snapshot);
            if (previous != null) previous.Dispose();
            welcome.Visible = false;
            SetButtons(true);
            RefreshStatus();
            ShowMain();
            preview.Focus();
        }

        private void Copy()
        {
            if (snapshot == null) return;
            preview.EndCrop(true);
            RefreshStatus();
            try
            {
                using (var annotated = preview.HasEdits ? preview.RenderOutput() : null)
                using (var png = new MemoryStream())
                {
                    Bitmap output = annotated ?? snapshot;
                    output.Save(png, ImageFormat.Png);
                    png.Position = 0;
                    var data = new DataObject();
                    data.SetData(DataFormats.Bitmap, true, output);
                    data.SetData("PNG", false, png);
                    Clipboard.SetDataObject(data, true, 6, 40);
                }
            }
            catch (Exception exception)
            {
                status.Text = "Не удалось скопировать. " + exception.Message;
                return;
            }
            ExportCompleted("Скопировано в буфер обмена", copy);
        }

        private static string SuggestedName()
        {
            return "Снимок " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff");
        }

        private void SaveToDownloads()
        {
            if (snapshot == null) return;
            try
            {
                string folder = Native.DownloadsFolder();
                Directory.CreateDirectory(folder);
                string name = SuggestedName();
                string path = Path.Combine(folder, name + ".png");
                for (int suffix = 2; File.Exists(path); suffix++)
                    path = Path.Combine(folder, name + " (" + suffix + ").png");
                SaveImage(path, false);
            }
            catch (Exception exception) { status.Text = "Не удалось сохранить. " + exception.Message; }
        }

        private void SaveAs()
        {
            if (snapshot == null) return;
            try
            {
                using (var dialog = new SaveFileDialog
                {
                    Title = "Сохранить снимок", Filter = "Изображение PNG (*.png)|*.png",
                    InitialDirectory = Native.DownloadsFolder(), FileName = SuggestedName() + ".png",
                    DefaultExt = "png", AddExtension = true
                })
                {
                    if (dialog.ShowDialog(this) == DialogResult.OK) SaveImage(dialog.FileName, true);
                }
            }
            catch (Exception exception) { status.Text = "Не удалось сохранить. " + exception.Message; }
        }

        private void SaveImage(string path, bool overwrite)
        {
            preview.EndCrop(true);
            RefreshStatus();
            string temporary = Path.Combine(Path.GetDirectoryName(path), Path.GetRandomFileName());
            bool created = false;
            try
            {
                using (var annotated = preview.HasEdits ? preview.RenderOutput() : null)
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    (annotated ?? snapshot).Save(stream, ImageFormat.Png);
                }
                if (overwrite && File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
                created = false;
            }
            finally
            {
                if (created) File.Delete(temporary);
            }
            ExportCompleted("Сохранено в " + path, quickSave);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (capture != null) capture.Dispose();
                feedback.Dispose();
                startTimer.Dispose();
                if (tray != null) tray.Dispose();
                if (trayMenu != null) trayMenu.Dispose();
                saveMenu.Dispose();
                settingsPopup.Dispose();
                tooltips.Dispose();
                if (appIcon != null) appIcon.Dispose();
                if (snapshot != null) snapshot.Dispose();
            }
            base.Dispose(disposing);
        }

    }
}
