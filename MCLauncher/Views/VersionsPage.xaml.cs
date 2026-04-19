using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using MCLauncher.Models;
using MCLauncher.Services;

namespace MCLauncher.Views
{
    public partial class VersionsPage : Page
    {
        private List<VersionInfo> _officialVersions = new();
        private bool _isDownloading = false;

        public VersionsPage()
        {
            InitializeComponent();
            Loaded += (s, e) => Init();
        }

        private void Init()
        {
            var game = App.ConfigService.Config.Game;
            McDirText.Text = App.ConfigService.Config.MinecraftDirectory;
            FpsSlider.Value = game.DefaultFPS;
            FpsValueText.Text = ((int)FpsSlider.Value).ToString();
            MaxMemInput.Text = game.DefaultMaxMemory.ToString();
            MinMemInput.Text = game.DefaultMinMemory.ToString();
            VersionIsolationCheck.IsChecked = game.EnableVersionIsolation;
            AutoJavaCheck.IsChecked = game.AutoJavaDownload;
            DetectJava();
            ScanVersions();
            LoadOfficialVersions();
            
            // 恢复下载状态
            RestoreDownloadState();
        }
        
        private void RestoreDownloadState()
        {
            // 检查是否有正在进行的下载
            if (App.VersionDownloadService.IsDownloading)
            {
                var versionId = App.VersionDownloadService.CurrentVersionId;
                if (!string.IsNullOrEmpty(versionId))
                {
                    _isDownloading = true;
                    DownloadBtn.IsEnabled = false;
                    DownloadBtn.Content = "取消";
                    DownloadProgress.Visibility = Visibility.Visible;
                    DownloadProgress.Value = App.VersionDownloadService.CurrentProgress;
                    DownloadStatusText.Text = $"正在下载 {versionId}... (已恢复)";
                    
                    // 重新订阅事件
                    App.VersionDownloadService.OnDownloadProgress += (percent, downloaded, total) =>
                    {
                        Dispatcher.Invoke(() =>
                        {
                            DownloadProgress.Value = percent;
                            var downloadedStr = FormatSize(downloaded);
                            var totalStr = total > 0 ? FormatSize(total) : "?";
                            DownloadStatusText.Text = $"正在下载 {versionId}... {percent}% ({downloadedStr} / {totalStr})";
                        });
                    };
                    
                    App.VersionDownloadService.OnDownloadSpeed += speed =>
                    {
                        Dispatcher.Invoke(() => DownloadSpeedText.Text = speed);
                    };
                    
                    App.VersionDownloadService.OnComplete += (success, message) =>
                    {
                        Dispatcher.Invoke(() =>
                        {
                            _isDownloading = false;
                            DownloadBtn.IsEnabled = true;
                            DownloadBtn.Content = "下载";
                            DownloadProgress.Visibility = Visibility.Collapsed;
                            DownloadSpeedText.Text = "";
                            DownloadStatusText.Text = success ? "下载完成！" : message;
                            
                            if (success)
                            {
                                ScanVersions();
                                App.NotificationService.Show("下载完成", $"版本 {versionId} 已安装成功！");
                            }
                        });
                    };
                }
            }
        }

        private async void LoadOfficialVersions()
        {
            try
            {
                DownloadStatusText.Text = "正在加载官方版本列表...";
                _officialVersions = await App.VersionDownloadService.GetVersionListAsync();
                
                // 过滤掉太旧的版本，只显示 1.14+ 的正式版（release），去掉快照版（snapshot）
                var modernVersions = _officialVersions
                    .Where(v => CompareVersions(v.Id, "1.14") >= 0)  // 1.14及以上
                    .Where(v => v.Type == "release")                 // 只显示正式版
                    .OrderByDescending(v => v.Id)                   // 从新到旧排序
                    .ToList();
                
                VersionSelector.ItemsSource = modernVersions;
                if (modernVersions.Count > 0)
                {
                    VersionSelector.SelectedIndex = 0;
                    DownloadStatusText.Text = $"已加载 {modernVersions.Count} 个官方正式版";
                }
            }
            catch (Exception ex)
            {
                DownloadStatusText.Text = "加载官方版本失败，请检查网络";
                App.Log($"加载官方版本失败: {ex.Message}");
            }
        }

