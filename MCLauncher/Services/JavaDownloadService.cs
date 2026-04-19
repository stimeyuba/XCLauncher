using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace MCLauncher.Services
{
    public class JavaDownloadService
    {
        private readonly ConfigService _configService;
        private readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        private CancellationTokenSource? _currentCts;

        public event Action<string>? OnProgress;
        public event Action<bool, string>? OnComplete;
        public event Action<int>? OnDownloadProgress;

        public bool IsDownloading => _currentCts != null && !_currentCts.IsCancellationRequested;

        public void CancelDownload() => _currentCts?.Cancel();

        public JavaDownloadService(ConfigService configService) { _configService = configService; }

        public async Task<bool> DownloadJavaAsync(string javaVersion, string mcVersion)
        {
            _currentCts = new CancellationTokenSource();
            
            try
            {
                var mcJavaVer = GetJavaVersionForMc(mcVersion);
                OnProgress?.Invoke($"正在查询 Adoptium API (Java {mcJavaVer})...");

                var apiUrl = $"https://api.adoptium.net/v3/assets/latest/{mcJavaVer}/hotspot?architecture=x64&image_type=jdk&os=windows";
                var response = await _http.GetStringAsync(apiUrl);
                var array = JArray.Parse(response);

                if (array.Count == 0)
                {
                    OnComplete?.Invoke(false, "未找到对应版本的Java");
                    return false;
                }

                var releaseLink = array[0]?["binary"]?["package"]?["link"]?.ToString();
                var releaseName = array[0]?["binary"]?["package"]?["name"]?.ToString();
                var releaseSize = array[0]?["binary"]?["package"]?["size"]?.ToObject<long>() ?? 0;
                
                if (string.IsNullOrEmpty(releaseLink))
                {
                    OnComplete?.Invoke(false, "无法获取下载链接");
                    return false;
                }

                OnProgress?.Invoke($"找到 Java {mcJavaVer}: {releaseName}");

                var mcDir = _configService.Config.MinecraftDirectory;
                var javaHome = Path.Combine(mcDir, "runtime", $"java-{mcJavaVer}-x64");
                
                // 检查是否已安装
                var existingJavaw = FindJavawInDirectory(javaHome);
                if (existingJavaw != null)
                {
                    var javawSize = new FileInfo(existingJavaw).Length;
                    if (javawSize > 100000) // 至少100KB
                    {
                        OnProgress?.Invoke("Java 已存在，无需下载");
                        OnComplete?.Invoke(true, existingJavaw);
                        return true;
                    }
                }

                Directory.CreateDirectory(javaHome);
                var tempZip = Path.Combine(Path.GetTempPath(), $"java-{Guid.NewGuid()}.zip");

                OnProgress?.Invoke("正在下载 Java (可能需要几分钟)...");
                
                // 使用真实进度下载
                await DownloadFileAsync(releaseLink, tempZip, releaseSize, _currentCts.Token);

                OnProgress?.Invoke("正在解压...");
                ZipFile.ExtractToDirectory(tempZip, javaHome, true);
                
                try { File.Delete(tempZip); } catch { }

                var javaw = FindJavawInDirectory(javaHome);
                
                // 验证javaw.exe是否存在且文件大小正常
                if (javaw == null || new FileInfo(javaw).Length < 100000)
                {
                    // 清理不完整的安装
                    try { if (Directory.Exists(javaHome)) Directory.Delete(javaHome, true); } catch { }
                    OnComplete?.Invoke(false, "Java解压失败，文件不完整");
                    return false;
                }

                OnComplete?.Invoke(true, javaw);
                return true;
            }
            catch (OperationCanceledException)
            {
                OnComplete?.Invoke(false, "下载已取消");
                return false;
            }
            catch (Exception ex)
            {
                OnComplete?.Invoke(false, $"下载失败: {ex.Message}");
                return false;
            }
            finally
            {
                _currentCts?.Dispose();
                _currentCts = null;
            }
        }

        private string? FindJavawInDirectory(string baseDir)
        {
            if (!Directory.Exists(baseDir)) return null;
            
            var direct = Path.Combine(baseDir, "bin", "javaw.exe");
            if (File.Exists(direct) && new FileInfo(direct).Length > 100000)
                return direct;
                
            foreach (var dir in Directory.GetDirectories(baseDir))
            {
                var javaw = Path.Combine(dir, "bin", "javaw.exe");
                if (File.Exists(javaw) && new FileInfo(javaw).Length > 100000)
                    return javaw;
            }
            return null;
        }

        private string GetJavaVersionForMc(string mcVersion)
        {
            var v = mcVersion.TrimStart('v');
            if (v.StartsWith("1.21") || v.StartsWith("1.20")) return "21";
            if (v.StartsWith("1.19") || v.StartsWith("1.18")) return "17";
            if (v.StartsWith("1.17")) return "16";
            return "8";
        }

        private async Task DownloadFileAsync(string url, string destPath, long totalSize, CancellationToken ct)
        {
            using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();
            
            var actualTotal = response.Content.Headers.ContentLength ?? totalSize;
            var downloadedBytes = 0L;
            
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            await using var fileStream = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 8192, true);
            
            var buffer = new byte[8192];
            int bytesRead;
            while ((bytesRead = await stream.ReadAsync(buffer, ct)) > 0)
            {
                await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
                downloadedBytes += bytesRead;
                if (actualTotal > 0)
                    OnDownloadProgress?.Invoke((int)(downloadedBytes * 100 / actualTotal));
            }
        }
    }
}
