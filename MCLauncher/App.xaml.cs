using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using MCLauncher.Services;
using MCLauncher.Views;
using Microsoft.Toolkit.Uwp.Notifications;

namespace MCLauncher
{
    public partial class App : Application
    {
        // 核心服务（启动时立即加载）
        public static ConfigService ConfigService { get; private set; } = new ConfigService();
        public static MinecraftService MinecraftService { get; private set; } = null!;
        public static NotificationService NotificationService { get; private set; } = null!;
        public static PerformanceService PerformanceService { get; private set; } = null!;

        // 延迟加载服务（后台初始化）
        private static SkinService? _skinService;
        private static JavaDownloadService? _javaDownloadService;
        private static VersionDownloadService? _versionDownloadService;
        private static ServerStatusService? _serverStatusService;

        // 延迟加载属性
        public static SkinService SkinService => _skinService ??= new SkinService();
        public static JavaDownloadService JavaDownloadService => _javaDownloadService ??= new JavaDownloadService(ConfigService);
        public static VersionDownloadService VersionDownloadService => _versionDownloadService ??= new VersionDownloadService(ConfigService);
        public static ServerStatusService ServerStatusService => _serverStatusService ??= new ServerStatusService();

        // 启动计时器
        private static readonly System.Diagnostics.Stopwatch _startupTimer = new();

        private void App_OnStartup(object sender, StartupEventArgs e)
        {
            _startupTimer.Start();
            Log("=== MCLauncher starting ===");

            // 阶段1: 核心配置加载（必须同步）
            try
            {
                ConfigService.Load();
                Log($"Config loaded in {_startupTimer.ElapsedMilliseconds}ms");
            }
            catch (Exception ex)
            {
                Log("Config load failed: " + ex.Message);
                ConfigService = new ConfigService();
            }

            // 阶段2: 核心服务初始化
            try
            {
                MinecraftService = new MinecraftService(ConfigService);
                NotificationService = new NotificationService(ConfigService);
                PerformanceService = new PerformanceService();
                Log($"Core services initialized in {_startupTimer.ElapsedMilliseconds}ms");
            }
            catch (Exception ex)
            {
                Log("Core services init failed: " + ex.Message);
            }

            // 阶段3: 创建主窗口（立即显示）
            try
            {
                Log("Creating main window...");
                var mainWindow = new MainWindow();
                mainWindow.Show();
                Log($"MainWindow shown in {_startupTimer.ElapsedMilliseconds}ms");
            }
            catch (Exception ex)
            {
                Log("FATAL: MainWindow creation failed - " + ex.ToString());
                ShowErrorToast("MCLauncher 启动失败", ex.Message);
                MessageBox.Show("窗口创建失败：\n" + ex.Message + "\n\n" + ex.StackTrace,
                    "MCLauncher 错误", MessageBoxButton.OK, MessageBoxImage.Error);
                Environment.Exit(1);
            }

            // 阶段4: 后台初始化非核心服务（不阻塞UI）
            _ = Task.Run(() => InitializeBackgroundServices());

            _startupTimer.Stop();
            Log($"Total startup time: {_startupTimer.ElapsedMilliseconds}ms");
        }

        private void InitializeBackgroundServices()
        {
            try
            {
                // 性能检测
                Task.Run(async () =>
                {
                    try
                    {
                        await Task.Delay(1000);
                        var rec = await PerformanceService.DetectPerformanceAsync();
                        Log("Performance detected: " + (rec.ShouldReduceEffects ? "low" : "high"));
                        if (rec.ShouldReduceEffects)
                        {
                            ConfigService.Config.Theme.EnableAnimations = false;
                            ConfigService.Config.Theme.EnableGlassEffect = false;
                            ConfigService.Save();
                            Log("Effects auto-disabled for low performance");
                        }
                    }
                    catch (Exception ex)
                    {
                        Log("Performance detection error: " + ex.Message);
                    }
                }).GetAwaiter().GetResult();

                // 后台服务初始化（使用延迟加载）
                _ = SkinService;
                _ = JavaDownloadService;
                _ = VersionDownloadService;
                _ = ServerStatusService;

                Log("Background services initialized");

                // 发送就绪通知
                Dispatcher.Invoke(() =>
                {
                    NotificationService.Show("MCLauncher 就绪", "启动器已成功加载！", NotificationType.Success);
                });
            }
            catch (Exception ex)
            {
                Log("Background services init failed: " + ex.Message);
            }
        }

        private void ShowErrorToast(string title, string message)
        {
            try
            {
                new ToastContentBuilder()
                    .AddText(title)
                    .AddText(message)
                    .Show();
            }
            catch { }
        }

        private void App_OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            Log("FATAL: Dispatcher UnhandledException - " + e.Exception.ToString());
            ShowErrorToast("MCLauncher 发生错误", e.Exception.Message);
            MessageBox.Show("发生未处理的错误：\n" + e.Exception.Message + "\n\n" + e.Exception.StackTrace,
                "MCLauncher 错误", MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        }

        private void App_OnExit(object sender, ExitEventArgs e)
        {
            // 清理资源
            try
            {
                // 释放延迟加载的服务
                (_skinService as IDisposable)?.Dispose();
                (_javaDownloadService as IDisposable)?.Dispose();
                (_versionDownloadService as IDisposable)?.Dispose();
                (_serverStatusService as IDisposable)?.Dispose();

                // 强制垃圾回收
                GC.Collect();
                GC.WaitForPendingFinalizers();

                Log("Application exiting, resources cleaned up");
            }
            catch (Exception ex)
            {
                Log("Cleanup error: " + ex.Message);
            }
        }

        private static readonly object _logLock = new();
        private static readonly Queue<string> _logQueue = new();
        private static System.Threading.Timer? _logTimer;

        public static void Log(string message)
        {
            try
            {
                var entry = $"[{DateTime.Now:HH:mm:ss}] {message}";
                System.Diagnostics.Debug.WriteLine(entry);

                lock (_logLock)
                {
                    _logQueue.Enqueue(entry);

                    // 启动定时刷盘（避免频繁IO）
                    if (_logTimer == null)
                    {
                        _logTimer = new System.Threading.Timer(FlushLogs, null, 1000, 1000);
                    }
                }
            }
            catch { }
        }

        private static void FlushLogs(object? state)
        {
            try
            {
                List<string> entries;
                lock (_logLock)
                {
                    if (_logQueue.Count == 0) return;
                    entries = new List<string>(_logQueue);
                    _logQueue.Clear();
                }

                var logDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "MCLauncher", "logs");
                Directory.CreateDirectory(logDir);
                var logFile = Path.Combine(logDir, $"launcher_{DateTime.Now:yyyyMMdd}.log");
                File.AppendAllLines(logFile, entries);
            }
            catch { }
        }
    }
}
