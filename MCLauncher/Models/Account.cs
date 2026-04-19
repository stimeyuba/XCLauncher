using System;

namespace MCLauncher.Models
{
    public class Account
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Username { get; set; } = string.Empty;
        public string UUID { get; set; } = Guid.NewGuid().ToString("N");
        public string? SkinPath { get; set; }
        public string? CapePath { get; set; }
        public bool HasSkin => !string.IsNullOrEmpty(SkinPath);
        public bool HasCape => !string.IsNullOrEmpty(CapePath);
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime LastUsed { get; set; } = DateTime.Now;
        public string Initial => Username.Length > 0 ? Username[0].ToString().ToUpper() : "?";
        // 是否为演示用户（Minecraft 演示模式）
        public bool IsDemo => UUID == "0" || Username.Equals("demo", StringComparison.OrdinalIgnoreCase);
    }
}
