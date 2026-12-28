using System;
using System.Windows;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Controls;
using Forms = System.Windows.Forms;

namespace NodeLatency
{
    internal static class SmokeTests
    {
        static T Field<T>(object o, string name)
            where T : class
        {
            return (T)o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o);
        }

        static void Assert(bool ok, string message)
        {
            if (!ok)
                throw new InvalidOperationException(message);
            Console.WriteLine("PASS " + message);
        }

        // Render only the application's controls and deterministic example data.
        // Do not capture the desktop or copy the connected user's node name.
        static void SavePreview(PanelView view, Window panel, TaskbarReadout reader, Border face)
        {
            var samples = new System.Collections.Generic.List<Reading>();
            DateTime now = DateTime.Now;
            int[] values = { 234, 252, 245, 277, 250, 271, 307, 295, 321, 299, 265, 283 };
            for (int i = 0; i < values.Length; i++)
            {
                samples.Add(new Reading {
                    Name = "示例节点",
                    Taken = now.AddSeconds((i + 1 - values.Length) * 5),
                    Milliseconds = values[i]
                });
            }

            var current = samples[samples.Count - 1];
            view.Render(current, samples, false, false);
            ((TextBlock)panel.FindName("Stamp")).Text = "10:24:30";
            panel.UpdateLayout();
            reader.SetSize(26, false);
            reader.Paint(current);
            face.Measure(new Size(118, 38));
            face.Arrange(new Rect(0, 0, 118, 38));
            face.UpdateLayout();

            var drawing = new DrawingVisual();
            using (DrawingContext context = drawing.RenderOpen())
            {
                var background = new LinearGradientBrush(Color.FromRgb(56, 100, 149), Color.FromRgb(18, 33, 56), 35);
                context.PushClip(new RectangleGeometry(new Rect(0, 0, 336, 278), 14, 14));
                context.DrawRectangle(background, null, new Rect(0, 0, 336, 278));
                context.DrawRectangle(new VisualBrush((Visual)panel.Content) { ViewboxUnits=BrushMappingMode.Absolute,
                    Viewbox=new Rect(0,0,296,201) }, null, new Rect(20, 12, 296, 201));
                context.DrawRectangle(new SolidColorBrush(Color.FromRgb(30, 42, 61)), null, new Rect(0, 220, 336, 58));
                context.DrawRectangle(new VisualBrush(face), null, new Rect(78, 230, 118, 38));
                var pen = new Pen(Brushes.White, 1.5);
                context.DrawLine(pen, new Point(216, 252), new Point(222, 246));
                context.DrawLine(pen, new Point(222, 246), new Point(228, 252));
                var clock = new FormattedText("10:24", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"), 14, Brushes.White, 1d);
                context.DrawText(clock, new Point(250, 249 - clock.Height / 2));
                context.Pop();
            }
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(672, 556, 192, 192, PixelFormats.Pbgra32);
            bmp.Render(drawing);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using (var file = System.IO.File.Create("preview.png")) png.Save(file);
        }

        [STAThread]
        static int Main()
        {
            Forms.Application.EnableVisualStyles();
            var app = new Application
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown
            };
            int exit = 1;
            ProbeTests.Run();
            bool live = Environment.GetEnvironmentVariable("NODELATENCY_TEST_LIVE") == "1";
            Func<Reading> measure = delegate
            {
                return new Reading
                {
                    Name = "Demo",
                    Milliseconds = 283
                };
            };
            if (live)
                measure = new Probe().Measure;
            using (var controller = new MonitorApp(measure))
            {
                PanelView v = Field<PanelView>(controller, "view");
                var reader = Field<TaskbarReadout>(controller, "readout");
                var small = Field<Window>(reader, "win");
                var face = Field<Border>(reader, "face");
                var text = Field<TextBlock>(reader, "digits");
                var testValues = new[]
                {
                    98,
                    283,
                    999,
                    1685,
                    8888,
                    9999
                };
                var keepSize = reader.Size;
                foreach (int size in new[] { 20, 26, 30 })
                {
                    reader.SetSize(size, false);
                    foreach (int number in testValues)
                    {
                        reader.Paint(new Reading { Milliseconds = number });
                        var available = new Size(small.Width, small.Height);
                        face.Measure(available);
                        face.Arrange(new Rect(available));
                        face.UpdateLayout();
                        var bounds = new System.Windows.Media.FormattedText(text.Text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new System.Windows.Media.Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch), text.FontSize, text.Foreground, 1d);
                        if (text.Foreground.ToString() != "#FF4FEF8B" || Badge.Ink(new Reading { Milliseconds = number }) != "#4FEF8B")
                            throw new Exception("Color did not match");
                        if (text.Text != number.ToString() || text.FontSize != size || bounds.Width > text.ActualWidth + 3 || bounds.Height > small.Height + 2)
                            throw new Exception("size " + size + " number " + number + " bounds " + bounds.Width + "x" + bounds.Height + " actual " + text.ActualWidth + "x" + text.ActualHeight);
                        if (number == 1685 || number == 283)
                        {
                            Console.WriteLine(number + " " + size + "px " + text.ActualWidth + "x" + text.ActualHeight + " total " + face.Child.RenderSize + " maxWidth " + (small.Width - 12));
                            if (Environment.GetEnvironmentVariable("RENDER_PREVIEW") == "yes")
                            {
                                var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)small.Width, (int)small.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                                bmp.Render(face);
                                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                                using (var f = System.IO.File.Create("size" + size + "-" + number + ".png"))
                                    enc.Save(f);
                            }
                        }
                    }
                }

