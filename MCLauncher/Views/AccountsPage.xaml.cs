using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using MCLauncher.Models;

namespace MCLauncher.Views
{
    public partial class AccountsPage : Page
    {
        public AccountsPage()
        {
            InitializeComponent();
            Loaded += (s, e) => RefreshList();
        }

        public void RefreshList()
        {
            var config = App.ConfigService.Config;
            var items = config.Accounts.Select(a => new
            {
                a.Id,
                a.Username,
                Initial = a.Initial,
                AvatarColor = a.Id == config.SelectedAccountId
                    ? new SolidColorBrush(Color.FromRgb(0x4A, 0x90, 0xD9))
                    : new SolidColorBrush(Color.FromRgb(0x48, 0x4F, 0x58)),
                StatusText = a.Id == config.SelectedAccountId ? "✓ 当前选中" : "未选中",
                StatusColor = a.Id == config.SelectedAccountId
                    ? new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50))
                    : new SolidColorBrush(Color.FromRgb(0x48, 0x4F, 0x58)),
                SkinStatus = a.HasSkin ? "🎨 已设置皮肤" : "未设置皮肤"
            }).ToList();

            AccountsList.ItemsSource = items;
            AccountCountText.Text = $"已保存账号 ({items.Count})";
        }

        private void BtnAddAccount_Click(object sender, RoutedEventArgs e)
        {
            AddAccount(UsernameInput.Text);
        }

        private void UsernameInput_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) AddAccount(UsernameInput.Text);
        }

        private void AddAccount(string username)
        {
            username = username.Trim();
            if (string.IsNullOrEmpty(username)) { MessageBox.Show("用户名不能为空！"); return; }
            if (username.Length < 2 || username.Length > 16) { MessageBox.Show("用户名长度需在2-16字符之间！"); return; }
            if (!System.Text.RegularExpressions.Regex.IsMatch(username, @"^[a-zA-Z0-9_]+$"))
            { MessageBox.Show("用户名只能包含字母、数字和下划线！"); return; }

            var config = App.ConfigService.Config;
            if (config.Accounts.Any(a => a.Username.Equals(username, StringComparison.OrdinalIgnoreCase)))
            { MessageBox.Show("该用户名已存在！"); return; }

            var account = new Account { Username = username };
            config.Accounts.Add(account);

            if (config.Accounts.Count == 1)
                config.SelectedAccountId = account.Id;

            App.ConfigService.Save();
            UsernameInput.Text = "";
            RefreshList();
            App.NotificationService.Show("账号已添加", $"已添加账号: {username}");
        }

        private void BtnSelect_Click(object sender, RoutedEventArgs e)
        {
            var btn = (Button)sender;
            var id = btn.Tag?.ToString();
            if (string.IsNullOrEmpty(id)) return;

            App.ConfigService.Config.SelectedAccountId = id;
            App.ConfigService.Save();
            RefreshList();
        }

        private void BtnSetSkin_Click(object sender, RoutedEventArgs e)
        {
            var btn = (Button)sender;
            var id = btn.Tag?.ToString();
            if (string.IsNullOrEmpty(id)) return;

            var account = App.ConfigService.Config.Accounts.Find(a => a.Id == id);
            if (account == null) return;

            var dialog = new OpenFileDialog
            {
                Filter = "皮肤图片|*.png;*.jpg;*.jpeg|PNG图片|*.png",
                Title = "选择皮肤图片"
            };
            if (dialog.ShowDialog() == true)
            {
                var skinsDir = App.SkinService.GetSkinDirectory();
                Directory.CreateDirectory(skinsDir);
                var dest = Path.Combine(skinsDir, $"{account.Username}.png");
                File.Copy(dialog.FileName, dest, true);
                account.SkinPath = dest;
                App.ConfigService.Save();
                RefreshList();
                App.NotificationService.Show("皮肤已设置", $"账号 {account.Username} 的皮肤已更新");
            }
        }

        private void BtnUploadSkin_Click(object sender, RoutedEventArgs e)
        {
            // 为当前选中账号上传皮肤
            var config = App.ConfigService.Config;
            var account = config.Accounts.Find(a => a.Id == config.SelectedAccountId)
                ?? config.Accounts.FirstOrDefault();
            if (account == null)
            { MessageBox.Show("请先添加账号！"); return; }
            BtnSetSkin_Click(new Button { Tag = account.Id }, new RoutedEventArgs());
        }

        private void BtnDelete_Click(object sender, RoutedEventArgs e)
        {
            var btn = (Button)sender;
            var id = btn.Tag?.ToString();
            if (string.IsNullOrEmpty(id)) return;

            var account = App.ConfigService.Config.Accounts.Find(a => a.Id == id);
            if (account == null) return;

            if (MessageBox.Show($"确定删除账号「{account.Username}」？", "确认删除",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            App.ConfigService.Config.Accounts.RemoveAll(a => a.Id == id);
            if (App.ConfigService.Config.SelectedAccountId == id)
                App.ConfigService.Config.SelectedAccountId =
                    App.ConfigService.Config.Accounts.Count > 0
                        ? App.ConfigService.Config.Accounts[0].Id : "";

            App.ConfigService.Save();
            RefreshList();
        }
    }
}
