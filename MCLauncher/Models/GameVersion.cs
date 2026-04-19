using System;
using System.Collections.Generic;
using System.IO;

namespace MCLauncher.Models
{
    public class GameVersion
    {
        public string Id { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string GameDirectory { get; set; } = string.Empty;
        public string Version独立目录 { get; set; } = string.Empty; // 版本隔离目录
        public bool 使用版本隔离 { get; set; } = false;
        public string JavaPath { get; set; } = string.Empty;
        public string RequiredJavaVersion { get; set; } = "17";
        public int MaxMemoryMB { get; set; } = 2048;
        public int MinMemoryMB { get; set; } = 512;
        public int TargetFPS { get; set; } = 60;
        public bool IsSelected { get; set; } = false;
        public bool IsInstalled { get; set; } = false;
        public string VersionType { get; set; } = "release";
        public DateTime LastPlayed { get; set; } = DateTime.MinValue;
        public List<string> Mods { get; set; } = new List<string>();

        public string TypeLabel => VersionType switch
        {
            "release" => "正式版",
            "snapshot" => "快照版",
            "old_beta" => "旧版Beta",
            "old_alpha" => "旧版Alpha",
            "beta" => "Beta",
            _ => "其他"
        };

        public string TypeColor => VersionType switch
        {
            "release" => "#4A90D9",
            "snapshot" => "#FF9800",
            "old_beta" => "#E94560",
            "old_alpha" => "#9C27B0",
            _ => "#78909C"
        };

        /// <summary>
        /// 获取版本的实际游戏目录（考虑版本隔离）
        /// </summary>
        public string GetActualGameDirectory()
        {
            if (使用版本隔离 && !string.IsNullOrEmpty(Version独立目录))
            {
                return Version独立目录;
            }
            return GameDirectory;
        }
    }
}
