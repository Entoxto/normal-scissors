using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Нормальные ножницы")]
[assembly: System.Reflection.AssemblyProduct("Нормальные ножницы")]
[assembly: System.Reflection.AssemblyVersion("2.3.0.0")]

namespace NormalScissors
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool first;
            using (var startCapture = new EventWaitHandle(false, EventResetMode.AutoReset,
                @"Local\NormalScissors.Select.3", out first))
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
                        delegate { window.RequestCapture(); }, null, Timeout.Infinite, false);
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
        private const int CaptureHotkey = 1;
        private readonly System.Windows.Forms.Timer startTimer = new System.Windows.Forms.Timer { Interval = 140 };
        private readonly NotifyIcon tray;
        private readonly ContextMenuStrip trayMenu;
        private readonly ContextMenuStrip saveMenu = new ContextMenuStrip();
        private readonly ToolTip tooltips = new ToolTip();
        private readonly Icon appIcon;
        private readonly ToolbarButton copy;
        private readonly ToolbarButton quickSave;
        private readonly Button saveOptions;
        private readonly PreviewSurface preview;
        private readonly Label welcome;
        private readonly Label status;
        private CaptureSession capture;
        private Bitmap snapshot;
        private bool hotkeyAvailable;
        private string hotkeyText;
        private bool restoreOnCancel;
        private bool exiting;

        public MainWindow()
        {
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
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty
            };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);

            var toolbar = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty, ColumnCount = 2,
                Padding = new Padding(22, 11, 22, 16), BackColor = Palette.Chrome
            };
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var newCapture = new ToolbarButton("Новый", ToolbarGlyph.New, false)
            {
                Anchor = AnchorStyles.Left, AccessibleName = "Новый снимок"
            };
            newCapture.Click += delegate { BeginCapture(); };
            toolbar.Controls.Add(newCapture, 0, 0);
            var actions = new FlowLayoutPanel
            {
                AutoSize = true, WrapContents = false, Margin = Padding.Empty, Anchor = AnchorStyles.Right,
                BackColor = Palette.Chrome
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
            saveMenu.Items.Add("Сохранить как…", null, delegate { SaveAs(); });
            saveOptions.Click += delegate { saveMenu.Show(saveOptions, new Point(saveOptions.Width, saveOptions.Height),
                ToolStripDropDownDirection.BelowLeft); };
            actions.Controls.AddRange(new Control[] { copy, quickSave, saveOptions });
            toolbar.Controls.Add(actions, 1, 0);
            tooltips.SetToolTip(newCapture, "Новый снимок (Ctrl + N)");
            tooltips.SetToolTip(copy, "Скопировать в буфер обмена (Ctrl + C)");
            tooltips.SetToolTip(quickSave, "Сохранить PNG в «Загрузки» (Ctrl + S)");
            tooltips.SetToolTip(saveOptions, "Выбрать папку и имя файла (Ctrl + Shift + S)");
            ClientSizeChanged += delegate
            {
                int normalWidth = toolbar.Padding.Horizontal + saveOptions.Width + newCapture.ExpandedWidth +
                    newCapture.Margin.Horizontal + copy.ExpandedWidth + copy.Margin.Horizontal + quickSave.ExpandedWidth;
                bool compact = ClientSize.Width < normalWidth;
                newCapture.SetCompact(compact);
                copy.SetCompact(compact);
                quickSave.SetCompact(compact);
            };
            layout.Controls.Add(toolbar, 0, 0);

            preview = new PreviewSurface { Dock = DockStyle.Fill, Margin = Padding.Empty };
            welcome = new Label
            {
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Palette.Ink
            };
            preview.Controls.Add(welcome);
            layout.Controls.Add(preview, 0, 1);

            status = new Label
            {
                Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty, BackColor = Palette.Chrome,
                ForeColor = Palette.Muted, Padding = new Padding(22, 11, 22, 11), AccessibleName = "Статус снимка"
            };
            layout.Controls.Add(status, 0, 2);
            SetButtons(false);

            trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("Новый снимок", null, delegate { BeginCapture(); });
            trayMenu.Items.Add("Открыть", null, delegate { ShowMain(); });
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("Выход", null, delegate { exiting = true; Close(); });
            tray = new NotifyIcon { Text = Text, Icon = Icon, ContextMenuStrip = trayMenu, Visible = true };
            tray.DoubleClick += delegate { ShowMain(); };
            startTimer.Tick += delegate { StartCaptureSession(); };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetWindowAppearance(Handle, Palette.Chrome, Palette.Ink, Palette.Line, Palette.Dark);
            hotkeyAvailable = false;
            foreach (Keys key in new[] { Keys.S, Keys.X, Keys.Z, Keys.N, Keys.A })
            {
                if (!Native.RegisterHotKey(Handle, CaptureHotkey, 0x4003, (uint)key)) continue;
                hotkeyAvailable = true;
                hotkeyText = "Ctrl + Alt + " + key;
                break;
            }
            if (hotkeyAvailable && tray != null) tray.Text = Text + "  ·  " + hotkeyText;
            welcome.Text = "Выделите область и отпустите кнопку.\r\nДля длинного снимка крутите колесо, пока кнопка зажата.";
            if (snapshot == null) status.Text = hotkeyAvailable ? "Новый снимок  ·  " + hotkeyText : "Готово к захвату";
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (hotkeyAvailable) Native.UnregisterHotKey(Handle, CaptureHotkey);
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == Native.HotkeyMessage && message.WParam.ToInt32() == CaptureHotkey)
                BeginCapture();
            base.WndProc(ref message);
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keys)
        {
            switch (keys)
            {
                case Keys.Control | Keys.N: BeginCapture(); return true;
                case Keys.Control | Keys.C: if (snapshot != null) Copy(); return true;
                case Keys.Control | Keys.S: if (snapshot != null) SaveToDownloads(); return true;
                case Keys.Control | Keys.Shift | Keys.S: if (snapshot != null) SaveAs(); return true;
                default: return base.ProcessCmdKey(ref message, keys);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && !exiting)
            {
                e.Cancel = true;
                Hide();
            }
            base.OnFormClosing(e);
        }

        public void RequestCapture()
        {
            try { BeginInvoke((Action)BeginCapture); }
            catch (InvalidOperationException) { }
        }

        private void ShowMain()
        {
            if (capture != null || startTimer.Enabled) return;
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        private void SetButtons(bool enabled)
        {
            copy.Enabled = enabled;
            quickSave.Enabled = enabled;
            saveOptions.Enabled = enabled;
        }

        public void BeginCapture()
        {
            if (capture != null || startTimer.Enabled) return;
            restoreOnCancel = Visible && Native.GetForegroundWindow() == Handle;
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
                if (restoreOnCancel || note != null) ShowMain();
                if (note != null) status.Text = note;
                return;
            }

            Bitmap previous = snapshot;
            snapshot = image;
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
                using (var png = new MemoryStream())
                {
                    snapshot.Save(png, ImageFormat.Png);
                    png.Position = 0;
                    var data = new DataObject();
                    data.SetData(DataFormats.Bitmap, true, snapshot);
                    data.SetData("PNG", false, png);
                    Clipboard.SetDataObject(data, true, 6, 40);
                }
                status.Text = "Скопировано в буфер обмена";
            }
            catch (Exception exception) { status.Text = "Не удалось скопировать. " + exception.Message; }
        }

        private static string SuggestedName()
        {
            return "Снимок " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss");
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
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    snapshot.Save(stream, ImageFormat.Png);
                }
                if (overwrite && File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
                created = false;
                status.Text = "Сохранено в " + path;
            }
            finally
            {
                if (created) File.Delete(temporary);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (capture != null) capture.Dispose();
                startTimer.Dispose();
                tray.Dispose();
                trayMenu.Dispose();
                saveMenu.Dispose();
                tooltips.Dispose();
                if (appIcon != null) appIcon.Dispose();
                if (snapshot != null) snapshot.Dispose();
            }
            base.Dispose(disposing);
        }

    }
}