        private int CompareVersions(string v1, string v2)
        {
            try
            {
                var parts1 = v1.Split('.');
                var parts2 = v2.Split('.');
                for (int i = 0; i < Math.Max(parts1.Length, parts2.Length); i++)
                {
                    int p1 = i < parts1.Length && int.TryParse(parts1[i].Split('-')[0], out int n1) ? n1 : 0;
                    int p2 = i < parts2.Length && int.TryParse(parts2[i].Split('-')[0], out int n2) ? n2 : 0;
                    if (p1 != p2) return p1.CompareTo(p2);
                }
            }
            catch { }
            return 0;
        }

        private void DetectJava()
        {
            JavaStatusText.Text = "☕ 正在检测Java...";
            JavaStatusText.Foreground = System.Windows.Media.Brushes.OrangeRed;
            
            Task.Run(() =>
            {
                var java = App.MinecraftService.FindJava();
                var javaVer = "";
                if (!string.IsNullOrEmpty(java) && File.Exists(java))
                {
                    javaVer = App.MinecraftService.GetJavaVersion(java);
                }
                
                Dispatcher.Invoke(() =>
                {
                    if (!string.IsNullOrEmpty(java) && File.Exists(java))
                    {
                        JavaStatusText.Text = $"☕ Java {javaVer} (已就绪)";
                        JavaStatusText.Foreground = System.Windows.Media.Brushes.LightGreen;
                    }
                    else
                    {
                        JavaStatusText.Text = "☕ 未检测到Java运行环境，请点击「一键安装」";
                        JavaStatusText.Foreground = System.Windows.Media.Brushes.OrangeRed;
                    }
                });
            });
        }

        private void ScanVersions()
        {
            ScanBtn.Content = "🔄 扫描中...";
            ScanBtn.IsEnabled = false;

            Task.Run(() =>
            {
                var versions = App.MinecraftService.ScanVersions();
                Dispatcher.Invoke(() =>
                {
                    App.ConfigService.Config.Versions = versions;
                    App.ConfigService.Save();
                    RefreshList();
                    ScanBtn.Content = "🔍  扫描版本";
                    ScanBtn.IsEnabled = true;
                });
            });
        }

        private void RefreshList()
        {
            var config = App.ConfigService.Config;
            var items = config.Versions.Select(v => new
            {
                v.Id,
                v.DisplayName,
                v.VersionType,
                TypeLabel = v.TypeLabel,
                TypeColor = v.TypeColor,
                StatusText = v.Id == config.SelectedVersionId ? "✓ 当前选中" :
                    v.IsInstalled ? "已安装" : "未安装完整",
                StatusColor = v.Id == config.SelectedVersionId ? "#4CAF50" :
                    v.IsInstalled ? "#484F58" : "#E94560",
                BtnText = v.Id == config.SelectedVersionId ? "已选择" : "选择此版"
            }).ToList();

            VersionsList.ItemsSource = items;
            VersionCountText.Text = $"共 {items.Count} 个版本";
            EmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void BtnChangeDir_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFolderDialog
            {
                Title = "选择游戏存放目录（建议新建空文件夹）",
            };
            if (dialog.ShowDialog() == true)
            {
                App.ConfigService.Config.MinecraftDirectory = dialog.FolderName;
                App.ConfigService.Save();
                McDirText.Text = dialog.FolderName;
                ScanVersions();
            }
        }

        private void ScanBtn_Click(object sender, RoutedEventArgs e) => ScanVersions();

        private void BtnDetectJava_Click(object sender, RoutedEventArgs e) => DetectJava();

        private async void BtnInstallJava_Click(object sender, RoutedEventArgs e)
        {
            var mcVer = App.ConfigService.Config.Server.Version;
            var javaVer = App.MinecraftService.GetRequiredJavaVersion(mcVer);

            JavaStatusText.Text = $"正在安装 Java {javaVer}，请稍候...";
            JavaStatusText.Foreground = System.Windows.Media.Brushes.OrangeRed;

            App.JavaDownloadService.OnProgress += msg =>
                Dispatcher.Invoke(() => JavaStatusText.Text = msg);

            App.JavaDownloadService.OnDownloadProgress += percent =>
                Dispatcher.Invoke(() => JavaStatusText.Text = $"正在安装 Java {javaVer}... {percent}%");

            App.JavaDownloadService.OnComplete += (success, path) =>
                Dispatcher.Invoke(() =>
                {
                    if (success)
                    {
                        JavaStatusText.Text = $"☕ Java {javaVer} 安装成功！";
                        JavaStatusText.Foreground = System.Windows.Media.Brushes.LightGreen;
                        App.NotificationService.ShowJavaDownloaded(javaVer);
                    }
                    else
                    {
                        JavaStatusText.Text = $"安装失败: {path}";
                        JavaStatusText.Foreground = System.Windows.Media.Brushes.OrangeRed;
                        App.NotificationService.Show("Java安装失败", path);
                    }
                });

            await App.JavaDownloadService.DownloadJavaAsync(javaVer, mcVer);
        }

