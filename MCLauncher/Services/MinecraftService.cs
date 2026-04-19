using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using MCLauncher.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MCLauncher.Services
{
    public class MinecraftService
    {
        private readonly ConfigService _configService;
        private readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };

        public MinecraftService(ConfigService configService) { _configService = configService; }

        public List<GameVersion> ScanVersions()
        {
            var versions = new List<GameVersion>();
            var mcDir = _configService.Config.MinecraftDirectory;
            if (string.IsNullOrEmpty(mcDir) || !Directory.Exists(mcDir)) return versions;
            var versionsDir = Path.Combine(mcDir, "versions");
            if (!Directory.Exists(versionsDir)) return versions;

            foreach (var versionDir in Directory.GetDirectories(versionsDir))
            {
                var versionId = Path.GetFileName(versionDir);
                var jsonFile = Path.Combine(versionDir, $"{versionId}.json");
                if (!File.Exists(jsonFile)) continue;
                try
                {
                    var json = File.ReadAllText(jsonFile);
                    var obj = JObject.Parse(json);
                    var type = obj["type"]?.ToString() ?? "release";
                    var jar = Path.Combine(versionDir, $"{versionId}.jar");
                    versions.Add(new GameVersion
                    {
                        Id = versionId,
                        DisplayName = versionId,
                        GameDirectory = mcDir,
                        VersionType = type,
                        IsInstalled = File.Exists(jar),
                        MaxMemoryMB = _configService.Config.Game.DefaultMaxMemory,
                        MinMemoryMB = _configService.Config.Game.DefaultMinMemory,
                        TargetFPS = _configService.Config.Game.DefaultFPS
                    });
                }
                catch { }
            }
            return versions.OrderByDescending(v => v.Id).ToList();
        }

        public string? FindJava()
        {
            var configuredJava = _configService.Config.Versions
                .FirstOrDefault(v => v.Id == _configService.Config.SelectedVersionId)?.JavaPath;
            if (!string.IsNullOrEmpty(configuredJava) && File.Exists(configuredJava))
                return configuredJava;
            if (!string.IsNullOrEmpty(_configService.Config.MinecraftDirectory))
            {
                var jrePath = Path.Combine(_configService.Config.MinecraftDirectory, "runtime");
                if (Directory.Exists(jrePath))
                {
                    foreach (var rt in Directory.GetDirectories(jrePath))
                    {
                        var javaw = Path.Combine(rt, "bin", "javaw.exe");
                        if (File.Exists(javaw)) return javaw;
                    }
                }
            }
            var candidates = new List<string>();
            var programFiles = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                @"C:\Program Files\Eclipse Adoptium",
                @"C:\Program Files\Microsoft",
                @"C:\Program Files\Java"
            };
            foreach (var pf in programFiles)
            {
                if (!Directory.Exists(pf)) continue;
                try
                {
                    var dirs = Directory.GetDirectories(pf, "*java*", SearchOption.TopDirectoryOnly)
                        .Concat(Directory.GetDirectories(pf, "*jdk*", SearchOption.TopDirectoryOnly))
                        .Concat(Directory.GetDirectories(pf, "*jre*", SearchOption.TopDirectoryOnly));
                    foreach (var dir in dirs)
                    {
                        var javaw = Path.Combine(dir, "bin", "javaw.exe");
                        if (File.Exists(javaw)) candidates.Add(javaw);
                    }
                }
                catch { }
            }
            try
            {
                var psi = new ProcessStartInfo("where", "javaw") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
                using var proc = Process.Start(psi);
                var output = proc?.StandardOutput.ReadToEnd() ?? "";
                proc?.WaitForExit(2000);
                foreach (var line in output.Split('\n').Take(3))
                {
                    var trimmed = line.Trim();
                    if (File.Exists(trimmed)) candidates.Add(trimmed);
                }
            }
            catch { }
            return candidates.FirstOrDefault();
        }

        public string GetJavaVersion(string javaPath)
        {
            try
            {
                var info = new ProcessStartInfo(javaPath, "-version") { RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
                using var proc = Process.Start(info);
                var output = proc?.StandardError.ReadToEnd() ?? "";
                proc?.WaitForExit(3000);
                var firstLine = output.Split('\n').FirstOrDefault() ?? "";
                return firstLine.Replace("java version", "").Replace("openjdk version", "").Trim().Trim('"');
            }
            catch { return "未知"; }
        }

        public string GetRequiredJavaVersion(string versionId)
        {
            // 根据MC版本返回需要的Java版本
            var v = versionId.TrimStart('v');
            if (v.StartsWith("1.20") || v.StartsWith("1.19") || v.StartsWith("1.18")) return "17";
            if (v.StartsWith("1.17")) return "16";
            if (v.StartsWith("1.16")) return "8"; // 实际上1.16可以用16，但为了稳定用8
            if (v.StartsWith("1.15") || v.StartsWith("1.14") || v.StartsWith("1.13")) return "8";
            return "8";
        }

        public (bool Success, string Message, Process? GameProcess) LaunchGame(
            GameVersion version, Account account, string? serverAddress = null, int serverPort = 25565,
            bool fullscreen = true, int targetFPS = 60)
        {
            var javaPath = !string.IsNullOrEmpty(version.JavaPath) && File.Exists(version.JavaPath)
                ? version.JavaPath : FindJava();
            if (string.IsNullOrEmpty(javaPath) || !File.Exists(javaPath))
                return (false, "未找到Java运行环境，请先安装Java", null);

            var mcDir = version.GameDirectory;
            if (string.IsNullOrEmpty(mcDir) || !Directory.Exists(mcDir))
                return (false, $"Minecraft目录不存在: {mcDir}", null);

            var versionDir = Path.Combine(mcDir, "versions", version.Id);
            var jsonFile = Path.Combine(versionDir, $"{version.Id}.json");
            var jarFile = Path.Combine(versionDir, $"{version.Id}.jar");
            if (!File.Exists(jsonFile)) return (false, $"版本JSON不存在: {jsonFile}", null);
            if (!File.Exists(jarFile)) return (false, $"版本JAR不存在，请下载游戏: {jarFile}", null);

            try
            {
                // 加载版本JSON并提取natives
                var versionJson = GetVersionJson(mcDir, version.Id);
                ExtractNatives(versionJson, mcDir, version.Id);

                var args = BuildLaunchArguments(version, account, javaPath, mcDir, serverAddress, serverPort, fullscreen, targetFPS);
                
                // 将启动命令写入日志文件，方便调试
                try
                {
                    var logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XCLauncher");
                    Directory.CreateDirectory(logDir);
                    File.WriteAllText(Path.Combine(logDir, "launch.log"),
                        $"[{DateTime.Now}] Launch command:\n{javaPath}\n{args}\n");
                }
                catch { }

                var startInfo = new ProcessStartInfo
                {
                    FileName = javaPath,
                    Arguments = args,
                    WorkingDirectory = mcDir,
                    UseShellExecute = false,
                    CreateNoWindow = true, // 始终隐藏控制台窗口
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                
                var process = Process.Start(startInfo);
                return (true, "游戏已启动！", process);
            }
            catch (Exception ex)
            {
                return (false, $"启动失败: {ex.Message}", null);
            }
        }

        private JObject? _cachedVersionJson;
        private string? _cachedVersionId;

        private JObject GetVersionJson(string mcDir, string versionId)
        {
            if (_cachedVersionJson != null && _cachedVersionId == versionId)
                return _cachedVersionJson;

            var jsonFile = Path.Combine(mcDir, "versions", versionId, $"{versionId}.json");
            if (!File.Exists(jsonFile))
                throw new FileNotFoundException($"版本JSON不存在: {jsonFile}");

            var json = File.ReadAllText(jsonFile);
            _cachedVersionJson = JObject.Parse(json);
            _cachedVersionId = versionId;
            return _cachedVersionJson;
        }

        private void ExtractNatives(JObject versionJson, string mcDir, string versionId)
        {
            var nativesDir = Path.Combine(mcDir, "versions", versionId, $"{versionId}-natives");
            if (Directory.Exists(nativesDir))
            {
                try { Directory.Delete(nativesDir, true); } catch { }
            }
            Directory.CreateDirectory(nativesDir);

            var libs = versionJson["libraries"] as JArray;
            if (libs == null) return;

            foreach (var lib in libs)
            {
                var rules = lib["rules"];
                if (rules != null && !EvaluateRules(rules)) continue;

                var natives = lib["natives"]?["windows"]?.ToString();
                if (string.IsNullOrEmpty(natives)) continue;

                var downloads = lib["downloads"];
                if (downloads == null) continue;

                var classifiers = downloads["classifiers"];
                if (classifiers == null) continue;

                // 替换 {arch} 占位符
                var arch = Environment.Is64BitOperatingSystem ? "64" : "32";
                var nativeKey = natives.Replace("${arch}", arch);
                var classifier = classifiers[nativeKey];
                if (classifier == null) continue;

                var path = classifier["path"]?.ToString();
                if (string.IsNullOrEmpty(path)) continue;

                var fullPath = Path.Combine(mcDir, "libraries", path.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(fullPath)) continue;

                try
                {
                    using var jar = System.IO.Compression.ZipFile.OpenRead(fullPath);
                    var exclude = lib["extract"]?["exclude"] as JArray;
                    var excludes = exclude?.Select(e => e.ToString()).ToHashSet() ?? new HashSet<string>();

                    foreach (var entry in jar.Entries)
                    {
                        // ZipArchiveEntry 没有 IsDirectory 属性，目录条目以 '/' 结尾
                        if (entry.FullName.EndsWith('/') || !ShouldExtract(entry.FullName, excludes))
                            continue;

                        var destPath = Path.Combine(nativesDir, entry.Name);
                        entry.ExtractToFile(destPath, true);
                    }
                }
                catch { }
            }
        }

        private bool ShouldExtract(string entryPath, HashSet<string> excludes)
        {
            foreach (var exclude in excludes)
            {
                if (entryPath.StartsWith(exclude, StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            return true;
        }

        private string BuildLaunchArguments(GameVersion version, Account account, string javaPath,
            string mcDir, string? serverAddress, int serverPort, bool fullscreen, int targetFPS)
        {
            var versionId = version.Id;
            var versionJson = GetVersionJson(mcDir, versionId);
            var nativesDir = Path.Combine(mcDir, "versions", versionId, $"{versionId}-natives");
            var classPath = BuildClassPath(versionJson, mcDir);

            // ── 1. JVM 参数 ────────────────────────────────────────────────────────────
            var jvmArgsList = new List<string>();
            var jsonHasMemory = false;
            var jsonHasClasspath = false;  // JSON 是否自己处理了 -cp ${classpath}

            // 从版本 JSON 读取 JVM 参数（新版格式），带规则过滤
            var jvmArgsJson = versionJson["arguments"]?["jvm"];

            if (jvmArgsJson != null)
            {
                foreach (var arg in jvmArgsJson)
                {
                    if (arg.Type == JTokenType.String)
                    {
                        var s = arg.ToString();
                        // 替换 ${classpath} 为实际的 classpath
                        if (s == "${classpath}")
                        {
                            s = $"\"{classPath}\"";  // classpath 必须加引号
                            jsonHasClasspath = true;
                        }
                        else
                        {
                            s = ResolveJvmVar(s, nativesDir, mcDir, version.Id);
                        }
                        if (s.StartsWith("-Xmx") || s.StartsWith("-Xms")) jsonHasMemory = true;
                        jvmArgsList.Add(s);
                    }
                    else if (arg.Type == JTokenType.Object)
                    {
                        // 带规则的参数
                        var rules = arg["rules"];
                        if (rules != null && !EvaluateRules(rules)) continue;

                        var value = arg["value"];
                        if (value == null) continue;

                        if (value.Type == JTokenType.Array)
                        {
                            foreach (var v in value)
                            {
                                var s = v.ToString();
                                if (s == "${classpath}")
                                {
                                    s = $"\"{classPath}\"";  // classpath 必须加引号
                                    jsonHasClasspath = true;
                                }
                                else
                                {
                                    s = ResolveJvmVar(s, nativesDir, mcDir, version.Id);
                                }
                                if (s.StartsWith("-Xmx") || s.StartsWith("-Xms")) jsonHasMemory = true;
                                jvmArgsList.Add(s);
                            }
                        }
                        else
                        {
                            var s = value.ToString();
                            if (s == "${classpath}")
                            {
                                s = $"\"{classPath}\"";  // classpath 必须加引号
                                jsonHasClasspath = true;
                            }
                            else
                            {
                                s = ResolveJvmVar(s, nativesDir, mcDir, version.Id);
                            }
                            if (s.StartsWith("-Xmx") || s.StartsWith("-Xms")) jsonHasMemory = true;
                            jvmArgsList.Add(s);
                        }
                    }
                }
            }

            // 如果 JSON 里没有内存参数，手动补充
            if (!jsonHasMemory)
            {
                jvmArgsList.Insert(0, $"-Xmx{version.MaxMemoryMB}m");
                jvmArgsList.Insert(1, $"-Xms{version.MinMemoryMB}m");
            }

            // 如果 JSON 没有提供 -cp，手动添加
            if (!jsonHasClasspath)
            {
                jvmArgsList.Add("-cp");
                // classpath 很长且含分号，必须加引号
                jvmArgsList.Add($"\"{classPath}\"");
            }

            // 确保有 natives 路径
            var hasNativesPath = jvmArgsList.Any(a => a.Contains("java.library.path"));
            if (!hasNativesPath)
            {
                jvmArgsList.Add($"-Djava.library.path={nativesDir}");
            }

            // 确保文件编码
            if (!jvmArgsList.Any(a => a.Contains("file.encoding")))
                jvmArgsList.Add("-Dfile.encoding=UTF-8");

            // ── 2. 主类 + 游戏参数 ─────────────────────────────────────────────────────
            var mainClass = versionJson["mainClass"]?.ToString() ?? "net.minecraft.clientmain.Main";
            var gameDir = mcDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var gameArgs = BuildGameArguments(versionJson, account, gameDir, versionId, serverAddress, serverPort, fullscreen, targetFPS);

            return string.Join(" ", jvmArgsList) + " " + mainClass + " " + gameArgs;
        }

        /// <summary>
        /// 替换 JVM 参数中的占位符（路径含空格时自动加引号）
        /// </summary>
        private string ResolveJvmVar(string s, string nativesDir, string mcDir, string versionId)
        {
            s = s
                .Replace("${natives_directory}", nativesDir)
                .Replace("${launcher_name}", "MCL")
                .Replace("${launcher_version}", "1.0")
                .Replace("${library_directory}", Path.Combine(mcDir, "libraries"))
                .Replace("${classpath_separator}", ";");

            // 路径含空格时加引号
            if (s.Contains(' ') && (s.StartsWith("/") || s.StartsWith("-")))
            {
                var idx = s.IndexOf(' ');
                var prefix = s.Substring(0, idx);
                var path = s.Substring(idx);
                return $"{prefix}\"{path}\"";
            }
            return s;
        }

        private string BuildClassPath(JObject versionJson, string mcDir)
        {
            var parts = new List<string>();
            var libs = versionJson["libraries"] as JArray;
            if (libs != null)
            {
                foreach (var lib in libs)
                {
                    var rules = lib["rules"];
                    if (rules != null && !EvaluateRules(rules)) continue;
                    var downloads = lib["downloads"];
                    if (downloads != null)
                    {
                        var artifact = downloads["artifact"];
                        if (artifact != null)
                        {
                            var path = artifact["path"]?.ToString();
                            if (!string.IsNullOrEmpty(path))
                            {
                                var fullPath = Path.Combine(mcDir, "libraries", path.Replace('/', Path.DirectorySeparatorChar));
                                if (File.Exists(fullPath)) parts.Add(fullPath);
                            }
                        }
                    }
                }
            }
            var versionId = (string?)versionJson["id"] ?? "";
            var jar = Path.Combine(mcDir, "versions", versionId, $"{versionId}.jar");
            if (File.Exists(jar)) parts.Add(jar);
            return string.Join(";", parts);
        }

        private bool EvaluateRules(JToken rules, bool isDemoUser = false)
        {
            bool allow = false;
            foreach (var rule in rules)
            {
                var action = rule["action"]?.ToString();
                var os = rule["os"];
                var features = rule["features"];

                // 如果有特性条件，检查是否满足
                if (features != null)
                {
                    // is_demo_user 特性：true 表示演示用户
                    var demoFeature = features["is_demo_user"];
                    if (demoFeature != null && demoFeature.ToObject<bool>() && !isDemoUser)
                        continue; // 不是演示用户，跳过此规则
                }

                if (os == null) { allow = action == "allow"; }
                else if (os["name"]?.ToString() == "windows") { allow = action == "allow"; }
            }
            return allow;
        }

        private string BuildGameArguments(JObject versionJson, Account account, string gameDir,
            string versionId, string? serverAddress, int serverPort, bool fullscreen, int targetFPS)
        {
            var assetsIndexId = versionJson["assetIndex"]?["id"]?.ToString() ?? "legacy";
            var assetsRoot = Path.Combine(gameDir, "assets");
            var isDemoUser = account.IsDemo;

            var parts = new List<string>();

            // 新版参数
            var gameArgs = versionJson["arguments"]?["game"];
            if (gameArgs != null)
            {
                foreach (var arg in gameArgs)
                {
                    if (arg.Type == JTokenType.String)
                    {
                        var s = ResolveGameVar(arg.ToString(), account, versionId, gameDir, assetsRoot, assetsIndexId, fullscreen);
                        parts.Add(s);
                    }
                    else if (arg.Type == JTokenType.Object)
                    {
                        // 处理带规则的参数
                        var rules = arg["rules"];
                        if (rules != null && EvaluateRules(rules, isDemoUser))
                        {
                            var value = arg["value"];
                            if (value is JArray arr)
                            {
                                foreach (var v in arr)
                                    parts.Add(ResolveGameVar(v.ToString(), account, versionId, gameDir, assetsRoot, assetsIndexId, fullscreen));
                            }
                            else if (value != null)
                            {
                                parts.Add(ResolveGameVar(value.ToString(), account, versionId, gameDir, assetsRoot, assetsIndexId, fullscreen));
                            }
                        }
                    }
                }
            }
            else
            {
                // 旧版格式
                var mcArgs = versionJson["minecraftArguments"]?.ToString() ?? "";
                mcArgs = ResolveGameVar(mcArgs, account, versionId, gameDir, assetsRoot, assetsIndexId, fullscreen);
                parts.AddRange(mcArgs.Split(' ').Where(a => !string.IsNullOrEmpty(a)));
            }

            // 服务器参数
            if (!string.IsNullOrEmpty(serverAddress))
            {
                parts.Add("--server");
                parts.Add(serverAddress);
                parts.Add("--port");
                parts.Add(serverPort.ToString());
            }

            return string.Join(" ", parts);
        }

        /// <summary>
        /// 替换游戏参数中的占位符
        /// </summary>
        private string ResolveGameVar(string s, Account account, string versionId,
            string gameDir, string assetsRoot, string assetsIndexId, bool fullscreen)
        {
            return s
                .Replace("${auth_player_name}", account.Username)
                .Replace("${version_name}", versionId)
                .Replace("${game_directory}", gameDir)
                .Replace("${assets_root}", assetsRoot)
                .Replace("${assets_index_name}", assetsIndexId)
                .Replace("${auth_uuid}", account.UUID)
                .Replace("${auth_access_token}", "0")
                .Replace("${user_type}", "legacy")
                .Replace("${version_type}", "release")
                .Replace("${user_properties}", "{}")
                .Replace("${clientid}", Guid.NewGuid().ToString("N"))
                .Replace("${auth_xuid}", "0")
                .Replace("${resolution_width}", fullscreen ? "854" : "1280")
                .Replace("${resolution_height}", fullscreen ? "480" : "720");
        }

        public string GetModsDirectory(GameVersion version)
        {
            return Path.Combine(version.GameDirectory, "mods", version.Id);
        }

        public bool AddModToVersion(string modFilePath, GameVersion version)
        {
            try
            {
                var modsDir = GetModsDirectory(version);
                if (!Directory.Exists(modsDir)) Directory.CreateDirectory(modsDir);
                var fileName = Path.GetFileName(modFilePath);
                var dest = Path.Combine(modsDir, fileName);
                File.Copy(modFilePath, dest, true);
                if (!version.Mods.Contains(dest)) version.Mods.Add(dest);
                return true;
            }
            catch { return false; }
        }
    }
}
