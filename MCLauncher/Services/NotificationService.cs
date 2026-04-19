using System;
using Microsoft.Toolkit.Uwp.Notifications;
using MCLauncher.Models;

namespace MCLauncher.Services
{
    public class NotificationService
    {
        private readonly ConfigService _configService;

        public NotificationService(ConfigService configService)
        {
            _configService = configService;
        }

        public void Show(string title, string message, NotificationType type = NotificationType.Info)
        {
            if (!_configService.Config.Notifications.Enabled)
                return;

            try
            {
                var builder = new ToastContentBuilder()
                    .AddText(title)
                    .AddText(message)
                    .SetToastScenario(ToastScenario.Default);

                // 根据类型添加图标指示
                var icon = type switch
                {
                    NotificationType.Success => "✓",
                    NotificationType.Error => "✗",
                    NotificationType.Warning => "⚠",
                    _ => "🔔"
                };

                builder.AddAttributionText(icon + " " + _configService.Config.LauncherName);

                builder.Show();
            }
            catch
            {
                // 如果Windows通知失败，静默忽略
            }
        }

        public void ShowGameStarted(string serverName, string version)
        {
            Show("游戏已启动", $"正在连接服务器: {serverName} ({version})", NotificationType.Success);
        }

        public void ShowJavaDownloaded(string version)
        {
            Show("Java 安装完成", $"Java {version} 已成功安装并可用", NotificationType.Success);
        }

        public void ShowError(string message)
        {
            Show("启动器错误", message, NotificationType.Error);
        }
    }

    public enum NotificationType
    {
        Info,
        Success,
        Error,
        Warning
    }
}
