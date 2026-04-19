using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Newtonsoft.Json.Linq;

namespace MCLauncher.Services
{
    public class SkinService
    {
        private readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

        public async Task<string?> DownloadSkinAsync(string username, string skinsDir)
        {
            try
            {
                Directory.CreateDirectory(skinsDir);
                var skinPath = Path.Combine(skinsDir, $"{username}.png");

                if (File.Exists(skinPath))
                    return skinPath;

                // 尝试从Mojang API获取正版用户的皮肤
                var profileUrl = $"https://api.mojang.com/users/profiles/minecraft/{username}";
                var profileResponse = await _http.GetStringAsync(profileUrl);
                var profile = JObject.Parse(profileResponse);
                var uuid = profile["id"]?.ToString();

                if (!string.IsNullOrEmpty(uuid))
                {
                    var texturesUrl = $"https://sessionserver.mojang.com/session/minecraft/profile/{uuid}";
                    var texturesResponse = await _http.GetStringAsync(texturesUrl);
                    var texturesJson = JObject.Parse(texturesResponse);
                    var textures = texturesJson["properties"]?[0]?["value"]?.ToString();
                    if (!string.IsNullOrEmpty(textures))
                    {
                        var decoded = System.Text.Encoding.UTF8.GetString(
                            Convert.FromBase64String(textures));
                        var texObj = JObject.Parse(decoded);
                        var skinUrl = texObj["textures"]?["SKIN"]?["url"]?.ToString();
                        if (!string.IsNullOrEmpty(skinUrl))
                        {
                            await DownloadFileAsync(skinUrl, skinPath);
                            return skinPath;
                        }
                    }
                }
                return null;
            }
            catch { return null; }
        }

        public async Task<BitmapImage?> GetAvatarImageAsync(string username, int size = 32)
        {
            try
            {
                var url = $"https://mc-heads.net/avatar/{username}/{size}";
                var bytes = await _http.GetByteArrayAsync(url);
                var image = new BitmapImage();
                using var ms = new MemoryStream(bytes);
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = ms;
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch { return null; }
        }

        public async Task<BitmapImage?> GetBodyImageAsync(string username)
        {
            try
            {
                var url = $"https://mc-heads.net/body/{username}/128";
                var bytes = await _http.GetByteArrayAsync(url);
                var image = new BitmapImage();
                using var ms = new MemoryStream(bytes);
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = ms;
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch { return null; }
        }

        public string GetSkinDirectory()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "XCLauncher", "skins");
        }

        private async Task DownloadFileAsync(string url, string destPath)
        {
            var bytes = await _http.GetByteArrayAsync(url);
            await File.WriteAllBytesAsync(destPath, bytes);
        }
    }
}