                reader.SetSize(keepSize, false);
                Console.WriteLine("PASS 18 layouts with fixed reference color");
                Window w = Field<Window>(v, "panel");
                // Isolate this test window and notification from the normal app.
                w.Opacity = 0;
                var tray = Field<Forms.NotifyIcon>(controller, "tray");
                Assert(!v.Visible && tray.Visible && tray.Icon != null, "tray only on startup");
                tray.Visible = false;
                var start = DateTime.UtcNow;
                var timer = new DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(250)
                };
                timer.Tick += delegate
                {
                    try
                    {
                        var sample = Field<Reading>(controller, "latest");
                        if (sample.State == "测速中" && (DateTime.UtcNow - start).TotalSeconds < 17)
                            return;
                        Assert(sample.Good && tray.Text.Contains(sample.Summary) && reader.DisplayValue == sample.Milliseconds.ToString(), "readout matches tooltip");
                        var sizeMenu = Field<Forms.ToolStripMenuItem>(controller, "sizeMenu");
                        Assert(sizeMenu.DropDownItems.Count == 4, "three sizes plus tray-only fallback");
                        var show = Field<Forms.ToolStripMenuItem>(controller, "show");
                        var pin = Field<Forms.ToolStripMenuItem>(controller, "pin");
                        var pause = Field<Forms.ToolStripMenuItem>(controller, "pause");
                        var interval = Field<Forms.ToolStripMenuItem>(controller, "interval");
                        show.PerformClick();
                        Assert(((TextBlock)w.FindName("Value")).Foreground.ToString() == "#FF51F38B", "floating panel mint");
                        Assert(v.Visible && v.Pinned && ((TextBlock)w.FindName("Value")).Text == sample.Milliseconds.ToString(), "floating value matches tray value");
                        Assert(((Canvas)w.FindName("Plot")).Children.Count >= 5, "chart drawing");
                        if (!live && Environment.GetEnvironmentVariable("RENDER_PREVIEW") == "yes" && v.Pinned)
                            SavePreview(v, w, reader, face);
                        pin.PerformClick();
                        Assert(!v.Pinned, "unpin");
                        pin.PerformClick();
                        Assert(v.Pinned, "pin");
                        ((Button)w.FindName("Hide")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Assert(!v.Visible, "close button hides the panel");
                        controller.Reveal();
                        Assert(v.Visible, "reopening displays the same panel");
                        show.PerformClick();
                        Assert(!v.Visible, "tray toggle hides again");
                        interval.DropDownItems[0].PerformClick();
                        Assert(interval.Text.Contains("5 "), "interval switch to 5 seconds");
                        interval.DropDownItems[1].PerformClick();
                        Assert(interval.Text.Contains("10 "), "interval back to 10 seconds");
                        pause.PerformClick();
                        Assert(tray.Text.Contains("已暂停"), "pause clears stale number");
                        pause.PerformClick();
                        Assert(!tray.Text.Contains("已暂停") && !v.Visible, "resume, still tray only");
                        exit = 0;
                    }
                    catch (Exception e)
                    {
                        Console.WriteLine(e.ToString());
                    }

                    timer.Stop();
                    app.Shutdown();
                };
                timer.Start();
                app.Run();
            }

            Console.WriteLine("Disposed");
            return exit;
        }
    }
}
