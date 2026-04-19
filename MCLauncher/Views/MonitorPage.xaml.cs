using System;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MCLauncher.Services;

namespace MCLauncher.Views
{
    public partial class MonitorPage : Page
    {
        private readonly DispatcherTimer _timer;
        private readonly ObservableCollection<HistoryItem> _cpuHistory = new();
        private readonly ObservableCollection<HistoryItem> _ramHistory = new();
        private const int MaxHistory = 30;

        public MonitorPage()
        {
            InitializeComponent();
            CpuHistoryList.ItemsSource = _cpuHistory;
            RamHistoryList.ItemsSource = _ramHistory;

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _timer.Tick += async (s, e) => await RefreshAsync();
            Loaded += (s, e) => _timer.Start();
            Unloaded += (s, e) => _timer.Stop();
        }

        private async System.Threading.Tasks.Task RefreshAsync()
        {
            try
            {
                var info = await App.PerformanceService.GetSystemPerformanceAsync();

                CpuValueText.Text = $"{info.CpuUsage:F0}%";
                CpuBar.Value = info.CpuUsage;

                RamValueText.Text = $"{info.RamUsage:F0}%";
                RamBar.Value = info.RamUsage;

                TotalRamText.Text = $"{info.TotalRamMB / 1024.0:F1} GB";
                AvailRamText.Text = $"可用: {info.AvailableRamMB / 1024.0:F1} GB";

                GameMemText.Text = info.ProcessMemoryMB > 0
                    ? $"{info.ProcessMemoryMB} MB" : "未运行";
                GameMemText.Foreground = info.ProcessMemoryMB > 0
                    ? System.Windows.Media.Brushes.LightGreen
                    : System.Windows.Media.Brushes.OrangeRed;
                GameStatusText.Text = info.ProcessMemoryMB > 0
                    ? "游戏进程运行中" : "游戏未运行";

                // 添加历史记录
                _cpuHistory.Add(new HistoryItem { Height = Math.Max(4, info.CpuUsage * 1.8) });
                _ramHistory.Add(new HistoryItem { Height = Math.Max(4, info.RamUsage * 1.8) });

                while (_cpuHistory.Count > MaxHistory) _cpuHistory.RemoveAt(0);
                while (_ramHistory.Count > MaxHistory) _ramHistory.RemoveAt(0);
            }
            catch { }
        }

        private class HistoryItem
        {
            public double Height { get; set; }
        }
    }
}
