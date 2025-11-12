using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace GetPublicIPAndInsertAPI
{
    public partial class Form1 : Form
    {
        public Form1()
        {
            InitializeComponent();
        }

        private async void Form1_Load(object sender, EventArgs e)
        {
            label1.Text = "در حال دریافت و ذخیره اطلاعات IP...";
            label1.ForeColor = Color.Orange;
            label1.Font = new Font("Tahoma", 10F, FontStyle.Regular);

            try
            {
                // 1. دریافت IP محلی واقعی
                string localIP = GetRealLocalIP();

                // 2. دریافت اطلاعات عمومی از ipwho.is
                using var client = new HttpClient();
                client.Timeout = TimeSpan.FromSeconds(15);

                var response = await client.GetAsync("https://ipwho.is/");
                response.EnsureSuccessStatusCode();
                string jsonData = await response.Content.ReadAsStringAsync();

                // دیسریالایز برای نمایش
                var geoData = JsonSerializer.Deserialize<IPGeoModel>(jsonData);

                // 3. ارسال به API محلی + دریافت نتیجه
                string savedResult = await SendToLocalAPI(jsonData, localIP);

                // 4. نمایش نهایی (هم اطلاعات + نتیجه ذخیره)
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("اطلاعات موقعیت IP شما:");
                sb.AppendLine("════════════════════════");
                sb.AppendLine($"IP محلی: {localIP}");
                sb.AppendLine($"IP عمومی: {geoData!.ip}");
                sb.AppendLine($"موقعیت: {geoData.city}, {geoData.region}");
                sb.AppendLine($"کشور: {geoData.country} {geoData.flag?.emoji}");
                sb.AppendLine($"ISP: {geoData.connection?.isp}");
                sb.AppendLine($"زمان: {geoData.timezone?.current_time}");
                sb.AppendLine($"مختصات: {geoData.latitude:F4}, {geoData.longitude:F4}");
                sb.AppendLine();
                sb.AppendLine("ذخیره در سرور:");
                sb.AppendLine("════════════════════════");
                sb.AppendLine(savedResult); // نتیجه JSON از API

                label1.Text = sb.ToString();
                label1.ForeColor = Color.DarkGreen;
                label1.Font = new Font("Consolas", 9F, FontStyle.Regular);
                label1.TextAlign = ContentAlignment.TopLeft;
            }
            catch (Exception ex)
            {
                label1.Text = $"خطا:\n{ex.Message}";
                label1.ForeColor = Color.Red;
            }
        }

        // متد ارسال به API و برگرداندن نتیجه JSON
        private async Task<string> SendToLocalAPI(string jsonData, string localIP)
        {
            try
            {
                string localApiUrl = "http://localhost:92/api/IPGeoData/IPGeoDataInsert";

                using var httpClient = new HttpClient();
                using var formContent = new MultipartFormDataContent();

                formContent.Add(new StringContent(jsonData, Encoding.UTF8, "application/json"), "JsonData");
                formContent.Add(new StringContent(localIP), "Local_IP");

                var postResponse = await httpClient.PostAsync(localApiUrl, formContent);

                string result = await postResponse.Content.ReadAsStringAsync();

                if (postResponse.IsSuccessStatusCode)
                {
                    // فرمت زیبا برای نمایش
                    var jsonDoc = JsonDocument.Parse(result);
                    return JsonSerializer.Serialize(jsonDoc, new JsonSerializerOptions { WriteIndented = true });
                }
                else
                {
                    return $"خطا {postResponse.StatusCode}: {result}";
                }
            }
            catch (Exception ex)
            {
                return $"خطای ارسال: {ex.Message}";
            }
        }

        // مدل‌ها
        private class IPGeoModel
        {
            public string ip { get; set; } = "";
            public string city { get; set; } = "";
            public string region { get; set; } = "";
            public string country { get; set; } = "";
            public FlagInfo flag { get; set; } = new();
            public ConnectionInfo connection { get; set; } = new();
            public TimezoneInfo timezone { get; set; } = new();
            public double latitude { get; set; }
            public double longitude { get; set; }
        }

        private class FlagInfo { public string emoji { get; set; } = ""; }
        private class ConnectionInfo { public string isp { get; set; } = ""; }
        private class TimezoneInfo { public string current_time { get; set; } = ""; }

        // تابع IP محلی (همون قبلی)
        private string GetRealLocalIP()
        {
            try
            {
                var ip = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(ni => ni.OperationalStatus == OperationalStatus.Up &&
                                 ni.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                                 ni.NetworkInterfaceType != NetworkInterfaceType.Tunnel &&
                                 !ni.Name.Contains("vEthernet", StringComparison.OrdinalIgnoreCase) &&
                                 !ni.Name.Contains("WSL", StringComparison.OrdinalIgnoreCase) &&
                                 !ni.Name.Contains("Docker", StringComparison.OrdinalIgnoreCase) &&
                                 !ni.Name.Contains("VirtualBox", StringComparison.OrdinalIgnoreCase) &&
                                 !ni.Name.Contains("VMware", StringComparison.OrdinalIgnoreCase))
                    .SelectMany(ni => ni.GetIPProperties().UnicastAddresses)
                    .FirstOrDefault(ipInfo =>
                    {
                        var ip = ipInfo.Address;
                        if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
                        if (IPAddress.IsLoopback(ip)) return false;
                        var bytes = ip.GetAddressBytes();
                        if (bytes[0] == 10) return true;
                        if (bytes[0] == 192 && bytes[1] == 168) return true;
                        if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) return true;
                        return false;
                    })?
                    .Address.ToString();

                if (!string.IsNullOrEmpty(ip)) return ip;

                using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                socket.Connect("8.8.8.8", 53);
                if (socket.LocalEndPoint is IPEndPoint ep)
                {
                    var fallbackIP = ep.Address.ToString();
                    var fb = fallbackIP.Split('.');
                    if (fb.Length == 4)
                    {
                        if (fb[0] == "10") return fallbackIP;
                        if (fb[0] == "192" && fb[1] == "168") return fallbackIP;
                        if (fb[0] == "172" && int.TryParse(fb[1], out int b1) && b1 >= 16 && b1 <= 31) return fallbackIP;
                    }
                }
            }
            catch { }
            return "unknown";
        }
    }
}