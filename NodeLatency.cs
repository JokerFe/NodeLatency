using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using G = System.Drawing;
using Drawing2D = System.Drawing.Drawing2D;

[assembly: AssemblyTitle("节点延迟")]
[assembly: AssemblyProduct("节点延迟")]
[assembly: AssemblyDescription("v2rayN / Mihomo 节点延迟监控")]
[assembly: AssemblyVersion("1.2.1.0")]
namespace NodeLatency
{
    internal static class Badge
    {
        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr hIcon);
        [DllImport("user32.dll")]
        static extern int GetSystemMetrics(int nIndex);
        public static string Ink(Reading sample)
        {
            if (!sample.Good)
                return sample.State == "已暂停" || sample.State == "等待 v2rayN" || sample.State == "未用代理" || sample.State == "测速中" ? "#BDD0E6" : "#FF9488";
            return "#4FEF8B";
        }

        // Custom 7-segment glyphs. Integer pixel coordinates keep the number sharp even at 16x16.
        static readonly int[] Glyphs =
        {
            0x3f,
            0x06,
            0x5b,
            0x4f,
            0x66,
            0x6d,
            0x7d,
            0x07,
            0x7f,
            0x6f
        };
        static void Digit(G.Graphics g, G.Brush b, int d, int x, int y, int w, int h, int t)
        {
            int a = Glyphs[d];
            int m = (h - t) / 2;
            if ((a & 1) != 0)
                g.FillRectangle(b, x, y, w, t);
            if ((a & 2) != 0)
                g.FillRectangle(b, x + w - t, y, t, m + t);
            if ((a & 4) != 0)
                g.FillRectangle(b, x + w - t, y + m, t, h - m);
            if ((a & 8) != 0)
                g.FillRectangle(b, x, y + h - t, w, t);
            if ((a & 16) != 0)
                g.FillRectangle(b, x, y + m, t, h - m);
            if ((a & 32) != 0)
                g.FillRectangle(b, x, y, t, m + t);
            if ((a & 64) != 0)
                g.FillRectangle(b, x, y + m, w, t);
            if (d == 1 && w >= 4)
            {
                g.FillRectangle(b, x + w - t - 1, y + t, 1, t);
                g.FillRectangle(b, x + w - t - 1, y + h - t, 1, t);
            }
        }

        public static G.Bitmap Bitmap(Reading s, int size)
        {
            var bmp = new G.Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = G.Graphics.FromImage(bmp))
            using (var back = new G.SolidBrush(G.Color.FromArgb(255, 24, 34, 49)))
            using (var fg = new G.SolidBrush(G.ColorTranslator.FromHtml(Ink(s))))
            using (var path = new Drawing2D.GraphicsPath())
            {
                int r = Math.Max(4, size / 3);
                g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;
                path.AddArc(0, 0, r, r, 180, 90);
                path.AddArc(size - r, 0, r, r, 270, 90);
                path.AddArc(size - r, size - r, r, r, 0, 90);
                path.AddArc(0, size - r, r, r, 90, 90);
                path.CloseFigure();
                g.FillPath(back, path);
                g.SmoothingMode = Drawing2D.SmoothingMode.None;
                if (s.Good && s.Milliseconds < 10000)
                {
                    string n = s.Milliseconds.ToString(CultureInfo.InvariantCulture);
                    int count = n.Length, gap = Math.Max(1, size / 16), pad = size >= 24 ? 1 : 0;
                    int w = Math.Min(size / 2, (size - 2 * pad - gap * (count - 1)) / count);
                    int h = Math.Min((int)Math.Round(size * .69), w * 2 + size / 8);
                    int t = Math.Max(1, Math.Min((w - 1) / 2, (size + 5) / 14));
                    if ((h - t) % 2 != 0)
                        h++;
                    int x = (size - count * w - gap * (count - 1)) / 2, y = (size - h) / 2;
                    foreach (char c in n)
                    {
                        Digit(g, fg, c - '0', x, y, w, h, t);
                        x += gap + w;
                    }
                }
                else if (s.State == "已暂停")
                {
                    g.FillRectangle(fg, size / 4, size / 4, size / 5, size / 2);
                    g.FillRectangle(fg, size * 3 / 5, size / 4, size / 5, size / 2);
                }
                else if (s.State == "测速中")
                {
                    int u = Math.Max(2, size / 7);
                    for (int j = 0; j < 3; j++)
                        g.FillRectangle(fg, (size - 5 * u) / 2 + j * 2 * u, (size - u) / 2, u, u);
                }
                else if (s.State == "等待 v2rayN" || s.State == "未用代理")
                {
                    g.FillRectangle(fg, size / 4, (size - size / 8) / 2, size / 2, size / 8);
                }
                else
                {
                    g.FillRectangle(fg, size * 7 / 16, size / 5, size / 7, size * 3 / 8);
                    g.FillRectangle(fg, size * 7 / 16, size * 11 / 16, size / 7, size / 7);
                }
            }

