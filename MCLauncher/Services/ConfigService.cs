using System;
using System.IO;
using System.Reflection;
using Newtonsoft.Json;
using MCLauncher.Models;

namespace MCLauncher.Services
{
    public class ConfigService
    {
        private static readonly string ConfigDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XCLauncher");
        private static readonly string ConfigFile = Path.Combine(ConfigDir, "config.json");

        private LauncherConfig _config = new LauncherConfig();

        public LauncherConfig Config => _config;

        public ApiConfig? Apis { get; private set; }

        public void Load()
        {
            try
            {
                if (!Directory.Exists(ConfigDir))
                    Directory.CreateDirectory(ConfigDir);

                if (File.Exists(ConfigFile))
                {
                    var json = File.ReadAllText(ConfigFile);
                    _config = JsonConvert.DeserializeObject<LauncherConfig>(json) ?? new LauncherConfig();
                }
                else
                {
                    _config = new LauncherConfig();
                    _config.MinecraftDirectory = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft");
                    Save();
                }

                // 从嵌入式资源加载API配置
                Apis = LoadEmbeddedApiConfig();
            }
            catch { _config = new LauncherConfig(); }
        }

        private ApiConfig? LoadEmbeddedApiConfig()
        {
            try
            {
                var assembly = Assembly.GetExecutingAssembly();
                var resourceName = "MCLauncher.apis.json";
                using var stream = assembly.GetManifestResourceStream(resourceName);
                if (stream != null)
                {
                    using var reader = new StreamReader(stream);
                    var json = reader.ReadToEnd();
                    return JsonConvert.DeserializeObject<ApiConfig>(json);
                }
            }
            catch { }
            return null;
        }

        public void Save()
        {
            try
            {
                if (!Directory.Exists(ConfigDir))
                    Directory.CreateDirectory(ConfigDir);
                var json = JsonConvert.SerializeObject(_config, Formatting.Indented);
                File.WriteAllText(ConfigFile, json);
            }
            catch { }
        }
    }

    public class ApiConfig
    {
        public ServerApi Server { get; set; } = new ServerApi();
        public ThemeApi Theme { get; set; } = new ThemeApi();
        public GameApi Game { get; set; } = new GameApi();
        public NotificationApi Notifications { get; set; } = new NotificationApi();
        public ApiEndpoints Apis { get; set; } = new ApiEndpoints();
    }

    public class ServerApi { public string DefaultAddress { get; set; } = ""; public int DefaultPort { get; set; } = 25565; public string DefaultServerName { get; set; } = ""; public string DefaultVersion { get; set; } = "1.20.1"; public bool DefaultFullscreen { get; set; } = true; public bool DefaultAutoJoin { get; set; } = true; }
    public class ThemeApi { public string AccentColor { get; set; } = "#4A90D9"; public bool EnableGlassEffect { get; set; } = true; public bool EnableAnimations { get; set; } = true; public bool AutoDetectPerformance { get; set; } = true; }
    public class GameApi { public int DefaultFPS { get; set; } = 60; public int MinFPS { get; set; } = 30; public int MaxFPS { get; set; } = 120; public int DefaultMaxMemory { get; set; } = 2048; public int DefaultMinMemory { get; set; } = 512; public bool AutoJavaDownload { get; set; } = true; }
    public class NotificationApi { public string Type { get; set; } = "WindowsToast"; public bool Enabled { get; set; } = true; }
    public class ApiEndpoints
    {
        public string MojangProfile { get; set; } = "https://api.mojang.com/users/profiles/minecraft/{username}";
        public string MinecraftVersions { get; set; } = "https://launchermeta.mojang.com/mc/game/version_manifest.json";
        public string AdoptiumApi { get; set; } = "https://api.adoptium.net/v3/assets/latest/{java_version}/hotspot?architecture=x64&image_type=jdk&os=windows";
        public string SkinApi { get; set; } = "https://mc-heads.net/avatar/{username}/32";
        public string SkinCloakApi { get; set; } = "https://mc-heads.net/body/{username}";
    }
}
