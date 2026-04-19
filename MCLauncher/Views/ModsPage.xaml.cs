using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using MCLauncher.Models;

namespace MCLauncher.Views
{
    public partial class ModsPage : Page
    {
        public ModsPage()
        {
            InitializeComponent();
            Loaded += (s, e) => Refresh();
        }

        public void Refresh()
        {
            var config = App.ConfigService.Config;
            GameVersion? ver = null;
            if (!string.IsNullOrEmpty(config.SelectedVersionId))
                ver = config.Versions.Find(v => v.Id == config.SelectedVersionId);
            if (ver == null && config.Versions.Count > 0)
                ver = config.Versions[0];

            if (ver != null)
            {
                var modDir = App.MinecraftService.GetModsDirectory(ver);
                ModDirText.Text = modDir;

                if (Directory.Exists(modDir))
                {
                    var mods = Directory.GetFiles(modDir, "*.jar")
                        .Select(f => new
                        {
                            FileName = Path.GetFileName(f),
                            FileSize = FormatSize(new FileInfo(f).Length),
                            Path = f
                        }).ToList();

                    ModsList.ItemsSource = mods;
                    ModCountText.Text = $"Mod 列表 ({mods.Count})";
                }
                else
                {
                    ModsList.ItemsSource = null;
                    ModCountText.Text = "Mod 列表 (0)";
                }
            }
            else
            {
                ModDirText.Text = "请先在版本管理中选择游戏版本";
                ModsList.ItemsSource = null;
                ModCountText.Text = "Mod 列表 (0)";
            }
        }

        private string FormatSize(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
            return $"{bytes / 1024.0 / 1024.0:F1} MB";
        }

        private void BtnAddMod_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Filter = "Mod文件|*.jar|Jar文件|*.jar",
                Multiselect = true,
                Title = "选择Mod文件"
            };
            if (dialog.ShowDialog() == true)
            {
                AddMods(dialog.FileNames);
            }
        }

        private void Page_DragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                var files = (string[])e.Data.GetData(DataFormats.FileDrop);
                e.Effects = files.Any(f => f.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
                    ? DragDropEffects.Copy : DragDropEffects.None;
            }
            e.Handled = true;
        }

        private void Page_Drop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            var jars = files.Where(f => f.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (jars.Length > 0) AddMods(jars);
        }

        private void AddMods(string[] files)
        {
            var config = App.ConfigService.Config;
            GameVersion? ver = null;
            if (!string.IsNullOrEmpty(config.SelectedVersionId))
                ver = config.Versions.Find(v => v.Id == config.SelectedVersionId);
            if (ver == null && config.Versions.Count > 0)
                ver = config.Versions[0];

            if (ver == null)
            { MessageBox.Show("请先在版本管理中选择游戏版本！"); return; }

            int added = 0;
            foreach (var f in files)
            {
                if (App.MinecraftService.AddModToVersion(f, ver)) added++;
            }

            App.ConfigService.Save();
            Refresh();
            MessageBox.Show($"已添加 {added} 个Mod到版本 {ver.Id}！",
                "Mod添加成功", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void BtnRemoveMod_Click(object sender, RoutedEventArgs e)
        {
            var btn = (Button)sender;
            var path = btn.Tag?.ToString();
            if (string.IsNullOrEmpty(path)) return;

            try { File.Delete(path); Refresh(); }
            catch (Exception ex) { MessageBox.Show($"删除失败: {ex.Message}"); }
        }

        private void BtnOpenModDir_Click(object sender, RoutedEventArgs e)
        {
            var config = App.ConfigService.Config;
            GameVersion? ver = null;
            if (!string.IsNullOrEmpty(config.SelectedVersionId))
                ver = config.Versions.Find(v => v.Id == config.SelectedVersionId);
            if (ver == null && config.Versions.Count > 0)
                ver = config.Versions[0];

            if (ver != null)
            {
                var dir = App.MinecraftService.GetModsDirectory(ver);
                Directory.CreateDirectory(dir);
                Process.Start("explorer.exe", dir);
            }
        }

        private void BtnClearMods_Click(object sender, RoutedEventArgs e)
        {
            var config = App.ConfigService.Config;
            GameVersion? ver = null;
            if (!string.IsNullOrEmpty(config.SelectedVersionId))
                ver = config.Versions.Find(v => v.Id == config.SelectedVersionId);
            if (ver == null && config.Versions.Count > 0)
                ver = config.Versions[0];

            if (ver == null) return;

            if (MessageBox.Show($"确定清空版本「{ver.Id}」的所有Mod？",
                "确认清空", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            try
            {
                var dir = App.MinecraftService.GetModsDirectory(ver);
                if (Directory.Exists(dir))
                {
                    foreach (var f in Directory.GetFiles(dir, "*.jar"))
                        File.Delete(f);
                }
                ver.Mods.Clear();
                App.ConfigService.Save();
                Refresh();
            }
            catch (Exception ex) { MessageBox.Show($"清空失败: {ex.Message}"); }
        }

        private void BtnOpenUrl_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && !string.IsNullOrEmpty(btn.Tag?.ToString()))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = btn.Tag.ToString(),
                    UseShellExecute = true
                });
            }
        }
    }
}