            return bmp;
        }

        public static G.Icon Icon(Reading s, bool large = false)
        {
            using (G.Bitmap bmp = Bitmap(s, Math.Max(16, GetSystemMetrics(49))))
            {
                if (large && s.Good)
                {
                    using (var g = G.Graphics.FromImage(bmp))
                    using (var pen = new G.Pen(G.ColorTranslator.FromHtml(Ink(s)), 1.9f))
                    {
                        g.Clear(G.Color.Transparent);
                        g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;
                        g.ScaleTransform(bmp.Width / 16f, bmp.Height / 16f);
                        using (var b = new G.SolidBrush(G.Color.FromArgb(255, 24, 34, 49)))
                            g.FillEllipse(b, 0, 0, 16, 16);
                        pen.LineJoin = Drawing2D.LineJoin.Round;
                        pen.StartCap = pen.EndCap = Drawing2D.LineCap.Round;
                        g.DrawLines(pen, new G.PointF[] { new G.PointF(2.5f, 8), new G.PointF(5, 8), new G.PointF(6.5f, 4), new G.PointF(9, 12), new G.PointF(11, 7), new G.PointF(13, 7) });
                    }
                }

                IntPtr handle = bmp.GetHicon();
                try
                {
                    using (var icon = G.Icon.FromHandle(handle))
                        return (G.Icon)icon.Clone();
                }
                finally
                {
                    DestroyIcon(handle);
                }
            }
        }
    }

    internal sealed class PanelView
    {
        const string Markup = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Title='节点延迟' Width='296' Height='201'
    Background='Transparent' AllowsTransparency='True' WindowStyle='None' ShowInTaskbar='False'
    Topmost='True' ShowActivated='False' ResizeMode='NoResize' FontFamily='Segoe UI, Microsoft YaHei UI'
    TextOptions.TextFormattingMode='Display' UseLayoutRounding='True' SnapsToDevicePixels='True'>
    <Window.Resources>
      <Style TargetType='{x:Type Button}'>
        <Setter Property='Background' Value='Transparent'/>
        <Setter Property='Foreground' Value='#B1C0D1'/>
        <Setter Property='FontFamily' Value='Segoe MDL2 Assets'/>
        <Setter Property='FontSize' Value='12'/>
        <Setter Property='Width' Value='26'/><Setter Property='Height' Value='26'/>
        <Setter Property='Cursor' Value='Hand'/>
        <Setter Property='Focusable' Value='False'/>
        <Setter Property='Template'>
          <Setter.Value><ControlTemplate TargetType='{x:Type Button}'>
            <Border x:Name='ButtonFace' CornerRadius='6' Background='{TemplateBinding Background}'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                 <Setter TargetName='ButtonFace' Property='Background' Value='#324356'/>
                 <Setter Property='Foreground' Value='White'/>
              </Trigger>
              <Trigger Property='IsPressed' Value='True'><Setter TargetName='ButtonFace' Property='Background' Value='#4B6278'/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate></Setter.Value>
        </Setter>
      </Style>
    </Window.Resources>
    <Border Margin='10' CornerRadius='16' BorderThickness='1' BorderBrush='#505C6D'
       Padding='15,10,15,12'>
        <Border.Background><LinearGradientBrush StartPoint='0,0' EndPoint='.65,1'>
          <GradientStop Color='#F31E2D43' Offset='0'/><GradientStop Color='#F4233141' Offset='1'/>
        </LinearGradientBrush></Border.Background>
        <Border.Effect><DropShadowEffect Color='#081322' BlurRadius='13' ShadowDepth='3' Opacity='.38'/></Border.Effect>
        <Grid>
          <Grid.RowDefinitions>
            <RowDefinition Height='26'/><RowDefinition Height='54'/>
            <RowDefinition Height='50'/><RowDefinition Height='*'/>
          </Grid.RowDefinitions>
          <Grid Margin='0,0,-5,0'>
            <Grid.ColumnDefinitions>
              <ColumnDefinition Width='16'/><ColumnDefinition Width='*'/>
              <ColumnDefinition Width='27'/><ColumnDefinition Width='27'/>
            </Grid.ColumnDefinitions>
            <Ellipse x:Name='Signal' Width='8' Height='8' HorizontalAlignment='Left' Fill='#51F38B'/>
            <TextBlock x:Name='Node' Grid.Column='1' Text='v2rayN' VerticalAlignment='Center' Foreground='#F1F5FB'
               FontWeight='SemiBold' FontSize='13' TextTrimming='CharacterEllipsis'/>
            <Button x:Name='Pin' Grid.Column='2' Foreground='#51F38B' ToolTip='取消置顶'>
              <Path Data='M 4,1 L 12,1 M 5,1 L 5,6 L 2,9 L 2,10 L 14,10 L 14,9 L 11,6 L 11,1 M 8,10 L 8,15'
                Stroke='{Binding Foreground, ElementName=Pin}' StrokeThickness='1.5' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Width='16' Height='16' RenderTransformOrigin='.5,.5'>
                <Path.RenderTransform><RotateTransform Angle='35'/></Path.RenderTransform>
              </Path>
            </Button>
            <Button x:Name='Hide' Grid.Column='3' Content='&#xE8BB;' ToolTip='收起到托盘'/>
          </Grid>
          <Grid Grid.Row='1'>
            <StackPanel Orientation='Horizontal' VerticalAlignment='Center' HorizontalAlignment='Left'>
              <TextBlock x:Name='Value' FontSize='38' FontWeight='SemiBold' FontFamily='Segoe UI Semibold, Microsoft YaHei UI' Foreground='#51F38B'/>
              <TextBlock x:Name='Unit' Text='ms' FontSize='16' VerticalAlignment='Bottom' Margin='6,0,0,7' Foreground='#B1B4BB'/>
            </StackPanel>
            <StackPanel Orientation='Horizontal' VerticalAlignment='Center' HorizontalAlignment='Right' Margin='0,3,-5,0'>
              <TextBlock x:Name='Stamp' Foreground='#B1C0D1' FontSize='12' VerticalAlignment='Center'/>
              <Button x:Name='Refresh' Content='&#xE72C;' ToolTip='立即测速' Margin='3,0,0,0'/>
            </StackPanel>
          </Grid>
          <Canvas x:Name='Plot' Grid.Row='2' Margin='0,3,0,2' IsHitTestVisible='False'/>
          <Grid Grid.Row='3' VerticalAlignment='Bottom'>
            <TextBlock FontSize='11' Text='最近 60 秒' Foreground='#BFC5CE'/>
            <TextBlock x:Name='Stats' HorizontalAlignment='Right' FontSize='11' Foreground='#BFC5CE'/>
          </Grid>
        </Grid>
    </Border>
</Window>";
        readonly Window panel;
        readonly Canvas plot;
        readonly Button pin, refresh;
        readonly TextBlock node, number, unit, stamp, stats;
        readonly Ellipse signal;
        public bool Closing;
        bool placed;
        public bool Visible
        {
            get
            {
                return panel.IsVisible;
            }
        }

        public bool Pinned
        {
            get
            {
                return panel.Topmost;
            }
        }

        public Action UpdateMenu;
        static Brush BrushOf(string hex)
        {
            return (Brush)new BrushConverter().ConvertFromString(hex);
        }

        T Part<T>(string name)
            where T : class
        {
            return (T)panel.FindName(name);
        }

        public PanelView(Action refreshNow)
        {
            panel = (Window)XamlReader.Parse(Markup);
            plot = Part<Canvas>("Plot");
            pin = Part<Button>("Pin");
            refresh = Part<Button>("Refresh");
            node = Part<TextBlock>("Node");
            number = Part<TextBlock>("Value");
            unit = Part<TextBlock>("Unit");
            stamp = Part<TextBlock>("Stamp");
            stats = Part<TextBlock>("Stats");
            signal = Part<Ellipse>("Signal");
            Part<Button>("Hide").Click += delegate
            {
                Toggle();
            };
            pin.Click += delegate
            {
                TogglePin();
            };
            refresh.Click += delegate
            {
                refreshNow();
            };
            panel.MouseLeftButtonDown += delegate (object sender, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                    try
                    {
                        panel.DragMove();
                    }
                    catch (InvalidOperationException)
                    {
                    }
            };
            panel.KeyDown += delegate (object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                    Toggle();
            };
            panel.Closing += delegate (object sender, System.ComponentModel.CancelEventArgs e)
            {
                if (!Closing)
                {
                    e.Cancel = true;
                    panel.Hide();
                    if (UpdateMenu != null)
                        UpdateMenu();
                }
            };
        }

        public void TogglePin()
        {
            panel.Topmost = !panel.Topmost;
            pin.Foreground = BrushOf(Pinned ? "#51F38B" : "#B1C0D1");
            pin.ToolTip = Pinned ? "取消置顶" : "窗口置顶";
            if (UpdateMenu != null)
                UpdateMenu();
        }

        public void Toggle()
        {
            if (panel.IsVisible)
                panel.Hide();
            else
            {
                Rect rect = SystemParameters.WorkArea;
                if (!placed || panel.Left + panel.Width < SystemParameters.VirtualScreenLeft + 24 || panel.Top + panel.Height < SystemParameters.VirtualScreenTop + 24 || panel.Left > SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 24 || panel.Top > SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 24)
                {
                    panel.Left = rect.Right - panel.Width - 8;
                    panel.Top = rect.Bottom - panel.Height - 8;
                    placed = true;
                }

                panel.Show();
                if (!Pinned)
                    panel.Activate();
            }

            if (UpdateMenu != null)
                UpdateMenu();
        }

        public void Close()
        {
            Closing = true;
            panel.Close();
        }

        public void Render(Reading s, IList<Reading> list, bool busy, bool paused)
        {
            if (!Visible)
                return;
            Brush ink = BrushOf(Badge.Ink(s));
            node.Text = s.ShortName;
            node.ToolTip = s.Name;
            number.Foreground = s.Good ? BrushOf("#51F38B") : ink;
            signal.Fill = s.Good ? BrushOf("#4DF488") : ink;
            number.FontSize = s.Good ? 38 : 19;
            number.Text = s.Good ? s.Milliseconds.ToString() : s.State;
            unit.Visibility = s.Good ? Visibility.Visible : Visibility.Collapsed;
            stamp.Text = busy ? "测速中" : paused ? "" : s.Taken.ToString("HH:mm:ss");
            refresh.IsEnabled = !busy;
            refresh.Opacity = busy ? 0.45 : 1;
            refresh.ToolTip = paused ? "恢复测速" : "立即测速";
            refresh.Content = paused ? "\uE768" : "\uE72C";
            DateTime now = DateTime.Now;
            var all = list.Where(x => x.Taken >= now.AddSeconds(-60) && x.Taken <= now).ToList();
            var valid = all.Where(x => x.Good).ToList();
            stats.Text = valid.Count == 0 ? (paused ? "已暂停" : "等待采样") : "平均 " + Math.Round(valid.Average(x => x.Milliseconds)) + " ms  ·  " + valid.Count + " 次";
            plot.Children.Clear();
            double w = plot.ActualWidth, h = plot.ActualHeight;
            if (w < 16 || h < 12)
                return;
            for (int i = 0; i <= 2; i++)
            {
                double y = Math.Round(3 + (h - 6) * i / 2);
                plot.Children.Add(new Line { X1 = 0, Y1 = y, X2 = w, Y2 = y, Stroke = BrushOf("#2F4052"), StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 2, 4 } });
            }

            if (valid.Count == 0)
                return;
            int lo = valid.Min(x => x.Milliseconds), hi = valid.Max(x => x.Milliseconds);
            double center = (lo + hi) / 2.0, range = Math.Max(100, Math.Max(hi - lo, center * .24));
            var points = new List<Point>();
            Point last = new Point();
            DateTime prior = DateTime.MinValue;
            Brush lineColor = BrushOf("#47EE88");
            foreach (Reading x in all)
            {
                if (!x.Good || (x.Taken - prior).TotalSeconds > 33)
                {
                    Segment(points, lineColor, h);
                    points.Clear();
                    if (!x.Good)
                        continue;
                }

                prior = x.Taken;
                double px = 4 + Math.Min(60, Math.Max(0, 60 - (now - x.Taken).TotalSeconds)) * (w - 8) / 60;
                double py = h / 2 - (x.Milliseconds - center) * (h - 12) / range;
                last = new Point(px, py);
                points.Add(last);
            }

            Segment(points, lineColor, h);
            var halo = new Ellipse
            {
                Width = 12,
                Height = 12,
                Fill = lineColor,
                Opacity = .22
            };
            Canvas.SetLeft(halo, last.X - 6);
            Canvas.SetTop(halo, last.Y - 6);
            plot.Children.Add(halo);
            var dot = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = lineColor
            };
            Canvas.SetLeft(dot, last.X - 3);
            Canvas.SetTop(dot, last.Y - 3);
            plot.Children.Add(dot);
        }

        void Segment(List<Point> pts, Brush ink, double h)
        {
            if (pts.Count == 0)
                return;
            if (pts.Count == 1)
            {
                var p = new Ellipse
                {
                    Width = 4,
                    Height = 4,
                    Fill = ink
                };
                Canvas.SetLeft(p, pts[0].X - 2);
                Canvas.SetTop(p, pts[0].Y - 2);
                plot.Children.Add(p);
                return;
            }

            var area = new PointCollection(pts);
            area.Add(new Point(pts.Last().X, h));
            area.Add(new Point(pts.First().X, h));
            Color c = ((SolidColorBrush)ink).Color;
            var fill = new LinearGradientBrush(Color.FromArgb(88, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B), 90);
            plot.Children.Add(new Polygon { Points = area, Fill = fill });
            plot.Children.Add(new Polyline { Points = new PointCollection(pts), Stroke = ink, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        }
    }

    internal sealed class MonitorApp : IDisposable
    {
        readonly Forms.NotifyIcon tray;
        readonly Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();
        readonly Forms.ToolStripMenuItem title = new Forms.ToolStripMenuItem();
        readonly Forms.ToolStripMenuItem show = new Forms.ToolStripMenuItem();
        readonly Forms.ToolStripMenuItem pin = new Forms.ToolStripMenuItem("悬浮窗置顶");
        readonly Forms.ToolStripMenuItem pause = new Forms.ToolStripMenuItem();
        readonly Forms.ToolStripMenuItem now = new Forms.ToolStripMenuItem("立即测速");
        readonly Forms.ToolStripMenuItem interval = new Forms.ToolStripMenuItem();
        readonly List<Reading> recent = new List<Reading>();
        readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
        readonly DispatcherTimer timer = new DispatcherTimer();
        readonly Func<Reading> measure;
        readonly PanelView view;
        readonly TaskbarReadout readout;
        readonly Forms.ToolStripMenuItem sizeMenu = new Forms.ToolStripMenuItem("任务栏字号");
        G.Icon icon;
        string iconKey = "";
        Reading latest = new Reading
        {
            State = "测速中"
        };
        int seconds = 10, epoch;
        bool busy, paused, closed;
        DateTime next = DateTime.MinValue;
        public MonitorApp(Func<Reading> sampleOnce, bool verify = false)
        {
            measure = sampleOnce;
            view = new PanelView(Manual);
            view.UpdateMenu = Update;
            readout = new TaskbarReadout(menu, view.Toggle, verify);
            foreach (int px in new[]
            {
                20,
                26,
                30,
                0
            }

            )
            {
                int size = px;
                string caption = size == 0 ? "仅显示小图标" : size == 20 ? "中号　20" : size == 26 ? "大号　26" : "特大　30";
                var item = new Forms.ToolStripMenuItem(caption);
                item.Tag = size;
                item.Click += delegate
                {
                    readout.SetSize(size, true);
                    Update();
                };
                sizeMenu.DropDownItems.Add(item);
            }

            title.Enabled = false;
            show.Click += delegate
            {
                view.Toggle();
            };
            pin.Click += delegate
            {
                view.TogglePin();
            };
            pause.Click += delegate
            {
                Pause(!paused);
            };
            now.Click += delegate
            {
                Manual();
            };
            foreach (int sec in new[]
            {
                5,
                10,
                15,
                30
            }

            )
            {
                int n = sec;
                var item = new Forms.ToolStripMenuItem(sec + " 秒");
                item.Tag = sec;
                item.Click += delegate
                {
                    seconds = n;
                    next = DateTime.UtcNow.AddSeconds(n);
                    Update();
                };
                interval.DropDownItems.Add(item);
            }

            menu.Items.Add(title);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(show);
            menu.Items.Add(pin);
            menu.Items.Add(sizeMenu);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(now);
            menu.Items.Add(interval);
            menu.Items.Add(pause);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出监控", null, delegate
            {
                Application.Current.Shutdown();
            });
            tray = new Forms.NotifyIcon
            {
                ContextMenuStrip = menu
            };
            tray.MouseClick += delegate (object sender, Forms.MouseEventArgs e)
            {
                if (e.Button == Forms.MouseButtons.Left)
                    view.Toggle();
            };
            Update();
            tray.Visible = true;
            timer.Interval = TimeSpan.FromSeconds(1);
            timer.Tick += delegate
            {
                Tick();
            };
            timer.Start();
            Tick();
        }

        void Pause(bool p)
        {
            epoch++;
            paused = p;
            next = DateTime.MinValue;
            latest = new Reading
            {
                State = paused ? "已暂停" : "测速中",
                Name = latest.Name
            };
            if (paused)
                recent.Clear();
            Update();
            if (!paused)
                Tick();
        }

        void Manual()
        {
            if (paused)
                Pause(false);
            else
            {
                next = DateTime.MinValue;
                Tick();
            }
        }

        public void Reveal()
        {
            if (!closed && !view.Visible)
                view.Toggle();
        }

        void Tick()
        {
            if (closed)
                return;
            if (!paused && !busy && DateTime.UtcNow >= next)
            {
                int token = epoch;
                busy = true;
                next = DateTime.UtcNow.AddSeconds(seconds);
                if ((DateTime.Now - latest.Taken).TotalSeconds > seconds + 4)
                    latest = new Reading
                    {
                        State = "测速中",
                        Name = latest.Name
                    };
                Update();
                ThreadPool.QueueUserWorkItem(delegate (object arg)
                {
                    Reading sample = measure();
                    if (dispatcher.HasShutdownStarted)
                        return;
                    dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (closed)
                            return;
                        busy = false;
                        if (token == epoch && !paused)
                        {
                            if (latest.Name != sample.Name)
                                recent.Clear();
                            latest = sample;
                            recent.RemoveAll(x => x.Taken < sample.Taken.AddSeconds(-60) || x.Taken > sample.Taken);
                            recent.Add(sample);
                            if (latest.State == "正在切换")
                                next = DateTime.MinValue;
                            else if (next < DateTime.UtcNow)
                                next = DateTime.UtcNow.AddSeconds(1);
                        }

                        Update();
                    }));
                });
            }
            else
            {
                if (readout.Inspecting)
                    readout.Paint(latest);
                else
                    readout.Position();
                if (view.Visible)
                    view.Render(latest, recent, busy, paused);
            }
        }

        void Update()
        {
            if (closed)
                return;
            string name = latest.ShortName.Trim().Replace("\r", " ").Replace("\n", " ").Replace("\0", "");
            if (name.Length > 25)
                name = name.Substring(0, 24) + "…";
            string status = name + "  " + latest.Summary;
            string tip = status + "\n单击切换悬浮窗 · 右键菜单";
            if (tip.Length > 62)
                tip = tip.Substring(0, 62);
            if (tray.Text != tip)
                tray.Text = tip;
            readout.Paint(latest);
            foreach (Forms.ToolStripMenuItem item in sizeMenu.DropDownItems)
                item.Checked = ((int)item.Tag == readout.Size);
            string k = latest.Summary + "|" + readout.Size;
            if (iconKey != k)
            {
                G.Icon fresh = Badge.Icon(latest, readout.Size > 0);
                G.Icon old = icon;
                icon = fresh;
                tray.Icon = icon;
                if (old != null)
                    old.Dispose();
                iconKey = k;
            }

            title.Text = status.Replace("&", "&&");
            show.Text = view.Visible ? "收起悬浮窗" : "显示悬浮窗";
            pin.Checked = view.Pinned;
            pause.Text = paused ? "恢复测速" : "暂停测速";
            now.Text = busy ? "正在测速…" : "立即测速";
            now.Enabled = !busy && !paused;
            interval.Text = "测速间隔  ·  " + seconds + " 秒";
            foreach (Forms.ToolStripMenuItem item in interval.DropDownItems)
                item.Checked = ((int)item.Tag == seconds);
            view.Render(latest, recent, busy, paused);
        }

        public void Dispose()
        {
            if (closed)
                return;
            closed = true;
            timer.Stop();
            tray.Visible = false;
            tray.Dispose();
            if (icon != null)
                icon.Dispose();
            readout.Close();
            menu.Dispose();
            if (!dispatcher.HasShutdownStarted)
                view.Close();
        }
    }

    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();
        [STAThread]
        static void Main(string[] args)
        {
            SetProcessDPIAware();
            bool first;
            using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\NodeLatency_Tray_10814_v1", out first))
            {
                if (!first)
                {
                    wake.Set();
                    return;
                }

                Forms.Application.EnableVisualStyles();
                var app = new Application
                {
                    ShutdownMode = ShutdownMode.OnExplicitShutdown
                };
                Probe probe;
                try
                {
                    probe = new Probe();
                }
                catch (ArgumentException e)
                {
                    MessageBox.Show(e.Message, "节点延迟", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                using (var runner = new MonitorApp(probe.Measure, args.Length == 1 && args[0] == "--check-layout"))
                {
                    RegisteredWaitHandle reg = ThreadPool.RegisterWaitForSingleObject(wake, delegate (object state, bool timedOut)
                    {
                        if (!app.Dispatcher.HasShutdownStarted)
                            app.Dispatcher.BeginInvoke(new Action(runner.Reveal));
                    }, null, Timeout.Infinite, false);
                    try
                    {
                        app.Run();
                    }
                    finally
                    {
                        reg.Unregister(null);
                    }
                }
            }
        }
    }
}
