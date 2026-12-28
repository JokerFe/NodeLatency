// NodeLatency 1.2 | Taskbar-aligned readout. No shell hooks or injection.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;
using G = System.Drawing;

namespace NodeLatency
{
    internal sealed class TaskbarSlot
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Box
        {
            public int Left, Top, Right, Bottom;
            public int Width
            {
                get
                {
                    return Right - Left;
                }
            }

            public int Height
            {
                get
                {
                    return Bottom - Top;
                }
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr handle, out Box rect);
        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr handle);
        [DllImport("user32.dll")]
        static extern IntPtr GetShellWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr handle, System.Text.StringBuilder output, int size);
        static bool DesktopIsActive(IntPtr window)
        {
            var cls = new System.Text.StringBuilder(80);
            GetClassName(window, cls, cls.Capacity);
            return cls.ToString() == "WorkerW" || cls.ToString() == "Progman";
        }

        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);
        public static void Lift(IntPtr owner)
        {
            if (owner != IntPtr.Zero)
                SetWindowPos(owner, new IntPtr(-1), 0, 0, 0, 0, 0x0013);
        }

        // Only query geometry on the primary taskbar. Never collect names, URLs or window contents.
        sealed class Geometry
        {
            public int Left, Top, Width, TrayLeft, ReservedEnd, NativeLeft, Count;
            public DateTime Updated;
        }

        volatile Geometry measured;
        int measuring;
        DateTime nextRead = DateTime.MinValue;
        bool taskbarActive;
        public bool BringForward;
        public bool Above;
        public string Note = "";
        public int LastX, LastY, BarHeight, LastWidth, LastHeight, Edge, Count;
        static Geometry ReadButtonBounds(IntPtr handle, Box bar, int edge, double scale)
        {
            var root = AutomationElement.FromHandle(handle);
            if (root == null)
                return null;
            var result = new Geometry
            {
                Left = bar.Left,
                Top = bar.Top,
                Width = bar.Width,
                NativeLeft = edge,
                TrayLeft = edge,
                ReservedEnd = bar.Left
            };
            var match = new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem));
            var request = new CacheRequest();
            request.Add(AutomationElement.BoundingRectangleProperty);
            request.Add(AutomationElement.IsOffscreenProperty);
            request.TreeScope = TreeScope.Element;
            request.AutomationElementMode = AutomationElementMode.None;
            List<Rect> bounds = new List<Rect>();
            using (request.Activate())
            {
                var controls = root.FindAll(TreeScope.Descendants, match);
                foreach (AutomationElement item in controls)
                {
                    if (item.Cached.IsOffscreen)
                        continue;
                    Rect r = item.Cached.BoundingRectangle;
                    if (r.IsEmpty || r.Width <= 2 || r.Height <= 2 || r.Width > bar.Width * .42 || r.Right <= bar.Left || r.Left >= bar.Right || r.Bottom < bar.Top + bar.Height * .2 || r.Top > bar.Bottom - bar.Height * .2)
                        continue;
                    bounds.Add(r);
                }
            }

            // Merge consecutive notification buttons. Keep their entire area clear.
            bounds.Sort(delegate (Rect a, Rect b)
            {
                return b.Right.CompareTo(a.Right);
            });
            int x = edge;
            foreach (Rect r in bounds)
            {
                if (r.Right < x - 14 * scale)
                    break;
                if (r.Left < x)
                    x = (int)Math.Floor(r.Left);
            }

            if (x > bar.Left + bar.Width * .60)
                x = Math.Min(x, edge);
            else
                x = edge;
            result.TrayLeft = x;
            foreach (Rect r in bounds)
            {
                if (r.Right <= x + 2)
                    result.ReservedEnd = Math.Max(result.ReservedEnd, (int)Math.Ceiling(r.Right));
            }

            result.Count = bounds.Count;
            result.Updated = DateTime.UtcNow;
            return result;
        }

        void ScheduleRead(IntPtr shell, Box bar, int nativeEdge, double scale)
        {
            if (DateTime.UtcNow < nextRead || Interlocked.CompareExchange(ref measuring, 1, 0) != 0)
                return;
            nextRead = DateTime.UtcNow.AddSeconds(12);
            ThreadPool.QueueUserWorkItem(delegate (object state)
            {
                try
                {
                    var data = ReadButtonBounds(shell, bar, nativeEdge, scale);
                    if (data != null)
                        measured = data;
                }
                catch (Exception)
                {
                }
                finally
                {
                    Interlocked.Exchange(ref measuring, 0);
                }
            });
        }

        public bool Locate(double scale, double width, double height, out Point pos)
        {
            pos = new Point();
            Note = "waiting";
            var shell = FindWindow("Shell_TrayWnd", null);
            Box bar, tr, fr;
            if (shell == IntPtr.Zero || !IsWindowVisible(shell) || !GetWindowRect(shell, out bar))
                return false;
            var screen = Forms.Screen.FromHandle(shell).Bounds;
            if (bar.Width < 400 || bar.Height < 20 || bar.Top >= screen.Bottom - 3 || bar.Bottom <= screen.Top + 3)
                return false;
            var foreground = GetForegroundWindow();
            if (foreground != IntPtr.Zero && foreground != shell && foreground != GetShellWindow() && !IsIconic(foreground) && IsWindowVisible(foreground) && GetWindowRect(foreground, out fr) && fr.Left <= screen.Left && fr.Top <= screen.Top && fr.Right >= screen.Right && fr.Bottom >= screen.Bottom)
            {
                // Desktop shell windows cover the whole monitor too.
                if (!DesktopIsActive(foreground))
                {
                    var displayArea = Forms.Screen.FromHandle(shell).WorkingArea;
                    if (fr.Bottom > displayArea.Bottom + 4 || fr.Top < displayArea.Top - 4)
                    {
                        Note = "fullscreen";
                        return false;
                    }
                }
            }

            BringForward = foreground == shell && !taskbarActive;
            taskbarActive = foreground == shell;
            int gap = (int)Math.Round(9 * scale), w = (int)Math.Round(width * scale), h = (int)Math.Round(height * scale);
            var tray = FindWindowEx(shell, IntPtr.Zero, "TrayNotifyWnd", null);
            bool native = tray != IntPtr.Zero && GetWindowRect(tray, out tr) && tr.Width >= 60 * scale && tr.Left > bar.Left + bar.Width * .5 && tr.Left < bar.Right - 60 * scale;
            int edge = bar.Right;
            if (native && GetWindowRect(tray, out tr))
                edge = tr.Left;
            var layout = measured;
            bool usable = layout != null && layout.Left == bar.Left && layout.Top == bar.Top && layout.Width == bar.Width && layout.NativeLeft == edge && (DateTime.UtcNow - layout.Updated).TotalSeconds < 42;
            if (!usable && layout != null && layout.NativeLeft != edge)
                nextRead = DateTime.MinValue;
            ScheduleRead(shell, bar, edge, scale);
            int reserved = bar.Left;
            Count = 0;
            if (usable)
            {
                edge = Math.Min(edge, layout.TrayLeft);
                reserved = layout.ReservedEnd;
                Count = layout.Count;
            }

            bool haveEdge = native || (usable && edge <= bar.Right - 60 * scale);
            if (!haveEdge)
                edge = bar.Right - (int)Math.Round(Math.Min(620 * scale, bar.Width * .37));
            int x = edge - gap - w;
            bool room = haveEdge && x > reserved + gap && x > bar.Left + bar.Width * .5 && bar.Height >= h + (int)(2 * scale);
            int y = bar.Top + (bar.Height - h) / 2;
            if (!room)
            {
                // A crowded or small taskbar keeps all native controls usable.
                x = Math.Max(screen.Left + gap, Math.Min(screen.Right - w - gap, edge - gap - w));
                y = bar.Top > screen.Top + screen.Height / 2 ? bar.Top - h - gap : bar.Bottom + gap;
            }

            Above = !room;
            Note = room ? (native ? "on-taskbar" : "on-taskbar-layout") : "near-taskbar";
            LastX = x;
            LastY = y;
            Edge = edge;
            BarHeight = bar.Height;
            LastWidth = w;
            LastHeight = h;
            pos = new Point(x / scale, y / scale);
            return true;
        }
    }

    internal sealed class TaskbarReadout
    {
        readonly TaskbarSlot slot = new TaskbarSlot();
        readonly Window win;
        readonly Border face;
        readonly TextBlock digits, unit;
        readonly Ellipse dot;
        readonly double scale;
        readonly Forms.ContextMenuStrip menu;
        readonly Action toggle;
        readonly string settingFile;
        int currentSize;
        bool closed, manualReview;
        int renderCount;
        string label = "";
        public int Size
        {
            get
            {
                return currentSize;
            }
        }

        public bool Visible
        {
            get
            {
                return win.IsVisible;
            }
        }

        public bool Inspecting
        {
            get
            {
                return manualReview;
            }
        }

        public string DisplayValue
        {
            get
            {
                return digits.Text;
            }
        }

        static Brush B(string hex)
        {
            var br = (Brush)new BrushConverter().ConvertFromString(hex);
            br.Freeze();
            return br;
        }

        public TaskbarReadout(Forms.ContextMenuStrip rightClick, Action leftClick, bool verify)
        {
            menu = rightClick;
            toggle = leftClick;
            manualReview = verify;
            settingFile = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "readout-size.txt");
            win = new Window
            {
                Title = "节点延迟 · 任务栏读数",
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                ResizeMode = ResizeMode.NoResize,
                Background = Brushes.Transparent,
                ShowActivated = false,
                Topmost = true,
                ShowInTaskbar = false,
                UseLayoutRounding = true,
                SnapsToDevicePixels = true,
                Cursor = Cursors.Hand,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Focusable = false
            };
            win.SetValue(TextOptions.TextFormattingModeProperty, TextFormattingMode.Display);
            win.SetValue(TextOptions.TextRenderingModeProperty, TextRenderingMode.Grayscale);
            face = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = new LinearGradientBrush(Color.FromRgb(28, 40, 55), Color.FromRgb(22, 32, 46), 90),
                BorderBrush = B("#39485B"),
                BorderThickness = new Thickness(1),
                SnapsToDevicePixels = true,
                Padding = new Thickness(5, 0, 5, 0)
            };
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            dot = new Ellipse
            {
                Height = 8,
                Width = 8,
                Margin = new Thickness(0, 1, 7, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Fill = B("#4DF488")
            };
            digits = new TextBlock
            {
                Text = "···",
                FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
                FontWeight = FontWeights.Bold,
                Foreground = B("#4FEF8B"),
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center
            };
            System.Windows.Documents.Typography.SetNumeralAlignment(digits, FontNumeralAlignment.Tabular);
            unit = new TextBlock
            {
                Text = "ms",
                FontFamily = new FontFamily("Segoe UI Semibold"),
                Foreground = B("#B1B4BB"),
                FontSize = 14,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 5, 0, 0)
            };
            row.Children.Add(dot);
            row.Children.Add(digits);
            row.Children.Add(unit);
            face.Child = row;
            win.Content = face;
            win.MouseLeftButtonUp += delegate (object sender, MouseButtonEventArgs e)
            {
                e.Handled = true;
                toggle();
            };
            win.MouseRightButtonUp += delegate (object sender, MouseButtonEventArgs e)
            {
                e.Handled = true;
                win.Activate();
                menu.Show(Forms.Control.MousePosition, Forms.ToolStripDropDownDirection.AboveLeft);
            };
            win.Closing += delegate (object sender, System.ComponentModel.CancelEventArgs e)
            {
                if (!closed)
                    e.Cancel = true;
            };
            ToolTipService.SetInitialShowDelay(face, 440);
            ToolTipService.SetShowDuration(face, 7000);
            using (var g = G.Graphics.FromHwnd(IntPtr.Zero))
                scale = g.DpiX / 96d;
            int saved = 26;
            try
            {
                int parsed;
                if (File.Exists(settingFile) && int.TryParse(File.ReadAllText(settingFile), out parsed) && (parsed == 20 || parsed == 26 || parsed == 30 || parsed == 0))
                    saved = parsed;
            }
            catch (Exception)
            {
            }

            SetSize(saved, false);
        }

        public void SetSize(int px, bool persist)
        {
            currentSize = px;
            win.Width = px == 30 ? 132 : px == 20 ? 100 : 118;
            win.Height = px == 30 ? 42 : px == 20 ? 32 : 38;
            unit.FontSize = px == 30 ? 16 : px == 20 ? 12 : 14;
            if (persist)
                try
                {
                    File.WriteAllText(settingFile, px.ToString(CultureInfo.InvariantCulture));
                }
                catch (Exception)
                {
                }

            label = "";
        }

        public void Paint(Reading x)
        {
            if (closed)
                return;
            string k = x.Name + "|" + x.Summary + "|" + currentSize;
            if (k != label)
            {
                label = k;
                string value = x.Good ? x.Milliseconds.ToString(CultureInfo.InvariantCulture) : x.State == "测速中" ? "···" : x.State == "已暂停" ? "已暂停" : x.State == "等待 v2rayN" ? "待连接" : x.State == "测试超时" ? "超时" : x.State == "未用代理" ? (x.Name == "直连模式" ? "直连" : "已阻止") : x.State == "正在切换" ? "切换中" : "未连接";
                digits.Text = value;
                digits.FontSize = x.Good ? Math.Max(20, currentSize) : Math.Max(14, currentSize - 8);
                digits.Margin = x.Good ? new Thickness(0, -2, 0, 0) : new Thickness(0);
                unit.Visibility = x.Good ? Visibility.Visible : Visibility.Collapsed;
                digits.Foreground = B(Badge.Ink(x));
                dot.Fill = x.Good ? B("#4DF488") : B(Badge.Ink(x));
                face.ToolTip = x.ShortName + "  ·  " + x.Summary + "\n单击查看走势，右键调字号";
            }

            Position();
            if (manualReview && renderCount < 12 && win.IsVisible)
            {
                renderCount++;
                try
                {
                    win.UpdateLayout();
                    var source = PresentationSource.FromVisual(win);
                    double actualScale = source == null ? scale : source.CompositionTarget.TransformToDevice.M11;
                    string line = String.Format(CultureInfo.InvariantCulture, "State={0} | taskbar height={1} | readout={2}x{3} | xy={4},{5} | tray edge={6} | layout count={7} | scale={8:F2} | text size={9} | width used={10:F0}/{11:F0} | live={12} | time={13:HH:mm:ss} | ink={14}", slot.Note, slot.BarHeight, slot.LastWidth, slot.LastHeight, slot.LastX, slot.LastY, slot.Edge, slot.Count, actualScale, digits.FontSize, ((StackPanel)face.Child).ActualWidth, win.Width - 12, x.Good, DateTime.Now, digits.Foreground.ToString());
                    File.WriteAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "layout-check.txt"), line);
                    if (renderCount == 12)
                        manualReview = false;
                }
                catch (Exception)
                {
                }
            }
        }

        public void Position()
        {
            if (closed)
                return;
            Point at;
            if (currentSize <= 0 || !slot.Locate(scale, win.Width, win.Height, out at))
            {
                if (win.IsVisible)
                    win.Hide();
                return;
            }

            if (win.Left != at.X)
                win.Left = at.X;
            if (win.Top != at.Y)
                win.Top = at.Y;
            if (!win.IsVisible)
                win.Show();
            if (slot.BringForward && !menu.Visible)
                TaskbarSlot.Lift(new WindowInteropHelper(win).Handle);
        }

        public void Close()
        {
            closed = true;
            if (!win.Dispatcher.HasShutdownStarted)
                win.Close();
        }
    }
}
