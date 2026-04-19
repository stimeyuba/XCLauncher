using System;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace MCLauncher.Services
{
    public class ServerStatusService
    {
        private readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };

        /// <summary>
        /// 检查服务器是否在线（TCP端口检测）
        /// </summary>
        public async Task<(bool Online, string Message)> CheckServerStatusAsync(string address, int port)
        {
            try
            {
                using var client = new TcpClient();
                var connectTask = client.ConnectAsync(address, port);
                if (await Task.WhenAny(connectTask, Task.Delay(3000)) == connectTask)
                {
                    if (client.Connected)
                        return (true, "在线");
                }
                return (false, "连接超时");
            }
            catch (Exception ex)
            {
                return (false, $"离线: {ex.Message}");
            }
        }

        /// <summary>
        /// 尝试通过HTTP检测服务器状态（部分服务端支持）
        /// </summary>
        public async Task<(bool Online, string Version, int OnlinePlayers)> CheckViaHttpAsync(string address, int port)
        {
            try
            {
                // 尝试带 /ping 的 API 端点（Paper/Velocity 等支持）
                var url = $"http://{address}:{port}/ping";
                var resp = await _http.GetStringAsync(url);
                // 如果有响应，解析JSON获取版本和在线人数
                return (true, "支持", 0);
            }
            catch
            {
                return (false, "", 0);
            }
        }
    }
}
