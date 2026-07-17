using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using MCLauncher.Models;
using MCLauncher.Services;

namespace MCLauncher.Views
{
    public partial class HomePage : Page
    {
        private Process? _gameProcess;
        private LanDiscoveryService? _lanService;
        private List<LanServer> _discoveredServers = new List<LanServer>();

        public HomePage()
        {
            InitializeComponent();
            Loaded += (s, e) => Refresh();
            Unloaded += (s, e) => StopLanDiscovery();
        }

        public void Refresh()
        {
            var config = App.ConfigService.Config;
            var server = config.Server;

            // 服务器信息
            ServerNameText.Text = server.ServerName;
            ServerAddrText.Text = $"{server.Address}:{server.Port}";
            VersionInfoText.Text = $"目标版本: {server.Version} | " +
                $"全屏: {(server.Fullscreen ? "是" : "否")} | " +
                $"自动加入: {(server.AutoJoin ? "是" : "否")}";

            // 账号
            Account? acc = null;
            if (!string.IsNullOrEmpty(config.SelectedAccountId))
                acc = config.Accounts.Find(a => a.Id == config.SelectedAccountId);
            if (acc == null && config.Accounts.Count > 0)
                acc = config.Accounts[0];

            if (acc != null)
            {
                AccountNameText.Text = acc.Username;
                AccountStatusText.Text = "离线模式";
                AvatarInitial.Text = acc.Initial;

                // 如果有皮肤，显示头像
                if (acc.HasSkin && File.Exists(acc.SkinPath))
                {
                    try
                    {
                        var img = new BitmapImage();
                        img.BeginInit();
                        img.CacheOption = BitmapCacheOption.OnLoad;
                        img.UriSource = new Uri(acc.SkinPath);
                        img.EndInit();
                        AvatarBorder.Background = new ImageBrush { ImageSource = img, Stretch = Stretch.UniformToFill };
                    }
                    catch { AvatarBorder.Background = new SolidColorBrush(Color.FromRgb(0x21, 0x26, 0x2D)); }
                }
            }
            else
            {
                AccountNameText.Text = "未选择";
                AccountStatusText.Text = "点击选择或添加账号";
                AvatarInitial.Text = "?";
            }

            // 版本
            GameVersion? ver = null;
            if (!string.IsNullOrEmpty(config.SelectedVersionId))
                ver = config.Versions.Find(v => v.Id == config.SelectedVersionId);
            if (ver == null && config.Versions.Count > 0)
                ver = config.Versions[0];

            if (ver != null)
            {
                VersionNameText.Text = ver.DisplayName;
                VersionTypeText.Text = ver.TypeLabel;
            }
            else
            {
                VersionNameText.Text = "未扫描到版本";
                VersionTypeText.Text = "请在版本管理中扫描";
            }

            // 启动按钮状态
            LaunchBtn.IsEnabled = acc != null && ver != null;
        }

        private void AppendLog(string msg)
        {
            Dispatcher.Invoke(() =>
            {
                var time = DateTime.Now.ToString("HH:mm:ss");
                LogText.Text += $"\n[{time}] {msg}";
                LogScroller.ScrollToEnd();
            });
        }

        // ====== 服务器状态检测 ======
        private CancellationTokenSource? _statusCheckCts;

        private async void CheckStatusBtn_Click(object sender, RoutedEventArgs e)
        {
            // 取消之前的检测
            _statusCheckCts?.Cancel();
            _statusCheckCts = new CancellationTokenSource();
            var ct = _statusCheckCts.Token;

            var server = App.ConfigService.Config.Server;
            SetServerStatus("检测中...", StatusState.Checking);

            try
            {
                var (online, message) = await App.ServerStatusService.CheckServerStatusAsync(
                    server.Address, server.Port);

                if (ct.IsCancellationRequested) return;

                if (online)
                {
                    SetServerStatus("✓ 在线", StatusState.Online);
                }
                else
                {
                    SetServerStatus("✕ 离线", StatusState.Offline);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested)
                {
                    SetServerStatus("✕ 错误", StatusState.Offline);
                    AppendLog($"检测失败: {ex.Message}");
                }
            }
        }

        private enum StatusState { Checking, Online, Offline }

