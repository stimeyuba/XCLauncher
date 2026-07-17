using System;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace MCLauncher.Services
{
    public class PerformanceService : IDisposable
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetPhysicallyInstalledSystemMemory(out long TotalMemoryKilobytes);
        private PerformanceCounter? _cpuCounter;
        private PerformanceCounter? _ramCounter;
        private PerformanceCounter? _processCpuCounter;
        private Process? _watchedProcess;

        public PerformanceInfo CurrentInfo { get; private set; } = new PerformanceInfo();

        public PerformanceService()
        {
            try
            {
                _cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
                _ramCounter = new PerformanceCounter("Memory", "% Committed Bytes In Use");
                _cpuCounter.NextValue();
                _ramCounter.NextValue();
            }
            catch { }
        }

        public async Task<PerformanceInfo> GetSystemPerformanceAsync()
        {
            return await Task.Run(() =>
            {
                var info = new PerformanceInfo();
                try
                {
                    info.CpuUsage = _cpuCounter?.NextValue() ?? 0;
                    info.RamUsage = _ramCounter?.NextValue() ?? 0;

                    long totalMemoryKB = 0;
                    if (GetPhysicallyInstalledSystemMemory(out totalMemoryKB))
                    {
                        info.TotalRamMB = (int)(totalMemoryKB / 1024);
                    }
                    var gcInfo = GC.GetGCMemoryInfo();
                    info.AvailableRamMB = (int)(gcInfo.TotalAvailableMemoryBytes / 1024 / 1024);
                    info.UsedRamMB = info.TotalRamMB - info.AvailableRamMB;
                    
                    // GPU监控
                    try
                    {
                        using var gpuCounter = new PerformanceCounter("GPU Engine", "Utilization Percentage", "engtype_3D");
                        info.GpuUsage = gpuCounter.NextValue();
                    }
                    catch { info.GpuUsage = 0; }
                }
                catch { }

                if (_watchedProcess != null && !_watchedProcess.HasExited)
                {
                    try
                    {
                        info.ProcessMemoryMB = (int)(_watchedProcess.WorkingSet64 / 1024 / 1024);
                        info.ProcessCpuUsage = _processCpuCounter?.NextValue() ?? 0;
                    }
                    catch { }
                }

                CurrentInfo = info;
                return info;
            });
        }

        public void WatchProcess(Process? process)
        {
            // 清理之前的进程监控
            if (_watchedProcess != null)
            {
                try
                {
                    _processCpuCounter?.Dispose();
                    _processCpuCounter = null;
                }
                catch { }
            }

            _watchedProcess = process;
            if (process != null)
            {
                try
                {
                    _processCpuCounter = new PerformanceCounter("Process", "% Processor Time",
                        process.ProcessName, true);
                    _processCpuCounter.NextValue();
                }
                catch { }
            }
        }

        public void Dispose()
        {
            try
            {
                _cpuCounter?.Dispose();
                _ramCounter?.Dispose();
                _processCpuCounter?.Dispose();
                _watchedProcess = null;
            }
            catch { }
        }

        /// <summary>
        /// 检测是否需要关闭动效（无独显或低端设备）
        /// </summary>
        public async Task<PerformanceRecommendation> DetectPerformanceAsync()
        {
            return await Task.Run(() =>
            {
                var rec = new PerformanceRecommendation { ShouldReduceEffects = false, Reason = "性能充足" };

                try
                {
                    // 检测是否有独立显卡
                    bool hasGPU = false;
                    bool hasGoodGPU = false;
                    using var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_VideoController");
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        var name = obj["Name"]?.ToString()?.ToLower() ?? "";
                        hasGPU = true;
                        // 检测是否是比较好的显卡
                        if (name.Contains("nvidia") || name.Contains("radeon") || name.Contains("rx ") || name.Contains("gtx") || name.Contains("rtx"))
                            hasGoodGPU = true;
                    }

                    // 检测CPU核心数
                    var cpuCount = Environment.ProcessorCount;

                    // 检测内存
                    long totalMemKB = 0;
                    GetPhysicallyInstalledSystemMemory(out totalMemKB);
                    var ramGB = totalMemKB / 1024 / 1024;

                    if (!hasGPU || !hasGoodGPU)
                    {
                        rec.ShouldReduceEffects = true;
                        rec.Reason = hasGPU ? "检测到集成显卡，已自动关闭动效" : "未检测到独立显卡，已自动关闭动效";
                    }
                    else if (cpuCount <= 2)
                    {
                        rec.ShouldReduceEffects = true;
                        rec.Reason = "CPU核心数较少，已自动关闭动效";
                    }
                    else if (ramGB < 8)
                    {
                        rec.ShouldReduceEffects = true;
                        rec.Reason = "内存不足8GB，已自动关闭动效";
                    }
                    else
                    {
                        rec.ShouldReduceEffects = false;
                        rec.Reason = "性能充足，动效已开启";
                    }
                }
                catch
                {
                    rec.ShouldReduceEffects = false;
                }

                return rec;
            });
        }
    }

    public class PerformanceInfo
    {
        public float CpuUsage { get; set; }
        public float RamUsage { get; set; }
        public int TotalRamMB { get; set; }
        public int AvailableRamMB { get; set; }
        public int UsedRamMB { get; set; }
        public int ProcessMemoryMB { get; set; }
        public float ProcessCpuUsage { get; set; }
        public float GpuUsage { get; set; }
        public string GpuName { get; set; } = "N/A";
    }

    public class PerformanceRecommendation
    {
        public bool ShouldReduceEffects { get; set; }
        public string Reason { get; set; } = "";
    }
}
