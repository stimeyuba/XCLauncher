using System;
using System.Windows;
using System.Windows.Controls;
using MCLauncher.Models;

namespace MCLauncher.Views
{
    public partial class SettingsPage : Page
    {
        public SettingsPage()
        {
            InitializeComponent();
            Loaded += (s, e) => LoadSettings();
        }

        private void LoadSettings()
        {
            var cfg = App.ConfigService.Config;
            var srv = cfg.Server;
            var theme = cfg.Theme;
            var game = cfg.Game;
            var win = cfg.Window;

            ServerNameInput.Text = srv.ServerName;
            ServerAddrInput.Text = srv.Address;
            ServerPortInput.Text = srv.Port.ToString();
            VersionInput.Text = srv.Version;
            FullscreenCheck.IsChecked = srv.Fullscreen;
            AutoJoinCheck.IsChecked = srv.AutoJoin;

            MaxMemInput.Text = game.DefaultMaxMemory.ToString();
            AnimCheck.IsChecked = theme.EnableAnimations;
            GlassCheck.IsChecked = theme.EnableGlassEffect;
            VersionIsolationCheck.IsChecked = game.EnableVersionIsolation;
            AutoJavaCheck.IsChecked = game.AutoJavaDownload;

            // 窗口设置
            HideOnGameCheck.IsChecked = win.HideOnGameStart;
            ShowOnExitCheck.IsChecked = win.ShowOnGameExit;
            LockRatioCheck.IsChecked = win.LockAspectRatio;

            // 语言设置
            foreach (ComboBoxItem item in LanguageSelector.Items)
            {
                if (item.Tag?.ToString() == theme.Language)
                {
                    LanguageSelector.SelectedItem = item;
                    break;
                }
            }

            // 颜色选择（默认红色）
            ColorRed.IsChecked = true;
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var cfg = App.ConfigService.Config;

            // 服务器
            cfg.Server.ServerName = ServerNameInput.Text.Trim();
            cfg.Server.Address = ServerAddrInput.Text.Trim();
            if (int.TryParse(ServerPortInput.Text, out int port))
                cfg.Server.Port = Math.Clamp(port, 1, 65535);
            cfg.Server.Version = VersionInput.Text.Trim();
            cfg.Server.Fullscreen = FullscreenCheck.IsChecked ?? true;
            cfg.Server.AutoJoin = AutoJoinCheck.IsChecked ?? true;

            // 游戏
            if (int.TryParse(MaxMemInput.Text, out int mem))
                cfg.Game.DefaultMaxMemory = Math.Clamp(mem, 512, 16384);

            cfg.Game.EnableVersionIsolation = VersionIsolationCheck.IsChecked ?? false;
            cfg.Game.AutoJavaDownload = AutoJavaCheck.IsChecked ?? true;

            // 主题
            cfg.Theme.EnableAnimations = AnimCheck.IsChecked ?? true;
            cfg.Theme.EnableGlassEffect = GlassCheck.IsChecked ?? true;

            // 窗口设置
            cfg.Window.HideOnGameStart = HideOnGameCheck.IsChecked ?? true;
            cfg.Window.ShowOnGameExit = ShowOnExitCheck.IsChecked ?? true;
            cfg.Window.LockAspectRatio = LockRatioCheck.IsChecked ?? true;

            // 颜色
            if (ColorPurple.IsChecked == true) cfg.Theme.AccentColor = "#9C27B0";
            else if (ColorGreen.IsChecked == true) cfg.Theme.AccentColor = "#4CAF50";
            else if (ColorOrange.IsChecked == true) cfg.Theme.AccentColor = "#FF9800";
            else if (ColorRed.IsChecked == true) cfg.Theme.AccentColor = "#E94560";
            else if (ColorTeal.IsChecked == true) cfg.Theme.AccentColor = "#00BCD4";
            else cfg.Theme.AccentColor = "#E94560";

            // 版本内存同步
            foreach (var v in cfg.Versions)
            {
                v.MaxMemoryMB = cfg.Game.DefaultMaxMemory;
                v.MinMemoryMB = Math.Min(cfg.Game.DefaultMinMemory, cfg.Game.DefaultMaxMemory);
                v.使用版本隔离 = cfg.Game.EnableVersionIsolation;
                
                // 如果启用版本隔离但没有设置隔离目录，则自动创建
                if (v.使用版本隔离 && string.IsNullOrEmpty(v.Version独立目录))
                {
                    v.Version独立目录 = cfg.GetVersionIsolatedDir(v.Id, cfg.MinecraftDirectory);
                }
            }

            App.ConfigService.Save();

            // 更新主窗口名称
            if (Application.Current.MainWindow is Views.MainWindow mw)
            {
                mw.Title = $"{cfg.Server.ServerName} - MCL";
            }

            App.NotificationService.Show("设置已保存", "所有设置已成功保存！");
        }

        private void LanguageSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LanguageSelector.SelectedItem is ComboBoxItem item)
            {
                var lang = item.Tag?.ToString() ?? "zh-CN";
                App.ConfigService.Config.Theme.Language = lang;
                App.ConfigService.Save();
            }
        }

        private void BtnOpenLogFolder_Click(object sender, RoutedEventArgs e)
        {
            var logDir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "MCLauncher", "logs");
            System.IO.Directory.CreateDirectory(logDir);
            System.Diagnostics.Process.Start("explorer.exe", logDir);
        }
    }
}