        private void FpsSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (FpsValueText == null) return;
            var val = (int)FpsSlider.Value;
            FpsValueText.Text = val.ToString();
            App.ConfigService.Config.Game.DefaultFPS = val;

            // 同时更新所有版本
            foreach (var v in App.ConfigService.Config.Versions)
                v.TargetFPS = val;
            App.ConfigService.Save();
        }

        private void FilterSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (FilterValueText == null) return;
            var val = (int)FilterSlider.Value;
            FilterValueText.Text = $"{val}%";
            App.ConfigService.Config.Theme.EnableAnimations = val > 0;
            App.ConfigService.Save();
        }

        private void MaxMemInput_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!int.TryParse(MaxMemInput.Text, out int val)) return;
            App.ConfigService.Config.Game.DefaultMaxMemory = val;
            foreach (var v in App.ConfigService.Config.Versions)
                v.MaxMemoryMB = val;
            App.ConfigService.Save();
        }

        private void MinMemInput_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!int.TryParse(MinMemInput.Text, out int val)) return;
            App.ConfigService.Config.Game.DefaultMinMemory = val;
            foreach (var v in App.ConfigService.Config.Versions)
                v.MinMemoryMB = val;
            App.ConfigService.Save();
        }

        private void VersionIsolationCheck_Click(object sender, RoutedEventArgs e)
        {
            App.ConfigService.Config.Game.EnableVersionIsolation = VersionIsolationCheck.IsChecked == true;
            App.ConfigService.Save();
        }

        private void AutoJavaCheck_Click(object sender, RoutedEventArgs e)
        {
            App.ConfigService.Config.Game.AutoJavaDownload = AutoJavaCheck.IsChecked == true;
            App.ConfigService.Save();
        }

        private void BtnSelectVersion_Click(object sender, RoutedEventArgs e)
        {
            var btn = (System.Windows.Controls.Button)sender;
            var id = btn.Tag?.ToString();
            if (string.IsNullOrEmpty(id)) return;

            App.ConfigService.Config.SelectedVersionId = id;
            App.ConfigService.Save();
            RefreshList();

            var ver = App.ConfigService.Config.Versions.Find(v => v.Id == id);
            if (ver != null)
            {
                App.NotificationService.Show("版本已切换", $"已选择版本: {ver.DisplayName}");
            }
        }

        private void BtnDeleteVersion_Click(object sender, RoutedEventArgs e)
        {
            var btn = (System.Windows.Controls.Button)sender;
            var id = btn.Tag?.ToString();
            if (string.IsNullOrEmpty(id)) return;

            var result = MessageBox.Show($"确定要删除版本 {id} 吗？", "确认删除", 
                MessageBoxButton.YesNo, MessageBoxImage.Warning);
            
            if (result == MessageBoxResult.Yes)
            {
                if (App.VersionDownloadService.DeleteVersion(id))
                {
                    App.NotificationService.Show("删除成功", $"版本 {id} 已删除");
                    ScanVersions();
                }
                else
                {
                    App.NotificationService.Show("删除失败", $"无法删除版本 {id}");
                }
            }
        }

        private void VersionSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // 可以在这里做一些选中后的处理
        }

        private void BtnRefreshOfficial_Click(object sender, RoutedEventArgs e)
        {
            LoadOfficialVersions();
        }

        private async void BtnDownloadVersion_Click(object sender, RoutedEventArgs e)
        {
            if (_isDownloading) return;

            var selected = VersionSelector.SelectedItem as VersionInfo;
            if (selected == null)
            {
                MessageBox.Show("请先选择一个要下载的版本！");
                return;
            }

            await DownloadVersionAsync(selected.Id);
        }

        private async void BtnDownloadSelected_Click(object sender, RoutedEventArgs e)
        {
            if (_isDownloading) return;

            var btn = (System.Windows.Controls.Button)sender;
            var versionId = btn.Tag?.ToString();
            if (string.IsNullOrEmpty(versionId)) return;

            // 检查是否已安装
            var existing = App.ConfigService.Config.Versions.FirstOrDefault(v => v.Id == versionId);
            if (existing != null && existing.IsInstalled)
            {
                MessageBox.Show($"版本 {versionId} 已经安装好了！", "提示");
                return;
            }

            await DownloadVersionAsync(versionId);
        }

        private async Task DownloadVersionAsync(string versionId)
        {
            if (_isDownloading) return;
            _isDownloading = true;

            try
            {
                DownloadBtn.IsEnabled = false;
                DownloadBtn.Content = "取消";
                DownloadProgress.Visibility = Visibility.Visible;
                DownloadProgress.Value = 0;
                DownloadSpeedText.Text = "";
                DownloadStatusText.Text = $"正在下载 {versionId}...";

                // 订阅进度更新
                App.VersionDownloadService.OnDownloadProgress += (percent, downloaded, total) =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        DownloadProgress.Value = percent;
                        var downloadedStr = FormatSize(downloaded);
                        var totalStr = total > 0 ? FormatSize(total) : "?";
                        DownloadStatusText.Text = $"正在下载 {versionId}... {percent}% ({downloadedStr} / {totalStr})";
                    });
                };

                App.VersionDownloadService.OnProgress += msg =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        DownloadStatusText.Text = msg;
                    });
                };

                // 订阅速度更新
                App.VersionDownloadService.OnDownloadSpeed += speed =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        DownloadSpeedText.Text = speed;
                    });
                };

                App.VersionDownloadService.OnComplete += (success, message) =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        _isDownloading = false;
                        DownloadBtn.IsEnabled = true;
                        DownloadBtn.Content = "下载";
                        DownloadProgress.Visibility = Visibility.Collapsed;
                        DownloadSpeedText.Text = "";
                        DownloadStatusText.Text = success ? "下载完成！" : message;

                        if (success)
                        {
                            ScanVersions();
                            App.NotificationService.Show("下载完成", $"版本 {versionId} 已安装成功！");
                        }
                        else
                        {
                            App.NotificationService.Show("下载失败", message);
                        }
                    });
                };

                await App.VersionDownloadService.DownloadVersionAsync(versionId);
            }
            catch (Exception ex)
            {
                _isDownloading = false;
                DownloadBtn.IsEnabled = true;
                DownloadBtn.Content = "下载";
                DownloadProgress.Visibility = Visibility.Collapsed;
                DownloadSpeedText.Text = "";
                DownloadStatusText.Text = $"下载失败: {ex.Message}";
                App.Log($"下载版本失败: {ex.Message}");
            }
        }
        
        private async void BtnVerifyFiles_Click(object sender, RoutedEventArgs e)
        {
            var selected = VersionSelector.SelectedItem as VersionInfo;
            if (selected == null)
            {
                MessageBox.Show("请先选择一个版本！");
                return;
            }
            
            var versionId = selected.Id;
            VerifyBtn.IsEnabled = false;
            VerifyBtn.Content = "验证中...";
            
            try
            {
                var progress = new Progress<(int percent, string status)>(p =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        DownloadStatusText.Text = p.status;
                        if (p.percent > 0) DownloadProgress.Value = p.percent;
                    });
                });
                
                var isValid = await App.VersionDownloadService.VerifyAndRepairVersionAsync(versionId, progress);
                
                Dispatcher.Invoke(() =>
                {
                    VerifyBtn.IsEnabled = true;
                    VerifyBtn.Content = "验证";
                    DownloadProgress.Value = 0;
                    
                    if (isValid)
                    {
                        App.NotificationService.Show("验证完成", "所有文件完整，无需修复！");
                    }
                    else
                    {
                        var result = MessageBox.Show(
                            "发现损坏或缺失的文件，是否重新下载？",
                            "文件验证",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Question);
                        
                        if (result == MessageBoxResult.Yes)
                        {
                            DownloadVersionAsync(versionId);
                        }
                    }
                });
            }
            catch (Exception ex)
            {
                Dispatcher.Invoke(() =>
                {
                    VerifyBtn.IsEnabled = true;
                    VerifyBtn.Content = "验证";
                    DownloadStatusText.Text = $"验证失败: {ex.Message}";
                });
            }
        }

        private string FormatSize(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
            if (bytes < 1024 * 1024 * 1024) return $"{bytes / 1024.0 / 1024.0:F1} MB";
            return $"{bytes / 1024.0 / 1024.0 / 1024.0:F2} GB";
        }
    }
}
