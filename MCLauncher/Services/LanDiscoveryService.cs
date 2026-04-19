using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MCLauncher.Services
{
    /// <summary>
    /// 局域网服务器发现服务
    /// 通过 UDP 广播/监听实现局域网内 MC 服务器的自动发现
    /// </summary>
    public class LanDiscoveryService : IDisposable
    {
        // Minecraft LAN 广播标准端口
        private const int BroadcastPort = 4445;
        // 广播间隔（秒）
        private const int BroadcastIntervalSec = 3;
        // 服务器存活超时（秒）
        private const int ServerTimeoutSec = 10;

        private UdpClient? _listener;
        private UdpClient? _broadcaster;
        private CancellationTokenSource? _listenerCts;
        private CancellationTokenSource? _broadcasterCts;
        private Task? _listenerTask;
        private Task? _broadcasterTask;
        private readonly object _serversLock = new object();
        private bool _isServerMode;
        private bool _isDisposed;

        /// <summary>
        /// 发现的服务器列表变化时触发
        /// </summary>
        public event Action<List<LanServer>>? ServersChanged;

        /// <summary>
        /// 本地缓存的服务器列表
        /// </summary>
        public List<LanServer> Servers { get; } = new List<LanServer>();

        /// <summary>
        /// 本机是否正在广播（作为服务器）
        /// </summary>
        public bool IsRunning { get; private set; }

        /// <summary>
        /// 当前服务器信息（作为服务器广播时使用）
        /// </summary>
        private LanServer? _currentServerInfo;

        /// <summary>
        /// 获取本机局域网 IP
        /// </summary>
        public static string GetLocalIPAddress()
        {
            try
            {
                // 优先获取实际用于联网的 IP
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                    var props = ni.GetIPProperties();
                    foreach (var addr in props.UnicastAddresses)
                    {
                        // 跳过 IPv6 和 link-local
                        if (addr.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        if (IPAddress.IsLoopback(addr.Address)) continue;

                        return addr.Address.ToString();
                    }
                }

                // Fallback: 使用 Dns.GetHostEntry
                var host = Dns.GetHostEntry(Dns.GetHostName());
                foreach (var ip in host.AddressList)
                {
                    if (ip.AddressFamily == AddressFamily.InterNetwork)
                        return ip.ToString();
                }
            }
            catch { }

            return "127.0.0.1";
        }

        /// <summary>
        /// 启动服务器模式：持续广播自身服务器信息
        /// </summary>
        /// <param name="serverName">服务器名称</param>
        /// <param name="port">服务器端口</param>
        /// <param name="mcVersion">MC版本</param>
        /// <param name="playerCount">在线人数</param>
        public async Task StartServerModeAsync(string serverName, int port, string mcVersion = "1.20.1", int playerCount = 0)
        {
            if (IsRunning) return;

            _isServerMode = true;
            _currentServerInfo = new LanServer
            {
                Name = serverName,
                Address = GetLocalIPAddress(),
                Port = port,
                McVersion = mcVersion,
                PlayerCount = playerCount,
                IsLocalServer = true
            };

            // 初始化广播者
            _broadcaster = new UdpClient();
            _broadcaster.EnableBroadcast = true;
            _broadcaster.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);

            _broadcasterCts = new CancellationTokenSource();

            IsRunning = true;

            // 同时监听其他服务器广播
            await StartListenerAsync();

            // 开始广播自己的信息
            _broadcasterTask = Task.Run(async () =>
            {
                var localIp = GetLocalIPAddress();
                var broadcastAddr = GetBroadcastAddress(localIp);

                while (!_broadcasterCts.Token.IsCancellationRequested)
                {
                    try
                    {
                        var msg = BuildBroadcastMessage(_currentServerInfo!);
                        var data = Encoding.UTF8.GetBytes(msg);
                        var endpoint = new IPEndPoint(broadcastAddr, BroadcastPort);
                        await _broadcaster.SendAsync(data, data.Length, endpoint);

                        // 同时发往 255.255.255.255
                        var broadcast255 = new IPEndPoint(IPAddress.Broadcast, BroadcastPort);
                        await _broadcaster.SendAsync(data, data.Length, broadcast255);
                    }
                    catch { }

                    try
                    {
                        await Task.Delay(BroadcastIntervalSec * 1000, _broadcasterCts.Token);
                    }
                    catch (OperationCanceledException) { break; }
                }
            });
        }

        /// <summary>
        /// 启动客户端模式：监听局域网内的服务器广播
        /// </summary>
        public async Task StartClientModeAsync()
        {
            if (IsRunning) return;

            _isServerMode = false;
            IsRunning = true;

            await StartListenerAsync();
        }

        private async Task StartListenerAsync()
        {
            _listener = new UdpClient(BroadcastPort);
            _listener.EnableBroadcast = true;
            _listener.Client.ReceiveTimeout = 0; // 非阻塞

            _listenerCts = new CancellationTokenSource();

            _listenerTask = Task.Run(async () =>
            {
                while (!_listenerCts.Token.IsCancellationRequested)
                {
                    try
                    {
                        var result = await _listener.ReceiveAsync();
                        var msg = Encoding.UTF8.GetString(result.Buffer);
                        var server = ParseBroadcastMessage(msg, result.RemoteEndPoint);

                        if (server != null)
                        {
                            // 检查是否是本机广播（跳过自己）
                            if (server.Address == GetLocalIPAddress() && server.Port == _currentServerInfo?.Port)
                                continue;

                            lock (_serversLock)
                            {
                                var existing = Servers.FirstOrDefault(s =>
                                    s.Address == server.Address && s.Port == server.Port);

                                if (existing != null)
                                {
                                    existing.LastSeen = DateTime.Now;
                                    existing.PlayerCount = server.PlayerCount;
                                    existing.Name = server.Name;
                                }
                                else
                                {
                                    Servers.Add(server);
                                }

                                // 清理超时服务器
                                var now = DateTime.Now;
                                Servers.RemoveAll(s => (now - s.LastSeen).TotalSeconds > ServerTimeoutSec);

                                // 通知 UI 更新
                                var snapshot = Servers.ToList();
                                Task.Run(() => ServersChanged?.Invoke(snapshot));
                            }
                        }
                    }
                    catch (SocketException ex) when (ex.SocketErrorCode == SocketError.Interrupted)
                    {
                        break;
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch
                    {
                        // 忽略其他错误，继续监听
                    }
                }
            });
        }

        /// <summary>
        /// 停止所有服务
        /// </summary>
        public void Stop()
        {
            _listenerCts?.Cancel();
            _broadcasterCts?.Cancel();

            try { _listener?.Close(); } catch { }
            try { _broadcaster?.Close(); } catch { }

            _listenerTask?.Wait(2000);
            _broadcasterTask?.Wait(2000);

            _listener?.Dispose();
            _broadcaster?.Dispose();
            _listenerCts?.Dispose();
            _broadcasterCts?.Dispose();

            lock (_serversLock)
            {
                Servers.Clear();
            }

            IsRunning = false;
        }

        /// <summary>
        /// 手动刷新一次服务器列表（发送探测请求）
        /// </summary>
        public async Task RefreshAsync()
        {
            if (_listener == null) return;

            try
            {
                // 发送探测请求，服务器收到后会回复自己的信息
                var probe = "MC|LAN|PROBE";
                var data = Encoding.UTF8.GetBytes(probe);
                var broadcastAddr = GetBroadcastAddress(GetLocalIPAddress());
                var endpoint = new IPEndPoint(broadcastAddr, BroadcastPort);
                await _listener.SendAsync(data, data.Length, new IPEndPoint(IPAddress.Broadcast, BroadcastPort));
            }
            catch { }
        }

        /// <summary>
        /// 构造广播消息格式：{name}|{address}|{port}|{mcVersion}|{players}
        /// </summary>
        private string BuildBroadcastMessage(LanServer server)
        {
            return $"{server.Name}|{server.Address}|{server.Port}|{server.McVersion}|{server.PlayerCount}";
        }

        /// <summary>
        /// 解析广播消息
        /// </summary>
        private LanServer? ParseBroadcastMessage(string msg, IPEndPoint sender)
        {
            try
            {
                // 格式：{name}|{address}|{port}|{mcVersion}|{players}
                // 或探测请求：MC|LAN|PROBE
                if (msg.StartsWith("MC|LAN|PROBE"))
                {
                    // 这是探测请求，如果有服务器信息则回复
                    if (_currentServerInfo != null && _broadcaster != null)
                    {
                        var localIp = GetLocalIPAddress();
                        var broadcastAddr = GetBroadcastAddress(localIp);
                        var reply = BuildBroadcastMessage(_currentServerInfo);
                        var data = Encoding.UTF8.GetBytes(reply);
                        _ = _broadcaster.SendAsync(data, data.Length, new IPEndPoint(sender.Address, BroadcastPort));
                    }
                    return null;
                }

                var parts = msg.Split('|');
                if (parts.Length >= 3)
                {
                    return new LanServer
                    {
                        Name = parts[0],
                        Address = parts[1],
                        Port = int.TryParse(parts[2], out var p) ? p : 25565,
                        McVersion = parts.Length > 3 ? parts[3] : "未知",
                        PlayerCount = parts.Length > 4 && int.TryParse(parts[4], out var pc) ? pc : 0,
                        LastSeen = DateTime.Now,
                        IsLocalServer = false
                    };
                }
            }
            catch { }

            return null;
        }

        /// <summary>
        /// 根据本机 IP 获取对应的广播地址
        /// </summary>
        private IPAddress GetBroadcastAddress(string localIp)
        {
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                    var props = ni.GetIPProperties();
                    foreach (var addr in props.UnicastAddresses)
                    {
                        if (addr.Address.ToString() != localIp) continue;
                        if (addr.IPv4Mask == null) continue;

                        var ipBytes = addr.Address.GetAddressBytes();
                        var maskBytes = addr.IPv4Mask.GetAddressBytes();
                        var broadcastBytes = new byte[4];
                        for (int i = 0; i < 4; i++)
                            broadcastBytes[i] = (byte)(ipBytes[i] | ~maskBytes[i]);

                        return new IPAddress(broadcastBytes);
                    }
                }
            }
            catch { }

            return IPAddress.Broadcast;
        }

        public void Dispose()
        {
            if (_isDisposed) return;
            _isDisposed = true;
            Stop();
        }
    }

    /// <summary>
    /// 发现的局域网服务器
    /// </summary>
    public class LanServer
    {
        public string Name { get; set; } = "";
        public string Address { get; set; } = "";
        public int Port { get; set; } = 25565;
        public string McVersion { get; set; } = "未知";
        public int PlayerCount { get; set; } = 0;
        public DateTime LastSeen { get; set; } = DateTime.Now;
        public bool IsLocalServer { get; set; }
        public bool IsOnline => (DateTime.Now - LastSeen).TotalSeconds < 10;
    }
}