        private void SetServerStatus(string text, StatusState state)
        {
            CheckStatusBtn.IsEnabled = state == StatusState.Offline || state == StatusState.Online;
            CheckStatusBtn.Content = state == StatusState.Checking ? "🔄 检测中..." : "🔄 检测";

            switch (state)
            {
                case StatusState.Checking:
                    ServerStatusDot.Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0xB3, 0x00));
                    ServerStatusBadge.Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x1A));
                    ServerStatusText.Text = text;
                    ServerStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB3, 0x00));
                    break;
                case StatusState.Online:
                    ServerStatusDot.Fill = new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50));
                    ServerStatusBadge.Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x3A, 0x1A));
                    ServerStatusText.Text = text;
                    ServerStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50));
                    break;
                case StatusState.Offline:
                    ServerStatusDot.Fill = new SolidColorBrush(Color.FromRgb(0xE9, 0x45, 0x60));
                    ServerStatusBadge.Background = new SolidColorBrush(Color.FromRgb(0x3A, 0x1A, 0x1A));
                    ServerStatusText.Text = text;
                    ServerStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0xE9, 0x45, 0x60));
                    break;
            }
        }

        // ====== 服务器配置面板 ======
        private void OpenConfigBtn_Click(object sender, RoutedEventArgs e)
        {
            var cfg = App.ConfigService.Config;
            var srv = cfg.Server;
            var theme = cfg.Theme;

            // 填充当前值
            CfgServerName.Text = srv.ServerName;
            CfgServerAddr.Text = srv.Address;
            CfgServerPort.Text = srv.Port.ToString();
            CfgVersion.Text = srv.Version;
            CfgFullscreen.IsChecked = srv.Fullscreen;
            CfgAutoJoin.IsChecked = srv.AutoJoin;

            // 语言
            foreach (ComboBoxItem item in CfgLanguage.Items)
            {
                if (item.Tag?.ToString() == theme.Language)
                { CfgLanguage.SelectedItem = item; break; }
            }

            // 主题色预览
            ThemeColorPreview.Background = new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString(theme.AccentColor));

            // 显示面板（Grid.RowSpan="2"会自动将下方元素推下）
            ServerConfigPanel.Visibility = Visibility.Visible;
        }

        private void ServerConfigPanelClose_Click(object sender, RoutedEventArgs e)
        {
            ServerConfigPanel.Visibility = Visibility.Collapsed;
        }

        private void SaveServerConfig_Click(object sender, RoutedEventArgs e)
        {
            var cfg = App.ConfigService.Config;
            var srv = cfg.Server;

            srv.ServerName = CfgServerName.Text.Trim();
            srv.Address = CfgServerAddr.Text.Trim();
            srv.Version = CfgVersion.Text.Trim();
            srv.Fullscreen = CfgFullscreen.IsChecked == true;
            srv.AutoJoin = CfgAutoJoin.IsChecked == true;

            if (int.TryParse(CfgServerPort.Text.Trim(), out int port))
                srv.Port = port;

            App.ConfigService.Save();

            // 更新主页显示
            ServerNameText.Text = srv.ServerName;
            ServerAddrText.Text = $"{srv.Address}:{srv.Port}";
            VersionInfoText.Text = $"目标版本: {srv.Version} | " +
                $"全屏: {(srv.Fullscreen ? "是" : "否")} | " +
                $"自动加入: {(srv.AutoJoin ? "是" : "否")}";

            // 更新主窗口标题
            if (Window.GetWindow(this) is MainWindow mw)
            {
                mw.LauncherNameText.Text = srv.ServerName;
                mw.Title = $"{srv.ServerName} - XCLauncher";
            }

            AppendLog($"服务器配置已保存: {srv.ServerName} ({srv.Address}:{srv.Port})");

            // 关闭面板
            ServerConfigPanel.Visibility = Visibility.Collapsed;

            // 自动检测状态
            CheckStatusBtn_Click(null!, null!);
        }

        private void CfgLanguage_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CfgLanguage.SelectedItem is ComboBoxItem item && item.Tag is string lang)
            {
                App.ConfigService.Config.Theme.Language = lang;
                App.ConfigService.Save();
            }
        }

        private readonly string[] _themeColors = { "#E94560", "#4A90D9", "#9C27B0", "#4CAF50", "#FF9800", "#00BCD4" };
        private int _themeColorIndex = 0;

        private void ThemeColorPreview_Click(object sender, MouseButtonEventArgs e)
        {
            _themeColorIndex = (_themeColorIndex + 1) % _themeColors.Length;
            var color = _themeColors[_themeColorIndex];
            ThemeColorPreview.Background = new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString(color));
            App.ConfigService.Config.Theme.AccentColor = color;
            App.ConfigService.Save();
            AppendLog($"主题色已切换: {color}");
        }

        private void ServerCard_Click(object sender, MouseButtonEventArgs e)
        {
            // 点击卡片空白处不处理，避免和子元素冲突
            if (e.OriginalSource is FrameworkElement fe && fe.Name == "OpenConfigBtn")
                return;
        }

        private async void LaunchBtn_Click(object sender, RoutedEventArgs e)
        {
            var config = App.ConfigService.Config;
            var server = config.Server;

            Account? acc = null;
            if (!string.IsNullOrEmpty(config.SelectedAccountId))
                acc = config.Accounts.Find(a => a.Id == config.SelectedAccountId);
            if (acc == null && config.Accounts.Count > 0)
                acc = config.Accounts[0];

            GameVersion? ver = null;
            if (!string.IsNullOrEmpty(config.SelectedVersionId))
                ver = config.Versions.Find(v => v.Id == config.SelectedVersionId);
            if (ver == null && config.Versions.Count > 0)
                ver = config.Versions[0];

            if (acc == null)
            { MessageBox.Show("请先在「账号管理」中添加账号！", "提示"); return; }
            if (ver == null)
            { MessageBox.Show("请先在「版本管理」中选择游戏版本！", "提示"); return; }

            // 禁用按钮，防止重复点击
            SetLaunchButtonState("🔄 启动中...", false);
            LaunchProgress.Value = 5;

            AppendLog($"正在启动 Minecraft {ver.Id}...");
            AppendLog($"账号: {acc.Username} (离线模式)");
            AppendLog($"服务器: {server.Address}:{server.Port} ({server.ServerName})");

            try
            {
                await Task.Run(async () =>
                {
                    UpdateProgress(20, "检测Java环境...");

                    var javaPath = App.MinecraftService.FindJava();
                    if (string.IsNullOrEmpty(javaPath))
                    {
                        AppendLog("未检测到Java，正在尝试自动安装...");
                        UpdateProgress(30);

                        var downloaded = await App.JavaDownloadService.DownloadJavaAsync(
                            App.MinecraftService.GetRequiredJavaVersion(ver.Id), ver.Id);

                        if (!downloaded)
                        {
                            Dispatcher.Invoke(() =>
                            {
                                AppendLog("❌ Java自动安装失败，请手动安装Java后重试");
                                MessageBox.Show("Java未安装且自动下载失败。\n请先在「设置」中安装Java，或手动安装后重试。",
                                    "Java缺失", MessageBoxButton.OK, MessageBoxImage.Warning);
                            });
                            return;
                        }
                    }

                    if (javaPath != null)
                    {
                        var javaVer = App.MinecraftService.GetJavaVersion(javaPath);
                        AppendLog($"Java: {javaPath} ({javaVer})");
                    }

                    UpdateProgress(60, "构建启动参数...");

                    var addr = server.AutoJoin ? server.Address : null;
                    var result = App.MinecraftService.LaunchGame(
                        ver, acc, addr, server.Port, server.Fullscreen, ver.TargetFPS);

                    Dispatcher.Invoke(() =>
                    {
                        LaunchProgress.Value = 100;
                        if (result.Success)
                        {
                            _gameProcess = result.GameProcess;
                            AppendLog("✅ 游戏已成功启动！");

                            App.NotificationService.ShowGameStarted(server.ServerName, ver.Id);

                            SetLaunchButtonState("🎮  游戏运行中", false);
                            App.PerformanceService.WatchProcess(result.GameProcess);

                            if (result.GameProcess != null)
                            {
                                result.GameProcess.EnableRaisingEvents = true;
                                result.GameProcess.Exited += GameProcess_Exited;
                            }
                        }
                        else
                        {
                            AppendLog($"❌ 启动失败: {result.Message}");
                            App.NotificationService.ShowError(result.Message);
                            MessageBox.Show(result.Message, "启动失败", MessageBoxButton.OK, MessageBoxImage.Error);
                            ResetLaunchButton();
                        }
                    });
                });
            }
            catch (Exception ex)
            {
                AppendLog($"❌ 启动异常: {ex.Message}");
                ResetLaunchButton();
            }
        }

        private void GameProcess_Exited(object? sender, EventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                AppendLog("游戏已退出");
                ResetLaunchButton();
                _gameProcess = null;
            });
        }

        private void SetLaunchButtonState(string text, bool enabled)
        {
            LaunchBtn.Content = text;
            LaunchBtn.IsEnabled = enabled;
        }

        private void ResetLaunchButton()
        {
            SetLaunchButtonState("🎮  启动游戏", true);
            LaunchProgress.Value = 0;
        }

        private void UpdateProgress(double value, string? logMessage = null)
        {
            Dispatcher.Invoke(() =>
            {
                LaunchProgress.Value = value;
                if (logMessage != null)
                    AppendLog(logMessage);
            });
        }

        // ====== 拖放Mod支持 ======
        private void Page_DragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                var files = (string[])e.Data.GetData(DataFormats.FileDrop);
                var hasMod = files.Any(f => f.EndsWith(".jar", StringComparison.OrdinalIgnoreCase));
                if (hasMod)
                {
                    e.Effects = DragDropEffects.Copy;
                    DropHintBorder.Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x3A, 0x1A));
                    DropHintBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50));
                }
                else
                    e.Effects = DragDropEffects.None;
            }
            e.Handled = true;
        }

        private void Page_Drop(object sender, DragEventArgs e)
        {
            DropHintBorder.Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x1A, 0x2A, 0x3A));
            DropHintBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(0x4A, 0x90, 0xD9));

            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;

            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            var jarFiles = files.Where(f => f.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)).ToArray();

            if (jarFiles.Length == 0) return;

            var config = App.ConfigService.Config;
            GameVersion? ver = null;
            if (!string.IsNullOrEmpty(config.SelectedVersionId))
                ver = config.Versions.Find(v => v.Id == config.SelectedVersionId);
            if (ver == null && config.Versions.Count > 0)
                ver = config.Versions[0];

            if (ver == null)
            { MessageBox.Show("请先在「版本管理」中选择游戏版本！"); return; }

            int added = 0;
            foreach (var jar in jarFiles)
            {
                if (App.MinecraftService.AddModToVersion(jar, ver))
                    added++;
            }

            AppendLog($"已添加 {added} 个Mod到版本 {ver.Id}");
            MessageBox.Show($"已添加 {added} 个Mod文件到 {ver.Id}！\n请重新启动游戏以加载Mod。",
                "Mod添加成功", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // ====== 局域网服务器发现 ======
        private void LanScanBtn_Click(object sender, RoutedEventArgs e)
        {
            if (LanPanel.Visibility == Visibility.Visible)
            {
                StopLanDiscovery();
                LanPanel.Visibility = Visibility.Collapsed;
                Grid.SetRow(AccountVersionGrid, 2);
                Grid.SetRow(((Grid)AccountVersionGrid.Parent).Children[3], 3);
                LanScanBtn.Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x2A, 0x3A));
                return;
            }

            // 显示面板，账号版本选择下移
            LanPanel.Visibility = Visibility.Visible;
            Grid.SetRow(AccountVersionGrid, 3);
            Grid.SetRow(((Grid)AccountVersionGrid.Parent).Children[3], 4);
            LanScanBtn.Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x3A, 0x1A));
            LanScanningIndicator.Visibility = Visibility.Visible;
            LanEmptyText.Text = "正在搜索局域网内的服务器...";
            LanEmptyText.Visibility = Visibility.Visible;
            LanServerList.Children.Clear();

            // 启动局域网发现
            StartLanDiscovery();
        }

        private void LanPanelClose_Click(object sender, RoutedEventArgs e)
        {
            StopLanDiscovery();
            LanPanel.Visibility = Visibility.Collapsed;
            Grid.SetRow(AccountVersionGrid, 2);
            Grid.SetRow(((Grid)AccountVersionGrid.Parent).Children[3], 3);
            LanScanBtn.Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x2A, 0x3A));
        }

        private void StartLanDiscovery()
        {
            StopLanDiscovery();

            _lanService = new LanDiscoveryService();
            _lanService.ServersChanged += OnLanServersChanged;

            _ = Task.Run(async () =>
            {
                await _lanService.StartClientModeAsync();
            });
        }

        private void StopLanDiscovery()
        {
            if (_lanService != null)
            {
                _lanService.ServersChanged -= OnLanServersChanged;
                _lanService.Stop();
                _lanService.Dispose();
                _lanService = null;
            }
        }

        private void OnLanServersChanged(List<LanServer> servers)
        {
            Dispatcher.Invoke(() =>
            {
                _discoveredServers = servers;
                LanServerCount.Text = $" ({servers.Count})";
                LanScanningIndicator.Visibility = Visibility.Visible;

                if (servers.Count == 0)
                {
                    LanEmptyText.Text = "未发现局域网服务器，请确认服务器已开启广播";
                    LanEmptyText.Visibility = Visibility.Visible;
                    LanServerList.Children.Clear();
                    return;
                }

                LanEmptyText.Visibility = Visibility.Collapsed;
                LanScanningIndicator.Visibility = Visibility.Collapsed;

                LanServerList.Children.Clear();
                foreach (var server in servers)
                {
                    var item = CreateLanServerItem(server);
                    LanServerList.Children.Add(item);
                }
            });
        }

        private Border CreateLanServerItem(LanServer server)
        {
            var border = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x21, 0x26, 0x2D)),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 6),
                Cursor = Cursors.Hand,
                Tag = server
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // 图标
            var icon = new TextBlock
            {
                Text = "🎮",
                FontSize = 18,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            // 名称和地址
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(new TextBlock
            {
                Text = server.Name,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White
            });
            stack.Children.Add(new TextBlock
            {
                Text = $"{server.Address}:{server.Port}  |  {server.McVersion}" +
                       (server.PlayerCount > 0 ? $"  |  在线{server.PlayerCount}人" : ""),
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(0x8B, 0x94, 0x9E)),
                Margin = new Thickness(0, 2, 0, 0)
            });
            Grid.SetColumn(stack, 1);
            grid.Children.Add(stack);

            // 连接按钮
            var connectBtn = new Button
            {
                Content = "连接",
                Padding = new Thickness(12, 4, 12, 4),
                FontSize = 12,
                Background = new SolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x32)),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Tag = server
            };
            connectBtn.Click += LanServerConnect_Click;
            connectBtn.Template = CreateButtonTemplate(connectBtn);
            Grid.SetColumn(connectBtn, 2);
            grid.Children.Add(connectBtn);

            border.Child = grid;

            // 点击整行也触发连接
            border.MouseLeftButtonDown += (s, e) =>
            {
                if (e.OriginalSource is FrameworkElement fe && fe.Name == "ConnectBtn") return;
                ConnectToLanServer(server);
            };

            return border;
        }

        private ControlTemplate CreateButtonTemplate(Button btn)
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(cp);
            template.VisualTree = border;
            return template;
        }

        private void LanServerConnect_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is LanServer server)
            {
                ConnectToLanServer(server);
            }
        }

        private void ConnectToLanServer(LanServer server)
        {
            var config = App.ConfigService.Config;

            // 保存当前服务器配置到备份
            config.Server.ServerBackup = new ServerConfig
            {
                Address = config.Server.Address,
                Port = config.Server.Port,
                ServerName = config.Server.ServerName,
                Version = config.Server.Version,
                Fullscreen = config.Server.Fullscreen,
                AutoJoin = config.Server.AutoJoin
            };

            // 切换到局域网服务器
            config.Server.Address = server.Address;
            config.Server.Port = server.Port;
            config.Server.ServerName = server.Name + " (LAN)";
            config.Server.Version = server.McVersion;
            config.Server.Fullscreen = true;
            config.Server.AutoJoin = true;

            App.ConfigService.Save();

            // 更新 UI
            ServerNameText.Text = config.Server.ServerName;
            ServerAddrText.Text = $"{server.Address}:{server.Port}";
            VersionInfoText.Text = $"目标版本: {server.McVersion} | 全屏模式 | 自动加入";
            ServerStatusDot.Fill = new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50));
            ServerStatusText.Text = "✓ 局域网";

            // 关闭面板，恢复位置
            LanPanel.Visibility = Visibility.Collapsed;
            Grid.SetRow(AccountVersionGrid, 2);
            Grid.SetRow(((Grid)AccountVersionGrid.Parent).Children[3], 3);
            LanScanBtn.Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x2A, 0x3A));

            AppendLog($"已切换到局域网服务器: {server.Name} ({server.Address}:{server.Port})");
            StopLanDiscovery();

            MessageBox.Show($"已切换到局域网服务器: {server.Name}\n" +
                            $"地址: {server.Address}:{server.Port}\n" +
                            $"版本: {server.McVersion}\n\n" +
                            $"点击「启动游戏」即可加入！",
                "已连接到局域网服务器", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
