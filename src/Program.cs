using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Нормальные ножницы")]
[assembly: System.Reflection.AssemblyProduct("Нормальные ножницы")]
[assembly: System.Reflection.AssemblyVersion("2.4.4.0")]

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
        private readonly Label penColorLabel;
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
            ClientSize = new Size(850, 580);
            MinimumSize = new Size(320, 210);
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
                Padding = new Padding(22, 11, 22, 16)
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
            var undo = new ToolbarButton("", ToolbarGlyph.Undo, false)
            {
                AccessibleName = "Отменить последний штрих", AutoSize = false, Size = new Size(38, 38),
                Padding = Padding.Empty, Margin = new Padding(4, 0, 0, 0), Visible = false
            };
            undo.Click += delegate { preview.UndoInk(); preview.Focus(); };
            var editActions = new FlowLayoutPanel
            {
                AutoSize = true, WrapContents = false, Margin = Padding.Empty, Anchor = AnchorStyles.Left
            };
            editActions.Controls.AddRange(new Control[] { newCapture, pen, undo });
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
                AccessibleName = "Варианты сохранения", AutoSize = false, Size = new Size(38, 38),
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
                AccessibleName = "Настройки", AutoSize = false, Size = new Size(38, 38),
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
            tooltips.SetToolTip(undo, "Отменить последний штрих");
            tooltips.SetToolTip(settings, "Настройки");
            ClientSizeChanged += delegate
            {
                const int normalSide = 22;
                const int normalGap = 8;
                // Reserve space for the undo button before the first stroke appears.
                int normalWidth = 2 * normalSide + 3 * normalGap + saveOptions.Width + settings.Width +
                    undo.Width + undo.Margin.Horizontal +
                    newCapture.ExpandedWidth + pen.ExpandedWidth + copy.ExpandedWidth + quickSave.ExpandedWidth;
                bool compact = ClientSize.Width < normalWidth;
                int side = compact ? 7 : normalSide;
                int gap = compact ? 4 : normalGap;
                toolbar.Padding = new Padding(side, 11, side, 16);
                newCapture.Margin = copy.Margin = new Padding(0, 0, gap, 0);
                settings.Margin = new Padding(gap, 0, 0, 0);
                newCapture.SetCompact(compact);
                pen.SetCompact(compact);
                copy.SetCompact(compact);
                quickSave.SetCompact(compact);
            };
            layout.Controls.Add(toolbar, 0, 0);

            preview = new PreviewSurface { Dock = DockStyle.Fill, Margin = Padding.Empty };
            penPalette = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = Padding.Empty,
                Padding = new Padding(22, 0, 22, 10), Visible = false
            };
            penColorLabel = new Label
            {
                Text = "Цвет пера", ForeColor = Palette.Muted, AutoSize = true, Margin = new Padding(0, 6, 6, 0)
            };
            penPalette.Controls.Add(penColorLabel);
            AddPenSwatch("Красный", Color.Crimson);
            AddPenSwatch("Синий", Color.RoyalBlue);
            AddPenSwatch("Жёлтый", Color.Gold);
            layout.Controls.Add(penPalette, 0, 1);
            welcome = new Label
            {
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Palette.Ink,
                Text = "Выделите область и отпустите кнопку.\r\nДля длинного снимка крутите колесо, пока кнопка зажата."
            };
            preview.Controls.Add(welcome);
            layout.Controls.Add(preview, 0, 2);
            preview.InkChanged += delegate { undo.Visible = preview.HasInk; };

            status = new Label
            {
                Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty,
                ForeColor = Palette.Muted, Padding = new Padding(22, 11, 22, 11), AccessibleName = "Статус снимка"
            };
            layout.Controls.Add(status, 0, 3);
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
                case Keys.Control | Keys.N: BeginCapture(); return true;
                case Keys.Control | Keys.C: if (snapshot != null) Copy(); return true;
                case Keys.Control | Keys.S: if (snapshot != null) SaveToDownloads(); return true;
                case Keys.Control | Keys.Shift | Keys.S: if (snapshot != null) SaveAs(); return true;
                case Keys.Control | Keys.Z: preview.UndoInk(); return true;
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
            pen.Enabled = enabled;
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
            penPalette.Visible = enabled;
            if (enabled) preview.Focus();
        }

        private void AddPenSwatch(string label, Color color)
        {
            var swatch = new PenSwatch(color) { Checked = color == preview.PenColor, AccessibleName = label };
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
            status.ForeColor = penColorLabel.ForeColor = Palette.Muted;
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

        private void ExportCompleted(string message)
        {
            if (closeAfterExport) Close();
            else status.Text = message;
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
            SetPenEnabled(false);
            preview.ShowImage(snapshot);
            if (previous != null) previous.Dispose();
            welcome.Visible = false;
            SetButtons(true);
            status.Text = String.Format("{0} × {1} пикс.   ·   PNG", image.Width, image.Height);
            if (note != null) status.Text += "   ·   " + note;
            ShowMain();
            preview.Focus();
        }

        private void Copy()
        {
            if (snapshot == null) return;
            try
            {
                using (var annotated = preview.HasInk ? preview.RenderWithInk() : null)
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
            ExportCompleted("Скопировано в буфер обмена");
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
            string temporary = Path.Combine(Path.GetDirectoryName(path), Path.GetRandomFileName());
            bool created = false;
            try
            {
                using (var annotated = preview.HasInk ? preview.RenderWithInk() : null)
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
            ExportCompleted("Сохранено в " + path);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (capture != null) capture.Dispose();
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
