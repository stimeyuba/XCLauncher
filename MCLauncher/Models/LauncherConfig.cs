using System.Collections.Generic;
using System.IO;

namespace MCLauncher.Models
{
    public class LauncherConfig
    {
        public ServerConfig Server { get; set; } = new ServerConfig();
        public ThemeConfig Theme { get; set; } = new ThemeConfig();
        public GameConfig Game { get; set; } = new GameConfig();
        public NotificationConfig Notifications { get; set; } = new NotificationConfig();
        public WindowConfig Window { get; set; } = new WindowConfig();
        public string MinecraftDirectory { get; set; } = string.Empty;
        public string SelectedVersionId { get; set; } = string.Empty;
        public string SelectedAccountId { get; set; } = string.Empty;
        public List<Account> Accounts { get; set; } = new List<Account>();
        public List<GameVersion> Versions { get; set; } = new List<GameVersion>();
        public string LauncherName { get; set; } = "MCL";
        public bool ShowConsole { get; set; } = false;
        public bool FirstRun { get; set; } = true;
        public bool PerformanceMode { get; set; } = false;

        /// <summary>
        /// 获取某个版本的隔离目录（如果启用）
        /// </summary>
        public string GetVersionIsolatedDir(string versionId, string baseDir)
        {
            // 移除末尾反斜杠，避免路径中出现 \\ 导致引号提前闭合
            baseDir = baseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return Path.Combine(baseDir, "versions", versionId, "game");
        }
    }

    public class ServerConfig
    {
        public string Address { get; set; } = "s203.singsi.cn";
        public int Port { get; set; } = 19276;
        public string ServerName { get; set; } = "梦想之城";
        public string Version { get; set; } = "1.20.1";
        public bool Fullscreen { get; set; } = true;
        public bool AutoJoin { get; set; } = true;

        /// <summary>
        /// 备份的上一个服务器配置（切换回外网服务器时使用）
        /// </summary>
        public ServerConfig? ServerBackup { get; set; }
    }

    public class ThemeConfig
    {
        public string AccentColor { get; set; } = "#E94560";
        public bool EnableGlassEffect { get; set; } = true;
        public bool EnableAnimations { get; set; } = true;
        public bool AutoDetectPerformance { get; set; } = true;
        public string Language { get; set; } = "zh-CN"; // zh-CN, en-US, zh-TW, ja-JP
    }

    public class WindowConfig
    {
        public bool HideOnGameStart { get; set; } = true;
        public bool ShowOnGameExit { get; set; } = true;
        public bool LockAspectRatio { get; set; } = true;
    }

    public class GameConfig
    {
        public int DefaultFPS { get; set; } = 60;
        public int MinFPS { get; set; } = 30;
        public int MaxFPS { get; set; } = 120;
        public int DefaultMaxMemory { get; set; } = 2048;
        public int DefaultMinMemory { get; set; } = 512;
        public bool AutoJavaDownload { get; set; } = true;
        public bool EnableVersionIsolation { get; set; } = false; // 全局版本隔离开关
    }

    public class NotificationConfig
    {
        public string Type { get; set; } = "WindowsToast";
        public bool Enabled { get; set; } = true;
    }
}
