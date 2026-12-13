using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NormalScissors
{
    internal sealed class CaptureSession : IDisposable
    {
        private const int WheelNotch = 120;
        private const int FastInterval = 45;
        private const int SlowInterval = 150;
        private const int SettleTime = 420;
        private readonly ShadeOverlay shade = new ShadeOverlay();
        private readonly CaptureBadge badge = new CaptureBadge();
        private readonly Timer timer = new Timer { Interval = 18 };
        private readonly Size dragSize = SystemInformation.DragSize;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private int pendingWheel;
        private bool frameMoved;
        private Bitmap frameBuffer;
        private readonly Native.InputHook callback;
        private readonly Native.InputHook keyboardCallback;
        private readonly Action<Bitmap, string> completed;
        private IntPtr hook;
        private IntPtr keyboardHook;
        private Point anchor;
        private Point corner;
        private Point pointer;
        private Rectangle monitor;
        private Rectangle dragBounds;
        private Rectangle selection;
        private Rectangle scrollRegion;
        private Point scrollPoint;
        private IntPtr scrollWindow;
        private bool pressPending;
        private bool dragging;
        private bool released;
        private bool cancelled;
        private bool discardLeftUp;
        private bool discardRightUp;
        private bool scrollStopped;
        private bool overlaysExcluded;
        private bool movingFrame;
        private string hint;
        private string resultNote;
        private ScrollImage scrollImage;
        private ScrollImage discardedScrollImage;
        private int direction;
        private long lastWheel;
        private long nextSample;
        private long mismatchSince = -1;

        public CaptureSession(Action<Bitmap, string> completed)
        {
            this.completed = completed;
            callback = MouseInput;
            keyboardCallback = KeyboardInput;
            shade.Cancelled += delegate { cancelled = true; };
            timer.Tick += Tick;
        }

        public void Start()
        {
            pointer = Cursor.Position;
            monitor = Screen.FromPoint(pointer).Bounds;
            shade.Start(monitor);
            hook = Native.InstallMouseHook(callback);
            if (hook == IntPtr.Zero) throw new Win32Exception();
            keyboardHook = Native.InstallKeyboardHook(keyboardCallback);
            UpdateOverlay();
            bool shadeExcluded = Native.ExcludeCaptureWindow(shade.Handle);
            overlaysExcluded = Native.ExcludeCaptureWindow(badge.Handle) && shadeExcluded;
            timer.Start();
        }

        private IntPtr MouseInput(int code, IntPtr message, IntPtr data)
        {
            if (code < 0) return Native.CallNextHookEx(hook, code, message, data);
            int kind = message.ToInt32();
            if (kind == Native.MouseMove && !pressPending && !dragging)
            {
                // Idle pointer tracking happens on the timer.
                return Native.CallNextHookEx(hook, code, message, data);
            }
            if (kind != Native.MouseMove && kind != Native.LeftDown && kind != Native.LeftUp &&
                kind != Native.RightDown && kind != Native.RightUp && kind != Native.MouseWheel)
                return Native.CallNextHookEx(hook, code, message, data);

            var input = (Native.MouseEvent)Marshal.PtrToStructure(data, typeof(Native.MouseEvent));
            if (input.IsForwarded) return Native.CallNextHookEx(hook, code, message, data);
            if (!released) TrackPointer(input.Position);
            switch (kind)
            {
                case Native.LeftDown:
                    if (!pressPending && !released && !discardLeftUp)
                    {
                        anchor = pointer;
                        corner = anchor;
                        dragBounds = Screen.FromPoint(anchor).Bounds;
                        pressPending = true;
                        hint = null;
                    }
                    return new IntPtr(1);
                case Native.LeftUp:
                    if (discardLeftUp)
                    {
                        discardLeftUp = false;
                        return new IntPtr(1);
                    }
                    if (pressPending)
                    {
                        pressPending = false;
                        if (dragging)
                        {
                            dragging = false;
                            released = true;
                            // Stop at the visible page. Preserve a very short gesture before the first tick.
                            if (direction != 0) pendingWheel = 0;
                        }
                        else
                        {
                            Point click = pointer;
                            // Replay after the original button-up has left the hook.
                            shade.BeginInvoke((MethodInvoker)delegate { ForwardClick(click); });
                        }
                        return new IntPtr(1);
                    }
                    if (released) return new IntPtr(1);
                    return Native.CallNextHookEx(hook, code, message, data);
                case Native.RightDown:
                    if (!pressPending && !released) return Native.CallNextHookEx(hook, code, message, data);
                    RetrySelection();
                    return new IntPtr(1);
                case Native.RightUp:
                    if (!discardRightUp) return Native.CallNextHookEx(hook, code, message, data);
                    discardRightUp = false;
                    return new IntPtr(1);
                case Native.MouseWheel:
                    if (!dragging && !released) return Native.CallNextHookEx(hook, code, message, data);
                    if (dragging && !scrollStopped && input.WheelDelta != 0)
                        QueueWheel(input.WheelDelta);
                    return new IntPtr(1);
                default:
                    return Native.CallNextHookEx(hook, code, message, data);
            }
        }

        private void RetrySelection()
        {
            discardLeftUp = pressPending;
            discardRightUp = true;
            pressPending = dragging = released = false;
            pendingWheel = 0;
            scrollRegion = Rectangle.Empty;
            if (scrollImage != null)
            {
                discardedScrollImage = scrollImage;
                scrollImage = null;
            }
            scrollStopped = false;
            direction = 0;
            nextSample = 0;
            mismatchSince = -1;
            resultNote = null;
            hint = "Выделите область заново";
        }

        private IntPtr KeyboardInput(int code, IntPtr message, IntPtr data)
        {
            if (code >= 0 && Marshal.ReadInt32(data) == (int)Keys.Space)
            {
                int kind = message.ToInt32();
                if ((dragging || movingFrame) && (kind == Native.KeyDown || kind == Native.SystemKeyDown))
                {
                    movingFrame = true;
                    return new IntPtr(1);
                }
                if (movingFrame && (kind == Native.KeyUp || kind == Native.SystemKeyUp))
                {
                    movingFrame = false;
                    return new IntPtr(1);
                }
            }
            return Native.CallNextHookEx(keyboardHook, code, message, data);
        }

        private void TrackPointer(Point position)
        {
            if (pressPending && !dragging && !WithinDragArea(anchor, position))
            {
                dragging = true;
                pointer = anchor;
            }
            if (dragging) MoveSelection(position);
            pointer = position;
        }

        private void MoveSelection(Point position)
        {
            int dx = position.X - pointer.X;
            int dy = position.Y - pointer.Y;
            if (dx == 0 && dy == 0) return;
            if (movingFrame || (keyboardHook == IntPtr.Zero && Native.IsKeyDown((int)Keys.Space)))
            {
                Rectangle frame = SelectionBetween(anchor, corner);
                dx = Math.Max(dragBounds.Left - frame.Left, Math.Min(dx, dragBounds.Right - frame.Right));
                dy = Math.Max(dragBounds.Top - frame.Top, Math.Min(dy, dragBounds.Bottom - frame.Bottom));
                anchor.Offset(dx, dy);
                corner.Offset(dx, dy);
                return;
            }
            corner.X = Math.Max(dragBounds.Left, Math.Min(dragBounds.Right, corner.X + dx));
            corner.Y = Math.Max(dragBounds.Top, Math.Min(dragBounds.Bottom, corner.Y + dy));
        }

        private bool WithinDragArea(Point origin, Point position)
        {
            return Math.Abs(position.X - origin.X) * 2 <= dragSize.Width &&
                Math.Abs(position.Y - origin.Y) * 2 <= dragSize.Height;
        }

        private void ForwardClick(Point click)
        {
            if (hook == IntPtr.Zero || cancelled) return;
            Point current = Cursor.Position;
            if (!WithinDragArea(click, current) ||
                (current != click && Native.WindowFromPoint(click) != Native.WindowFromPoint(current))) return;
            if (!Native.ForwardClick()) hint = "Не удалось передать клик этому окну";
        }

        private void QueueWheel(int delta)
        {
            Rectangle area = scrollRegion.IsEmpty ? SelectionBetween(anchor, corner) : scrollRegion;
            if (area.Width < 40 || area.Height < 100)
            {
                hint = "Растяните рамку выше и прокрутите ещё раз";
                return;
            }
            scrollRegion = area;
            hint = null;
            // Combine high-resolution wheel events. A reversal supersedes unsent steps.
            if (Math.Sign(delta) != Math.Sign(pendingWheel)) pendingWheel = 0;
            pendingWheel = Math.Max(-8 * WheelNotch, Math.Min(8 * WheelNotch, pendingWheel + delta));
        }

        private void Tick(object sender, EventArgs e)
        {
            try { Advance(); }
            catch (Exception exception)
            {
                if (hook == IntPtr.Zero) throw;
                Stop();
                completed(null, "Ошибка при захвате экрана. " + exception.Message);
            }
        }

        private void Advance()
        {
            DisposeDiscardedImage();
            if (cancelled)
            {
                Stop();
                completed(null, null);
                return;
            }
            if (!released) TrackPointer(Cursor.Position);
            UpdateOverlay();

            if (scrollRegion.IsEmpty)
            {
                if (!released) return;
                if (selection.Width < 2 || selection.Height < 2)
                {
                    released = false;
                    return;
                }
                Native.DwmFlush();
                Bitmap result = ReadScreen(selection);
                Stop();
                completed(result, null);
                return;
            }

            if (scrollImage == null)
            {
                Native.DwmFlush();
                scrollImage = new ScrollImage(ReadBackground(), RelativeToMonitor(scrollRegion));
                scrollPoint = new Point(scrollRegion.Left + scrollRegion.Width / 2, scrollRegion.Top + scrollRegion.Height / 2);
                scrollWindow = Native.GetAncestor(Native.WindowFromPoint(scrollPoint), 2);
                lastWheel = clock.ElapsedMilliseconds - SettleTime - 1;
            }

            if (scrollStopped)
            {
                if (released) FinishScroll(resultNote);
                return;
            }

            long now = clock.ElapsedMilliseconds;
            if (now >= nextSample && (now - lastWheel <= SettleTime || mismatchSince >= 0))
            {
                nextSample = now + 30;
                var state = scrollImage.Sample(ReadBackground(), direction);
                if (state == ScrollImage.SampleResult.Added || state == ScrollImage.SampleResult.Shifted)
                    frameMoved = true;
                if (state == ScrollImage.SampleResult.Full)
                {
                    StopScrolling("Достигнут предел размера снимка");
                    return;
                }
                if (state == ScrollImage.SampleResult.NoMatch)
                {
                    if (mismatchSince < 0) mismatchSince = now;
                    if (now - mismatchSince >= 260 && resultNote == null)
                    {
                        pendingWheel = 0;
                        resultNote = "В снимок вошли участки до последнего совпадения";
                        hint = "Прокрутите обратно или отпустите кнопку";
                    }
                }
                else
                {
                    mismatchSince = -1;
                    if (resultNote != null)
                    {
                        hint = null;
                        resultNote = null;
                    }
                }
            }

            bool canRetry = mismatchSince < 0 || resultNote != null;
            if (pendingWheel != 0 && canRetry)
            {
                int step = Math.Max(-WheelNotch, Math.Min(WheelNotch, pendingWheel));
                int nextDirection = -Math.Sign(step);
                // Only accelerate after the previous step produced a matching frame.
                int delay = frameMoved ? FastInterval : SlowInterval;
                if (nextDirection != direction) delay = FastInterval;
                if (now - lastWheel >= delay)
                {
                    if (!ScrollSelection(step))
                    {
                        StopScrolling("Windows не передала прокрутку этому окну");
                        return;
                    }
                    pendingWheel = released ? 0 : pendingWheel - step;
                    frameMoved = false;
                    direction = nextDirection;
                    lastWheel = clock.ElapsedMilliseconds;
                    mismatchSince = -1;
                    hint = null;
                }
            }

            if (released && pendingWheel == 0 && now - lastWheel >= SettleTime &&
                (mismatchSince < 0 || resultNote != null))
                FinishScroll(resultNote);
        }

        private void StopScrolling(string reason)
        {
            scrollStopped = true;
            pendingWheel = 0;
            resultNote = reason;
            hint = reason + "  ·  Отпустите для снимка";
            if (released) FinishScroll(reason);
        }

        private bool ScrollSelection(int delta)
        {
            IntPtr target = Native.WindowFromPoint(scrollPoint);
            if (scrollWindow == IntPtr.Zero || Native.GetAncestor(target, 2) != scrollWindow)
                return false;

            Point current = Cursor.Position;
            if (Native.GetAncestor(Native.GetForegroundWindow(), 2) == scrollWindow &&
                Rectangle.Inflate(scrollRegion, -4, -4).Contains(current))
            {
                IntPtr hovered = Native.WindowFromPoint(current);
                if (hovered == target && Native.ForwardWheel(delta))
                    return true;
            }
            return Native.PostWheel(target, scrollPoint, delta);
        }

        private void FinishScroll(string note)
        {
            Bitmap result = selection.Width >= 2 && selection.Height >= 2
                ? scrollImage.Finish(RelativeToMonitor(selection)) : null;
            Stop();
            completed(result, result != null ? note : null);
        }

        private void UpdateOverlay()
        {
            Rectangle screen = pressPending || released ? dragBounds : Screen.FromPoint(pointer).Bounds;
            if (screen != monitor)
            {
                monitor = screen;
                shade.Bounds = monitor;
            }
            selection = dragging || released ? SelectionBetween(anchor, corner) : Rectangle.Empty;
            shade.UpdateSelection(selection);

            string message = hint;
            if (message == null)
            {
                if (released) message = "Готовим снимок…";
                else if (scrollImage != null) message = String.Format("{0} × {1}  ·  Пробел — сдвиг  ·  ПКМ — заново",
                    selection.Width, selection.Height + scrollImage.Travel);
                else if (dragging) message = "Колесо — прокрутка  ·  Пробел — сдвиг  ·  ПКМ — заново";
                else message = "Потяните мышь для снимка";
            }
            badge.Place(monitor, selection, message, !dragging && !released);
        }

        private static Rectangle SelectionBetween(Point start, Point end)
        {
            return Rectangle.FromLTRB(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y),
                Math.Max(start.X, end.X), Math.Max(start.Y, end.Y));
        }

        private Rectangle RelativeToMonitor(Rectangle area)
        {
            area.Offset(-monitor.Left, -monitor.Top);
            return area;
        }

        private Bitmap ReadBackground()
        {
            if (frameBuffer == null || frameBuffer.Size != monitor.Size)
            {
                if (frameBuffer != null) frameBuffer.Dispose();
                frameBuffer = new Bitmap(monitor.Width, monitor.Height, PixelFormat.Format32bppRgb);
            }
            if (overlaysExcluded) return ReadMonitor();

            shade.Hide();
            badge.Hide();
            try
            {
                Native.DwmFlush();
                return ReadMonitor();
            }
            finally
            {
                shade.Show();
                UpdateOverlay();
            }
        }

        private Bitmap ReadMonitor()
        {
            using (var graphics = Graphics.FromImage(frameBuffer))
                Native.CopyScreen(graphics, monitor);
            return frameBuffer;
        }

        private static Bitmap ReadScreen(Rectangle area)
        {
            var bitmap = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
            try
            {
                using (var graphics = Graphics.FromImage(bitmap))
                    Native.CopyScreen(graphics, area);
                return bitmap;
            }
            catch { bitmap.Dispose(); throw; }
        }

        private void Stop()
        {
            timer.Stop();
            if (hook != IntPtr.Zero)
            {
                Native.UnhookWindowsHookEx(hook);
                hook = IntPtr.Zero;
            }
            if (keyboardHook != IntPtr.Zero)
            {
                Native.UnhookWindowsHookEx(keyboardHook);
                keyboardHook = IntPtr.Zero;
            }
            badge.Hide();
            shade.Hide();
        }

        public void Dispose()
        {
            Stop();
            timer.Dispose();
            if (frameBuffer != null) frameBuffer.Dispose();
            if (scrollImage != null) scrollImage.Dispose();
            DisposeDiscardedImage();
            badge.Dispose();
            shade.Dispose();
        }

        private void DisposeDiscardedImage()
        {
            if (discardedScrollImage == null) return;
            discardedScrollImage.Dispose();
            discardedScrollImage = null;
        }
    }

    internal class OverlayWindow : Form
    {
        public OverlayWindow()
        {
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            DoubleBuffered = true;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                parameters.ExStyle |= Native.NoActivate | Native.ToolWindow | Native.Layered | Native.Transparent;
                return parameters;
            }
        }
    }

    internal sealed class ShadeOverlay : OverlayWindow
    {
        private const int CancelHotkey = 1;
        private Rectangle hole;
        private Size lastSize;
        public event Action Cancelled;

        public ShadeOverlay()
        {
            BackColor = Color.FromArgb(15, 31, 35);
            Opacity = 0.26;
        }

        public void Start(Rectangle monitor)
        {
            Bounds = monitor;
            Show();
            Native.RegisterHotKey(Handle, CancelHotkey, 0x4000, (uint)Keys.Escape);
        }

        public void UpdateSelection(Rectangle selection)
        {
            var local = new Rectangle(selection.X - Left, selection.Y - Top, selection.Width, selection.Height);
            if (selection.Width == 0 || selection.Height == 0) local = Rectangle.Empty;
            if (local == hole && lastSize == ClientSize) return;
            hole = local;
            lastSize = ClientSize;
            Region clipped = null;
            if (!hole.IsEmpty)
            {
                clipped = new Region(ClientRectangle);
                clipped.Exclude(hole);
            }
            Region previous = Region;
            Region = clipped;
            if (previous != null) previous.Dispose();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (hole.IsEmpty) return;
            using (var pen = new Pen(Palette.Accent, 2))
                e.Graphics.DrawRectangle(pen, Rectangle.Inflate(hole, 1, 1));
            using (var marker = new Pen(Color.White, 4))
            {
                Rectangle frame = Rectangle.Inflate(hole, 2, 2);
                int length = Math.Min(12, Math.Min(frame.Width, frame.Height) / 3);
                foreach (int x in new[] { frame.Left, frame.Right })
                foreach (int y in new[] { frame.Top, frame.Bottom })
                {
                    e.Graphics.DrawLine(marker, x, y, x + (x == frame.Left ? length : -length), y);
                    e.Graphics.DrawLine(marker, x, y, x, y + (y == frame.Top ? length : -length));
                }
            }
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == Native.HotkeyMessage)
            {
                int id = message.WParam.ToInt32();
                if (id == CancelHotkey && Cancelled != null) Cancelled();
            }
            base.WndProc(ref message);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            Native.UnregisterHotKey(Handle, CancelHotkey);
            base.OnHandleDestroyed(e);
        }
    }

    internal sealed class CaptureBadge : OverlayWindow
    {
        private string caption;
        private bool showEscape;

        public CaptureBadge()
        {
            BackColor = Palette.Chrome;
            ForeColor = Palette.Ink;
            Font = SystemFonts.MessageBoxFont;
            Opacity = 0.98;
        }

        public void Place(Rectangle monitor, Rectangle selection, string message, bool idle)
        {
            Size measured = TextRenderer.MeasureText(message, Font);
            int width = Math.Min(measured.Width + 34 + (idle ? 50 : 0), monitor.Width - 16);
            int height = measured.Height + 20;
            int x = monitor.Left + (monitor.Width - width) / 2;
            int y = monitor.Top + 22;
            if (selection.Width > 0 && selection.Height > 0)
            {
                if (selection.Top - monitor.Top >= height + 12) y = selection.Top - height - 8;
                else if (monitor.Bottom - selection.Bottom >= height + 12) y = selection.Bottom + 8;
                else if (selection.Left - monitor.Left >= width + 12) x = selection.Left - width - 8;
                else if (monitor.Right - selection.Right >= width + 12) x = selection.Right + 8;
                else { Hide(); return; }
            }
            var bounds = new Rectangle(x, y, width, height);
            if (Bounds != bounds) Bounds = bounds;
            if (caption != message || showEscape != idle)
            {
                caption = message;
                showEscape = idle;
                Invalidate();
            }
            if (!Visible) Show();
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

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var outline = Palette.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 11))
            using (var border = new Pen(Palette.Line))
                e.Graphics.DrawPath(border, outline);
            Rectangle text = showEscape ? new Rectangle(12, 0, Width - 66, Height) : ClientRectangle;
            TextRenderer.DrawText(e.Graphics, caption, Font, text, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis);
            if (!showEscape) return;
            var key = new Rectangle(Width - 48, 7, 37, Height - 14);
            using (var fill = new SolidBrush(Palette.Line))
            using (var shape = Palette.Rounded(key, 5))
                e.Graphics.FillPath(fill, shape);
            TextRenderer.DrawText(e.Graphics, "Esc", Font, key, Palette.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }
}
