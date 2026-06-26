using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SystemMonitor
{
    public partial class MainWindow : Window
    {
        private DispatcherTimer _timer;
        private PerformanceCounter _cpuCounter;
        private PerformanceCounter _ramCounter;
        private PerformanceCounter[] _networkCounters;
        private long _lastBytesReceived = 0;
        private DateTime _lastCheckTime;

        // 历史数据存储（最多60个数据点）
        private readonly Queue<double> _cpuHistory = new Queue<double>();
        private readonly Queue<double> _memoryHistory = new Queue<double>();
        private readonly Queue<double> _networkHistory = new Queue<double>();
        private const int MaxDataPoints = 60;

        // Windows API 常量和函数
        private static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
        private const int SWP_NOSIZE = 0x0001;
        private const int SWP_NOMOVE = 0x0002;
        private const int SWP_NOACTIVATE = 0x0010;

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        public MainWindow()
        {
            InitializeComponent();
            InitializeCounters();
            InitializeTimer();
            // GetLocalIPAddress();
            PositionWindowTopRight();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            // 将窗口置于底层（桌面图标之上，但在所有窗口之下）
            SetWindowToBottom();
        }

        private void SetWindowToBottom()
        {
            try
            {
                IntPtr hWnd = new WindowInteropHelper(this).Handle;
                // 将窗口放置在 Z 顺序的底部
                SetWindowPos(hWnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"设置窗口位置失败: {ex.Message}");
            }
        }

        private void InitializeCounters()
        {
            try
            {
                // CPU计数器
                _cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
                
                // 内存计数器
                _ramCounter = new PerformanceCounter("Memory", "% Committed Bytes In Use");
                
                // 网络计数器 - 获取所有网络接口
                var category = new PerformanceCounterCategory("Network Interface");
                var instanceNames = category.GetInstanceNames();
                
                _networkCounters = instanceNames
                    .Where(name => !name.Contains("Loopback"))
                    .Select(name => new PerformanceCounter("Network Interface", "Bytes Received/sec", name))
                    .ToArray();
                
                _lastCheckTime = DateTime.Now;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"初始化性能计数器失败: {ex.Message}\n\n请确保以管理员权限运行程序。", 
                    "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void InitializeTimer()
        {
            _timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _timer.Tick += Timer_Tick;
            _timer.Start();
        }

        private void PositionWindowTopRight()
        {
            var workingArea = SystemParameters.WorkArea;
            Left = workingArea.Right - Width - 10;
            Top = workingArea.Top + 10;
        }

        // private void GetLocalIPAddress()
        // {
        //     try
        //     {
        //         var host = Dns.GetHostEntry(Dns.GetHostName());
        //         var ipAddresses = host.AddressList
        //             .Where(ip => ip.AddressFamily == AddressFamily.InterNetwork)
        //             .Select(ip => ip.ToString())
        //             .ToList();

        //         if (ipAddresses.Any())
        //         {
        //             IpText.Text = string.Join(", ", ipAddresses);
        //         }
        //         else
        //         {
        //             IpText.Text = "未获取到";
        //         }
        //     }
        //     catch (Exception ex)
        //     {
        //         IpText.Text = "获取失败";
        //         Debug.WriteLine($"获取IP地址失败: {ex.Message}");
        //     }
        // }

        private void Timer_Tick(object? sender, EventArgs e)
        {
            try
            {
                double cpuUsage = 0;
                double memoryUsage = 0;
                double networkSpeed = 0;

                // 更新CPU使用率
                if (_cpuCounter != null)
                {
                    cpuUsage = _cpuCounter.NextValue();
                    CpuText.Text = $"{cpuUsage:F1}%";
                }

                // 更新内存使用率
                if (_ramCounter != null)
                {
                    memoryUsage = _ramCounter.NextValue();
                    MemoryText.Text = $"{memoryUsage:F1}%";
                }

                // 更新网络速度
                if (_networkCounters != null && _networkCounters.Length > 0)
                {
                    long totalBytes = 0;
                    foreach (var counter in _networkCounters)
                    {
                        totalBytes += (long)counter.NextValue();
                    }

                    var now = DateTime.Now;
                    var elapsed = (now - _lastCheckTime).TotalSeconds;
                    
                    if (elapsed > 0 && _lastBytesReceived > 0)
                    {
                        long bytesPerSecond = (long)((totalBytes - _lastBytesReceived) / elapsed);
                        double kbPerSecond = bytesPerSecond / 1024.0;
                        networkSpeed = kbPerSecond;
                        
                        if (kbPerSecond >= 1024)
                        {
                            NetworkText.Text = $"{kbPerSecond / 1024.0:F2} MB/s";
                        }
                        else
                        {
                            NetworkText.Text = $"{kbPerSecond:F2} KB/s";
                        }
                    }
                    
                    _lastBytesReceived = totalBytes;
                    _lastCheckTime = now;
                }

                // 更新历史数据
                UpdateHistory(_cpuHistory, cpuUsage);
                UpdateHistory(_memoryHistory, memoryUsage);
                UpdateHistory(_networkHistory, networkSpeed);

                // 更新图表
                DrawChart(CpuChart, _cpuHistory, 100);
                DrawChart(MemoryChart, _memoryHistory, 100);
                DrawChart(NetworkChart, _networkHistory, GetMaxNetworkSpeed());
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"更新监控数据时出错: {ex.Message}");
            }
        }

        private void UpdateHistory(Queue<double> history, double value)
        {
            history.Enqueue(value);
            if (history.Count > MaxDataPoints)
            {
                history.Dequeue();
            }
        }

        private double GetMaxNetworkSpeed()
        {
            if (_networkHistory.Count == 0) return 1024; // 默认1MB
            var max = _networkHistory.Max();
            return Math.Max(max * 1.2, 100); // 增加20%作为上限，最小100KB
        }

        private void DrawChart(System.Windows.Controls.Canvas canvas, Queue<double> data, double maxValue)
        {
            canvas.Children.Clear();

            if (data.Count < 2) return;

            var width = canvas.ActualWidth;
            var height = canvas.ActualHeight;

            if (width <= 0 || height <= 0) return;

            var dataArray = data.ToArray();
            var pointSpacing = width / (MaxDataPoints - 1);

            // 绘制网格线
            for (int i = 0; i <= 4; i++)
            {
                var y = height * i / 4;
                var gridLine = new Line
                {
                    X1 = 0,
                    Y1 = y,
                    X2 = width,
                    Y2 = y,
                    Stroke = new SolidColorBrush(Color.FromArgb(30, 0, 255, 0)),
                    StrokeThickness = 1
                };
                canvas.Children.Add(gridLine);
            }

            // 绘制折线
            for (int i = 0; i < dataArray.Length - 1; i++)
            {
                var x1 = i * pointSpacing;
                var y1 = height - (dataArray[i] / maxValue * height);
                var x2 = (i + 1) * pointSpacing;
                var y2 = height - (dataArray[i + 1] / maxValue * height);

                // 确保Y坐标在有效范围内
                y1 = Math.Max(0, Math.Min(height, y1));
                y2 = Math.Max(0, Math.Min(height, y2));

                var line = new Line
                {
                    X1 = x1,
                    Y1 = y1,
                    X2 = x2,
                    Y2 = y2,
                    Stroke = new SolidColorBrush(Color.FromRgb(0, 255, 0)),
                    StrokeThickness = 2
                };
                canvas.Children.Add(line);
            }

            // 绘制填充区域
            var points = new PointCollection();
            points.Add(new Point(0, height));
            
            for (int i = 0; i < dataArray.Length; i++)
            {
                var x = i * pointSpacing;
                var y = height - (dataArray[i] / maxValue * height);
                y = Math.Max(0, Math.Min(height, y));
                points.Add(new Point(x, y));
            }
            
            points.Add(new Point((dataArray.Length - 1) * pointSpacing, height));

            var polygon = new Polygon
            {
                Points = points,
                Fill = new SolidColorBrush(Color.FromArgb(40, 0, 255, 0)),
                Stroke = null
            };
            canvas.Children.Insert(0, polygon);
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // 允许拖拽窗口
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
                // 拖拽后重新设置到底层
                SetWindowToBottom();
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            
            // 清理资源
            _timer?.Stop();
            _cpuCounter?.Dispose();
            _ramCounter?.Dispose();
            
            if (_networkCounters != null)
            {
                foreach (var counter in _networkCounters)
                {
                    counter?.Dispose();
                }
            }
        }
    }
}
