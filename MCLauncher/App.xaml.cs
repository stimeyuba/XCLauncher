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
        public static ConfigService ConfigService { get; private set; } = new ConfigService();
        public static MinecraftService MinecraftService { get; private set; } = null!;
        public static SkinService SkinService { get; private set; } = null!;
        public static PerformanceService PerformanceService { get; private set; } = null!;
        public static NotificationService NotificationService { get; private set; } = null!;
        public static JavaDownloadService JavaDownloadService { get; private set; } = null!;
        public static VersionDownloadService VersionDownloadService { get; private set; } = null!;
        public static ServerStatusService ServerStatusService { get; private set; } = null!;

        private void App_OnStartup(object sender, StartupEventArgs e)
        {
            try
            {
                new ToastContentBuilder()
                    .AddText("MCLauncher 启动中...")
                    .AddText("正在初始化，请稍候")
                    .Show();
            }
            catch { }

            Log("=== MCLauncher starting ===");

            try
            {
                ConfigService = new ConfigService();
                ConfigService.Load();
                Log("Config loaded OK");
            }
            catch (Exception ex)
            {
                Log("Config load failed: " + ex.Message);
                ConfigService = new ConfigService();
            }

            try
            {
                PerformanceService = new PerformanceService();
                DetectPerformanceAsync();
            }
            catch (Exception ex)
            {
                Log("PerformanceService init failed: " + ex.Message);
                PerformanceService = new PerformanceService();
            }

            try
            {
                MinecraftService = new MinecraftService(ConfigService);
                SkinService = new SkinService();
                NotificationService = new NotificationService(ConfigService);
                JavaDownloadService = new JavaDownloadService(ConfigService);
                VersionDownloadService = new VersionDownloadService(ConfigService);
                ServerStatusService = new ServerStatusService();
                Log("All services initialized OK");

                NotificationService.Show("MCLauncher 就绪", "启动器已成功加载！", NotificationType.Success);
            }
            catch (Exception ex)
            {
                Log("Some services failed: " + ex.Message);
            }

            try
            {
                Log("Creating main window...");
                var mainWindow = new MainWindow();
                mainWindow.Show();
                Log("MainWindow shown OK");
            }
            catch (Exception ex)
            {
                Log("FATAL: MainWindow creation failed - " + ex.ToString());
                ShowErrorToast("MCLauncher 启动失败", ex.Message);
                MessageBox.Show("窗口创建失败：\n" + ex.Message + "\n\n" + ex.StackTrace,
                    "MCLauncher 错误", MessageBoxButton.OK, MessageBoxImage.Error);
                Environment.Exit(1);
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

        private async void DetectPerformanceAsync()
        {
            try
            {
                await Task.Delay(2000);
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
        }

        public static void Log(string message)
        {
            try
            {
                var logDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "MCLauncher", "logs");
                Directory.CreateDirectory(logDir);
                var logFile = Path.Combine(logDir, $"launcher_{DateTime.Now:yyyyMMdd}.log");
                var entry = $"[{DateTime.Now:HH:mm:ss}] {message}";
                File.AppendAllText(logFile, entry + Environment.NewLine);
                System.Diagnostics.Debug.WriteLine(entry);
            }
            catch { }
        }
    }
}
