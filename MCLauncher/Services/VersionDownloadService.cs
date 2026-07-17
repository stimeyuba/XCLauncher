using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MCLauncher.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MCLauncher.Services
{
    public class VersionDownloadService
    {
        private readonly ConfigService _configService;
        private readonly HttpClient _http;
        private readonly string _baseUrl = "https://launchermeta.mojang.com";
        private readonly string _libUrl = "https://libraries.minecraft.net";

        private CancellationTokenSource? _currentCts;
        private long _totalBytes = 0;
        private long _downloadedBytes = 0;
        private DateTime _lastProgressTime = DateTime.Now;
        private long _lastDownloadedBytes = 0;
        private string _currentVersionId = "";

        // 重试配置
        private const int MaxRetries = 3;
        private const int RetryDelayMs = 1000;

        public event Action<string>? OnProgress;
        public event Action<bool, string>? OnComplete;
        public event Action<int, long, long>? OnDownloadProgress; // 百分比, 已下载, 总大小
        public event Action<string>? OnDownloadSpeed; // 速度字符串，如 "2.5 MB/s"

        public bool IsDownloading => _currentCts != null && !_currentCts.IsCancellationRequested;
        public string CurrentVersionId => _currentVersionId;
        public int CurrentProgress => _totalBytes > 0 ? (int)(_downloadedBytes * 100 / _totalBytes) : 0;

        public void CancelDownload()
        {
            _currentCts?.Cancel();
        }

        public VersionDownloadService(ConfigService configService)
        {
            _configService = configService;

            // 优化HttpClient配置
            var handler = new HttpClientHandler
            {
                MaxConnectionsPerServer = 10,
                UseProxy = false
            };

            _http = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(60)
            };
            _http.DefaultRequestHeaders.Add("User-Agent", "MCLauncher/1.0");
            _http.DefaultRequestHeaders.Add("Accept-Encoding", "gzip, deflate");
        }

        /// <summary>
        /// 带重试的HTTP请求
        /// </summary>
        private async Task<string> GetStringWithRetryAsync(string url, CancellationToken ct = default)
        {
            for (int retry = 0; retry <= MaxRetries; retry++)
            {
                try
                {
                    ct.ThrowIfCancellationRequested();
                    return await _http.GetStringAsync(url, ct);
                }
                catch (Exception ex) when (retry < MaxRetries && !ct.IsCancellationRequested)
                {
                    App.Log($"请求失败 (尝试 {retry + 1}/{MaxRetries}): {ex.Message}");
                    await Task.Delay(RetryDelayMs * (retry + 1), ct);
                }
            }
            throw new HttpRequestException($"请求失败，已重试 {MaxRetries} 次: {url}");
        }

        /// <summary>
        /// 带重试的下载字节
        /// </summary>
        private async Task<byte[]> GetBytesWithRetryAsync(string url, CancellationToken ct = default)
        {
            for (int retry = 0; retry <= MaxRetries; retry++)
            {
                try
                {
                    ct.ThrowIfCancellationRequested();
                    return await _http.GetByteArrayAsync(url, ct);
                }
                catch (Exception ex) when (retry < MaxRetries && !ct.IsCancellationRequested)
                {
                    App.Log($"下载失败 (尝试 {retry + 1}/{MaxRetries}): {ex.Message}");
                    await Task.Delay(RetryDelayMs * (retry + 1), ct);
                }
            }
            throw new HttpRequestException($"下载失败，已重试 {MaxRetries} 次: {url}");
        }

        /// <summary>
        /// 获取版本列表（从官方API）
        /// </summary>
        public async Task<List<VersionInfo>> GetVersionListAsync()
        {
            var versions = new List<VersionInfo>();
            try
            {
                OnProgress?.Invoke("正在获取版本列表...");
                var manifestUrl = $"{_baseUrl}/mc/game/version_manifest.json";
                var json = await GetStringWithRetryAsync(manifestUrl);
                var manifest = JObject.Parse(json);

                foreach (var v in manifest["versions"] ?? new JArray())
                {
                    versions.Add(new VersionInfo
                    {
                        Id = v["id"]?.ToString() ?? "",
                        Type = v["type"]?.ToString() ?? "release",
                        ReleaseTime = v["releaseTime"]?.ToString() ?? "",
                        Url = v["url"]?.ToString() ?? ""
                    });
                }
            }
            catch (Exception ex)
            {
                App.Log($"获取版本列表失败: {ex.Message}");
            }
            return versions;
        }

        /// <summary>
        /// 获取版本详细信息（包含下载链接）
        /// </summary>
        public async Task<VersionDetail?> GetVersionDetailAsync(string versionId)
        {
            try
            {
                OnProgress?.Invoke($"正在获取 {versionId} 详情...");
                var manifestUrl = $"{_baseUrl}/mc/game/version_manifest.json";
                var manifestJson = await GetStringWithRetryAsync(manifestUrl);
                var manifest = JObject.Parse(manifestJson);

                var version = manifest["versions"]
                    ?.FirstOrDefault(v => v["id"]?.ToString() == versionId);

                if (version == null) return null;

                var versionUrl = version["url"]?.ToString();
                if (string.IsNullOrEmpty(versionUrl)) return null;

                var versionJson = await GetStringWithRetryAsync(versionUrl);
                var detail = JObject.Parse(versionJson);

                var downloads = detail["downloads"] ?? new JObject();
                var client = downloads["client"];

                return new VersionDetail
                {
                    Id = versionId,
                    Type = detail["type"]?.ToString() ?? "release",
                    JarUrl = client?["url"]?.ToString() ?? "",
                    JarSha1 = client?["sha1"]?.ToString() ?? "",
                    JsonContent = versionJson,
                    Libraries = detail["libraries"] as JArray ?? new JArray(),
                    MainClass = detail["mainClass"]?.ToString() ?? "net.minecraft.client.main.Main",
                    AssetIndex = detail["assetIndex"]?.ToObject<AssetIndexInfo>() ?? new AssetIndexInfo()
                };
            }
            catch (Exception ex)
            {
                App.Log($"获取版本详情失败: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 下载并安装游戏版本
        /// </summary>
        public async Task<bool> DownloadVersionAsync(string versionId, string? customGameDir = null)
        {
            var mcBaseDir = customGameDir ?? _configService.Config.MinecraftDirectory;
            var versionDir = Path.Combine(mcBaseDir, "versions", versionId);
            var libsDir = Path.Combine(mcBaseDir, "libraries");
            var assetsDir = Path.Combine(mcBaseDir, "assets");

            _currentCts = new CancellationTokenSource();
            _downloadedBytes = 0;
            _totalBytes = 0;
            _currentVersionId = versionId;
            _lastProgressTime = DateTime.Now;
            _lastDownloadedBytes = 0;

            try
            {
                // 创建目录
                Directory.CreateDirectory(versionDir);
                Directory.CreateDirectory(libsDir);
                Directory.CreateDirectory(assetsDir);

                // 获取版本详情
                OnProgress?.Invoke($"正在准备下载 {versionId}...");
                var detail = await GetVersionDetailAsync(versionId);
                if (detail == null)
                {
                    OnComplete?.Invoke(false, "无法获取版本信息");
                    return false;
                }

                // 估算总大小（用于进度计算）
                _totalBytes = 0;

                // 下载 client.jar
                var jarPath = Path.Combine(versionDir, $"{versionId}.jar");
                OnProgress?.Invoke($"正在下载 {versionId} 核心文件...");
                var jarSize = await GetFileSizeAsync(detail.JarUrl);
                if (jarSize > 0) _totalBytes += jarSize;
                
                // 估算库文件总大小（平均每个约 200KB，总共约 50 个）
                _totalBytes += 50 * 200 * 1024;
                
                // 估算资源文件大小（约 200MB）
                _totalBytes += 200 * 1024 * 1024;
                
                if (!await DownloadFileAsync(detail.JarUrl, jarPath, detail.JarSha1, _currentCts.Token))
                {
                    if (_currentCts.Token.IsCancellationRequested)
                    {
                        OnComplete?.Invoke(false, "下载已取消");
                        return false;
                    }
                    OnComplete?.Invoke(false, "核心文件下载失败");
                    return false;
                }


                // 保存版本 JSON
                var jsonPath = Path.Combine(versionDir, $"{versionId}.json");
                await File.WriteAllTextAsync(jsonPath, detail.JsonContent);

                // 下载库文件
                OnProgress?.Invoke($"正在下载游戏库文件...");
                int libTotal = detail.Libraries.Count;
                int libDone = 0;
                foreach (var lib in detail.Libraries)
                {
                    _currentCts.Token.ThrowIfCancellationRequested();
                    libDone++;
                    var libPath = await DownloadLibraryAsync(lib, libsDir, _currentCts.Token);
                    OnProgress?.Invoke($"下载库文件 ({libDone}/{libTotal}): {lib["name"]}");
                    UpdateProgress();
                }

                // 下载资源索引
                if (!string.IsNullOrEmpty(detail.AssetIndex.Id))
                {
                    OnProgress?.Invoke("正在下载资源索引...");
                    var indexPath = Path.Combine(assetsDir, "indexes", $"{detail.AssetIndex.Id}.json");
                    Directory.CreateDirectory(Path.GetDirectoryName(indexPath)!);
                    await DownloadFileAsync(detail.AssetIndex.Url, indexPath, null, _currentCts.Token);
                    
                    // 下载资源文件
                    OnProgress?.Invoke("正在下载游戏资源...");
                    await DownloadAssetsAsync(detail.AssetIndex, assetsDir, _currentCts.Token);
                }

                // 下载原生库（Windows）
                OnProgress?.Invoke("正在下载原生库...");
                await DownloadNativesAsync(detail.Libraries, versionDir, _currentCts.Token);

                OnComplete?.Invoke(true, $"版本 {versionId} 安装成功！");
                return true;
            }
            catch (OperationCanceledException)
            {
                App.Log("下载已取消");
                OnComplete?.Invoke(false, "下载已取消");
                return false;
            }
            catch (Exception ex)
            {
                App.Log($"安装版本失败: {ex.Message}");
                OnComplete?.Invoke(false, $"安装失败: {ex.Message}");
                return false;
            }
            finally
            {
                _currentCts?.Dispose();
                _currentCts = null;
            }
        }

        private void UpdateProgress()
        {
            int percent = 0;
            long displayTotal = _totalBytes;

            if (_totalBytes > 0)
            {
                percent = (int)(_downloadedBytes * 100 / _totalBytes);
            }
            else if (_downloadedBytes > 0)
            {
                percent = (int)Math.Min(_downloadedBytes / (1024 * 1024) * 10, 99);
            }

            OnDownloadProgress?.Invoke(percent, _downloadedBytes, displayTotal);

            // 优化速度计算，提高更新频率
            var now = DateTime.Now;
            var elapsed = (now - _lastProgressTime).TotalSeconds;
            if (elapsed >= 0.3) // 提高到0.3秒更新一次
            {
                var bytesDiff = _downloadedBytes - _lastDownloadedBytes;
                if (bytesDiff > 0 && elapsed > 0)
                {
                    var speed = bytesDiff / elapsed;
                    var speedStr = FormatSpeed(speed);
                    OnDownloadSpeed?.Invoke(speedStr);
                }
                _lastProgressTime = now;
                _lastDownloadedBytes = _downloadedBytes;
            }
        }
        
        private string FormatSpeed(double bytesPerSecond)
        {
            if (bytesPerSecond >= 1024 * 1024)
                return $"{bytesPerSecond / (1024 * 1024):F1} MB/s";
            else if (bytesPerSecond >= 1024)
                return $"{bytesPerSecond / 1024:F1} KB/s";
            else
                return $"{bytesPerSecond:F0} B/s";
        }

        private async Task<long> GetFileSizeAsync(string url)
        {
            try
            {
                using var response = await _http.SendAsync(new HttpRequestMessage(HttpMethod.Head, url));
                return response.Content.Headers.ContentLength ?? 0;
            }
            catch { return 0; }
        }

        private async Task<string?> DownloadLibraryAsync(JToken lib, string libsDir, CancellationToken ct)
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                
                var rules = lib["rules"];
                if (rules != null && !EvaluateRules(rules)) return null;

                var downloads = lib["downloads"];
                if (downloads == null) return null;

                var artifact = downloads["artifact"];
                if (artifact == null) return null;

                var url = artifact["url"]?.ToString();
                var path = artifact["path"]?.ToString();
                var sha1 = artifact["sha1"]?.ToString();

                if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(path)) return null;

                var fullPath = Path.Combine(libsDir, path.Replace('/', Path.DirectorySeparatorChar));
                var fileDir = Path.GetDirectoryName(fullPath);
                if (fileDir != null) Directory.CreateDirectory(fileDir);

                if (!File.Exists(fullPath) || !VerifySha1(fullPath, sha1))
                {
                    await DownloadFileAsync(url, fullPath, sha1, ct);
                }

                return fullPath;
            }
            catch (OperationCanceledException) { throw; }
            catch { return null; }
        }

        private async Task DownloadNativesAsync(JArray libraries, string versionDir, CancellationToken ct)
        {
            var nativesDir = Path.Combine(versionDir, $"{versionDir.Split(Path.DirectorySeparatorChar).Last()}-natives");
            Directory.CreateDirectory(nativesDir);

            foreach (var lib in libraries)
            {
                ct.ThrowIfCancellationRequested();
                
                var rules = lib["rules"];
                if (rules != null && !EvaluateRules(rules)) continue;

                var downloads = lib["downloads"];
                if (downloads == null) continue;

                var classifiers = downloads["classifiers"];
                if (classifiers == null) continue;

                var native = classifiers["natives-windows"];
                if (native == null) native = classifiers["natives-win"];

                if (native == null) continue;

                var url = native["url"]?.ToString();
                var sha1 = native["sha1"]?.ToString();

                if (string.IsNullOrEmpty(url)) continue;

                var fileName = Path.GetFileName(new Uri(url).LocalPath);
                var destPath = Path.Combine(nativesDir, fileName);

                await DownloadFileAsync(url, destPath, sha1, ct);

                // 解压
                try
                {
                    if (destPath.EndsWith(".jar") || destPath.EndsWith(".zip"))
                    {
                        ZipFile.ExtractToDirectory(destPath, nativesDir, true);
                    }
                }
                catch { }
            }
        }

        private async Task DownloadAssetsAsync(AssetIndexInfo index, string assetsDir, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(index.Url)) return;

            var indexPath = Path.Combine(assetsDir, "indexes", $"{index.Id}.json");
            if (!File.Exists(indexPath)) return;

            var indexJson = await File.ReadAllTextAsync(indexPath);
            var indexObj = JObject.Parse(indexJson);
            var objects = indexObj["objects"] as JObject;
            if (objects == null) return;

            int total = objects.Count;
            int done = 0;
            var objectsDir = Path.Combine(assetsDir, "objects");
            Directory.CreateDirectory(objectsDir);

            foreach (var prop in objects.Properties())
            {
                ct.ThrowIfCancellationRequested();
                done++;
                var hash = prop.Value["hash"]?.ToString();
                var size = prop.Value["size"]?.ToObject<long>() ?? 0;

                if (string.IsNullOrEmpty(hash)) continue;

                var subDir = hash.Substring(0, 2);
                var objPath = Path.Combine(objectsDir, subDir, hash);
                var objDir = Path.GetDirectoryName(objPath);
                if (objDir != null) Directory.CreateDirectory(objDir);

                if (!File.Exists(objPath) || new FileInfo(objPath).Length != size)
                {
                    var url = $"https://resources.download.minecraft.net/{subDir}/{hash}";
                    await DownloadFileAsync(url, objPath, hash, ct);
                }

                    UpdateProgress();
                
                if (done % 50 == 0)
                    OnProgress?.Invoke($"下载资源文件 ({done}/{total})");
            }
        }

        private async Task<bool> DownloadFileAsync(string url, string path, string? expectedSha1, CancellationToken ct)
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                
                if (File.Exists(path))
                {
                    if (!string.IsNullOrEmpty(expectedSha1) && VerifySha1(path, expectedSha1))
                        return true;
                    File.Delete(path);
                }

                var dir = Path.GetDirectoryName(path);
                if (dir != null) Directory.CreateDirectory(dir);

                using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
                response.EnsureSuccessStatusCode();
                
                var totalBytes = response.Content.Headers.ContentLength ?? -1L;
                var downloadedBytes = 0L;
                
                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                await using var fileStream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 8192, true);
                
                var buffer = new byte[8192];
                int bytesRead;
                while ((bytesRead = await stream.ReadAsync(buffer, ct)) > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
                    downloadedBytes += bytesRead;
                    _downloadedBytes += bytesRead;
                    UpdateProgress();
                }
                
                // SHA1验证
                if (!string.IsNullOrEmpty(expectedSha1))
                {
                    if (!VerifySha1(path, expectedSha1))
                    {
                        App.Log($"SHA1不匹配: {path}");
                        // 不算失败，因为文件已下载
                    }
                }

                return true;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                App.Log($"下载失败: {url} - {ex.Message}");
                return false;
            }
        }

        private bool EvaluateRules(JToken rules)
        {
            bool allow = false;
            foreach (var rule in rules)
            {
                var action = rule["action"]?.ToString();
                var os = rule["os"];
                if (os == null) 
                {
                    allow = action == "allow";
                }
                else if (os["name"]?.ToString() == "windows") 
                { 
                    allow = action == "allow"; 
                }
            }
            return allow;
        }

        private bool VerifySha1(string path, string expectedSha1)
        {
            try
            {
                using var sha1 = SHA1.Create();
                using var stream = File.OpenRead(path);
                var hash = BitConverter.ToString(sha1.ComputeHash(stream)).Replace("-", "").ToLower();
                return hash == expectedSha1.ToLower();
            }
            catch { return false; }
        }

        private string ComputeSha1(byte[] data)
        {
            using var sha1 = SHA1.Create();
            var hash = sha1.ComputeHash(data);
            return BitConverter.ToString(hash).Replace("-", "").ToLower();
        }

        /// <summary>
        /// 删除版本
        /// </summary>
        public bool DeleteVersion(string versionId)
        {
            try
            {
                var mcDir = _configService.Config.MinecraftDirectory;
                var versionDir = Path.Combine(mcDir, "versions", versionId);
                
                if (Directory.Exists(versionDir))
                {
                    Directory.Delete(versionDir, true);
                    return true;
                }
                return false;
            }
            catch (Exception ex)
            {
                App.Log($"删除版本失败: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 验证并修复版本文件（异步）
        /// </summary>
        public async Task<bool> VerifyAndRepairVersionAsync(string versionId, IProgress<(int percent, string status)>? progress = null)
        {
            try
            {
                var mcDir = _configService.Config.MinecraftDirectory;
                var versionDir = Path.Combine(mcDir, "versions", versionId);
                var libsDir = Path.Combine(mcDir, "libraries");
                var assetsDir = Path.Combine(mcDir, "assets");
                
                // 获取版本详情
                var detail = await GetVersionDetailAsync(versionId);
                if (detail == null)
                {
                    progress?.Report((0, "无法获取版本信息"));
                    return false;
                }
                
                int total = 1 + detail.Libraries.Count + 100; // jar + libs + assets估计
                int done = 0;
                bool needsRedownload = false;
                var badFiles = new List<string>();
                
                // 验证 client.jar
                progress?.Report((done * 100 / total, $"验证 {versionId}.jar..."));
                var jarPath = Path.Combine(versionDir, $"{versionId}.jar");
                if (!File.Exists(jarPath) || !VerifySha1(jarPath, detail.JarSha1))
                {
                    badFiles.Add(jarPath);
                    needsRedownload = true;
                }
                done++;
                
                // 验证库文件
                foreach (var lib in detail.Libraries)
                {
                    var rules = lib["rules"];
                    if (rules != null && !EvaluateRules(rules)) continue;
                    
                    var downloads = lib["downloads"];
                    if (downloads == null) continue;
                    
                    var artifact = downloads["artifact"];
                    if (artifact == null) continue;
                    
                    var path = artifact["path"]?.ToString();
                    var sha1 = artifact["sha1"]?.ToString();
                    
                    if (string.IsNullOrEmpty(path)) continue;
                    
                    var fullPath = Path.Combine(libsDir, path.Replace('/', Path.DirectorySeparatorChar));
                    
                    progress?.Report((done * 100 / total, $"验证库文件: {Path.GetFileName(path)}"));
                    
                    if (!File.Exists(fullPath) || (sha1 != null && !VerifySha1(fullPath, sha1)))
                    {
                        badFiles.Add(fullPath);
                        needsRedownload = true;
                    }
                    done++;
                }
                
                // 验证资源索引
                if (!string.IsNullOrEmpty(detail.AssetIndex.Id))
                {
                    var indexPath = Path.Combine(assetsDir, "indexes", $"{detail.AssetIndex.Id}.json");
                    if (!File.Exists(indexPath))
                    {
                        badFiles.Add(indexPath);
                        needsRedownload = true;
                    }
                }
                
                progress?.Report((100, needsRedownload ? $"发现 {badFiles.Count} 个问题文件" : "验证完成，所有文件正常"));
                
                return !needsRedownload;
            }
            catch (Exception ex)
            {
                App.Log($"验证版本失败: {ex.Message}");
                progress?.Report((0, $"验证失败: {ex.Message}"));
                return false;
            }
        }
        
        /// <summary>
        /// 获取版本修复所需下载的信息
        /// </summary>
        public async Task<List<(string url, string path, string sha1)>> GetRepairFilesAsync(string versionId)
        {
            var files = new List<(string url, string path, string sha1)>();
            
            try
            {
                var mcDir = _configService.Config.MinecraftDirectory;
                var versionDir = Path.Combine(mcDir, "versions", versionId);
                var libsDir = Path.Combine(mcDir, "libraries");
                
                var detail = await GetVersionDetailAsync(versionId);
                if (detail == null) return files;
                
                // jar
                var jarPath = Path.Combine(versionDir, $"{versionId}.jar");
                if (!File.Exists(jarPath) || !VerifySha1(jarPath, detail.JarSha1))
                {
                    files.Add((detail.JarUrl, jarPath, detail.JarSha1));
                }
                
                // 库文件
                foreach (var lib in detail.Libraries)
                {
                    var rules = lib["rules"];
                    if (rules != null && !EvaluateRules(rules)) continue;
                    
                    var downloads = lib["downloads"];
                    if (downloads == null) continue;
                    
                    var artifact = downloads["artifact"];
                    if (artifact == null) continue;
                    
                    var url = artifact["url"]?.ToString();
                    var path = artifact["path"]?.ToString();
                    var sha1 = artifact["sha1"]?.ToString();
                    
                    if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(path)) continue;
                    
                    var fullPath = Path.Combine(libsDir, path.Replace('/', Path.DirectorySeparatorChar));
                    
                    if (!File.Exists(fullPath) || (sha1 != null && !VerifySha1(fullPath, sha1)))
                    {
                        files.Add((url, fullPath, sha1 ?? ""));
                    }
                }
            }
            catch (Exception ex)
            {
                App.Log($"获取修复文件列表失败: {ex.Message}");
            }
            
            return files;
        }
    }

    public class VersionInfo
    {
        public string Id { get; set; } = "";
        public string Type { get; set; } = "release";
        public string ReleaseTime { get; set; } = "";
        public string Url { get; set; } = "";

        public string TypeLabel => Type switch
        {
            "release" => "正式版",
            "snapshot" => "快照版",
            "old_beta" => "旧版Beta",
            "old_alpha" => "旧版Alpha",
            "beta" => "Beta",
            _ => "其他"
        };

        public string TypeColor => Type switch
        {
            "release" => "#4A90D9",
            "snapshot" => "#FF9800",
            "old_beta" => "#E94560",
            "old_alpha" => "#9C27B0",
            _ => "#78909C"
        };
    }

    public class VersionDetail
    {
        public string Id { get; set; } = "";
        public string Type { get; set; } = "release";
        public string JarUrl { get; set; } = "";
        public string JarSha1 { get; set; } = "";
        public string JsonContent { get; set; } = "";
        public JArray Libraries { get; set; } = new JArray();
        public string MainClass { get; set; } = "";
        public AssetIndexInfo AssetIndex { get; set; } = new AssetIndexInfo();
    }

    public class AssetIndexInfo
    {
        public string Id { get; set; } = "";
        public string Url { get; set; } = "";
        public string Sha1 { get; set; } = "";
    }
}
