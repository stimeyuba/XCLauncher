using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using MCLauncher.Services;

namespace MCLauncher.Views
{
    public partial class MainWindow : Window
    {
        private Button? _activeNav;
        private DispatcherTimer? _perfTimer;
        private readonly DispatcherTimer _ramTimer;
        private readonly DispatcherTimer _timeTimer;

        public MainWindow()
        {
            InitializeComponent();
            Loaded += MainWindow_Loaded;

            // 时间更新
            _timeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timeTimer.Tick += (s, e) =>
            {
                TimeText.Text = DateTime.Now.ToString("HH:mm");
            };
            _timeTimer.Start();

            // 定期刷新系统资源显示
            _ramTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _ramTimer.Tick += async (s, e) =>
            {
                try
                {
                    var info = await App.PerformanceService.GetSystemPerformanceAsync();
                    CpuText.Text = $"{info.CpuUsage:F0}%";
                    RamText.Text = $"{info.RamUsage:F0}%";
                    GpuText.Text = $"{info.GpuUsage:F0}%";
                    MemoryStatusText.Text = $"📦 内存: {info.UsedRamMB / 1024.0:F1}GB / {info.TotalRamMB / 1024.0:F1}GB";
                }
                catch { }
            };

            // Java检测
            Loaded += (s, e) => DetectJava();
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            // 设置启动器名称
            LauncherNameText.Text = App.ConfigService.Config.Server.ServerName;
            Title = $"{App.ConfigService.Config.Server.ServerName} - XCLauncher";

            // 根据性能设置决定是否启用动效
            if (!App.ConfigService.Config.Theme.EnableAnimations)
            {
                // 动效被禁用，停止动画
            }

            // 启动资源监控
            _ramTimer.Start();

            // 默认页面
            NavigateTo("home");
        }

        private void DetectJava()
        {
            Task.Run(() =>
            {
                var java = App.MinecraftService.FindJava();
                Dispatcher.Invoke(() =>
                {
                    if (!string.IsNullOrEmpty(java))
                    {
                        var ver = App.MinecraftService.GetJavaVersion(java);
                        JavaStatusText.Text = $"☕ Java: {ver}";
                        JavaStatusText.Foreground = System.Windows.Media.Brushes.SlateGray;
                    }
                    else
                    {
                        JavaStatusText.Text = "☕ Java: 未安装";
                        JavaStatusText.Foreground = System.Windows.Media.Brushes.OrangeRed;
                    }
                });
            });
        }

        private void NavigateTo(string page)
        {
            ContentFrame.Navigate(page switch
            {
                "home" => new HomePage(),
                "versions" => new VersionsPage(),
                "accounts" => new AccountsPage(),
                "mods" => new ModsPage(),
                "monitor" => new MonitorPage(),
                _ => new HomePage()
            });
        }

        private void SetActiveNav(Button btn)
        {
            if (_activeNav != null)
                _activeNav.Tag = null;
            btn.Tag = "active";
            _activeNav = btn;
        }

        private void NavHome_Click(object sender, RoutedEventArgs e)
        {
            SetActiveNav(NavHome);
            PageTitleText.Text = "主页";
            NavigateTo("home");
        }

        private void NavVersions_Click(object sender, RoutedEventArgs e)
        {
            SetActiveNav(NavVersions);
            PageTitleText.Text = "版本管理";
            NavigateTo("versions");
        }

        private void NavAccounts_Click(object sender, RoutedEventArgs e)
        {
            SetActiveNav(NavAccounts);
            PageTitleText.Text = "账号管理";
            NavigateTo("accounts");
        }

        private void NavMods_Click(object sender, RoutedEventArgs e)
        {
            SetActiveNav(NavMods);
            PageTitleText.Text = "Mod管理";
            NavigateTo("mods");
        }

        private void NavMonitor_Click(object sender, RoutedEventArgs e)
        {
            SetActiveNav(NavMonitor);
            PageTitleText.Text = "资源监控";
            NavigateTo("monitor");
        }

        private void NavAbout_Click(object sender, RoutedEventArgs e)
        {
            var aboutDialog = new AboutDialog();
            aboutDialog.Owner = this;
            aboutDialog.ShowDialog();
        }

        private void Border_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        private void BtnMinimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private void BtnMaximize_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            _ramTimer.Stop();
            Application.Current.Shutdown();
        }

        private void BtnAbout_Click(object sender, RoutedEventArgs e)
        {
            var aboutDialog = new AboutDialog();
            aboutDialog.Owner = this;
            aboutDialog.ShowDialog();
        }

        protected override void OnClosed(EventArgs e)
        {
            _ramTimer.Stop();
            base.OnClosed(e);
        }
    }
}
