using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace DutyIsland.Services;

/// <summary>
/// 天气服务 —— 完全按 ClassIsland 的方式实现：
/// 使用小米天气公开接口 weatherapi.market.xiaomi.com（免费、无需 API Key）。
/// 流程：IP 定位获取经纬度 → geo 接口反查城市 → weather/all 获取实况。
/// </summary>
public class WeatherService
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(12)
    };

    private const string Base = "https://weatherapi.market.xiaomi.com/wtr-v3";
    private const string AppKey = "weather20151024";
    private const string Sign = "zUFJoAR2ZVrDy1vF3D07";

    private readonly string _cachePath;
    private WeatherInfo? _current;

    public WeatherInfo? Current => _current;
    public string StatusText { get; private set; } = "未获取";
    public string CityName => _current?.CityName ?? "未知";

    public event Action? WeatherChanged;

    public WeatherService()
    {
        _cachePath = Path.Combine(Paths.ConfigDir, "weather-cache.json");
    }

    /// <summary>启动时读取缓存，立即显示上次结果</summary>
    public void LoadCache()
    {
        try
        {
            if (!File.Exists(_cachePath)) return;
            var cached = JsonSerializer.Deserialize<WeatherInfo>(File.ReadAllText(_cachePath));
            if (cached != null && cached.UpdatedAt > DateTime.Now.AddDays(-2))
            {
                _current = cached;
                StatusText = $"缓存 {cached.UpdatedAt:HH:mm}";
                WeatherChanged?.Invoke();
            }
        }
        catch { /* 缓存损坏时忽略 */ }
    }

    /// <summary>
    /// 刷新天气（ClassIsland 同款流程）。
    /// 若指定城市则按名字搜索坐标；否则自动 IP 定位。
    /// </summary>
    public async Task RefreshAsync(string? city = null, bool autoLocate = true)
    {
        try
        {
            double lat, lon;
            string locationKey;
            string cityName;

            if (!string.IsNullOrWhiteSpace(city))
            {
                // 手动指定城市：搜索 → 取第一个匹配
                var cities = await SearchCitiesAsync(city).ConfigureAwait(false);
                if (cities.Count == 0)
                    throw new InvalidOperationException($"未找到城市「{city}」，可尝试只填到市级，如「南京」");
                var c = cities[0];
                lat = c.Latitude;
                lon = c.Longitude;
                locationKey = c.LocationKey;
                cityName = c.DisplayName;
            }
            else if (autoLocate)
            {
                // ClassIsland 方式：IP 定位获取经纬度
                var pos = await LocateByIpAsync().ConfigureAwait(false);
                lat = pos.Lat;
                lon = pos.Lon;

                // 用小米 geo 接口反查城市（精度逐级降级，和 ClassIsland 一致）
                var cityInfo = await ReverseGeocodeAsync(lat, lon).ConfigureAwait(false);
                lat = cityInfo.Latitude;
                lon = cityInfo.Longitude;
                locationKey = cityInfo.LocationKey;
                cityName = cityInfo.DisplayName;
            }
            else
            {
                return;
            }

            // 获取实况天气
            var url = $"{Base}/weather/all?latitude={lat.ToString(System.Globalization.CultureInfo.InvariantCulture)}" +
                      $"&longitude={lon.ToString(System.Globalization.CultureInfo.InvariantCulture)}" +
                      $"&locationKey={Uri.EscapeDataString(locationKey)}&days=1" +
                      $"&appKey={AppKey}&sign={Sign}&isGlobal=false&locale=zh_cn";

            var json = await Http.GetStringAsync(url).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var cur = doc.RootElement.GetProperty("current");

            var info = new WeatherInfo
            {
                Temperature = ParseDouble(cur.GetProperty("temperature")),
                FeelsLike = ParseDouble(cur.GetProperty("feelsLike")),
                Humidity = (int)ParseDouble(cur.GetProperty("humidity")),
                Pressure = (int)ParseDouble(cur.GetProperty("pressure")),
                WindSpeed = ParseDouble(cur.GetProperty("wind").GetProperty("speed")),
                WeatherCode = (int)ParseDouble(cur.GetProperty("weather")),
                CityName = cityName,
                PublishTime = DateTime.Now,
                UpdatedAt = DateTime.Now
            };

            _current = info;
            LastError = string.Empty;
            StatusText = $"实时 {info.UpdatedAt:HH:mm}";
            SaveCache(info);
            WeatherChanged?.Invoke();
        }
        catch (Exception ex)
        {
            // 把失败原因写进状态，设置页里能直接看到为什么没天气
            var reason = ex.Message.Length > 60 ? ex.Message[..60] + "…" : ex.Message;
            StatusText = _current != null
                ? $"离线 · 缓存 {_current.UpdatedAt:HH:mm}"
                : $"获取失败：{reason}";
            LastError = reason;
            WeatherChanged?.Invoke();
        }
    }

    /// <summary>
    /// IP 定位：按顺序尝试多个公开接口，任何一个成功即返回。
    /// 单一服务在部分内网/校园网/麒麟高安全模式下会被拦，多源能显著提高成功率。
    /// </summary>
    private async Task<(double Lat, double Lon)> LocateByIpAsync()
    {
        var errors = new List<string>();

        // 1) ip-api.com（HTTP，字段 lat/lon）
        try
        {
            var json = await Http.GetStringAsync("http://ip-api.com/json/?lang=zh-CN&fields=status,lat,lon,city").ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("lat", out var latEl) && root.TryGetProperty("lon", out var lonEl))
            {
                LastLocateCity = root.TryGetProperty("city", out var c) ? c.GetString() ?? "" : "";
                return (latEl.GetDouble(), lonEl.GetDouble());
            }
            errors.Add("ip-api: 无经纬度");
        }
        catch (Exception ex) { errors.Add($"ip-api: {ex.GetType().Name}"); }

        // 2) ipwho.is（HTTPS，字段 latitude/longitude）
        try
        {
            var json = await Http.GetStringAsync("https://ipwho.is/?lang=zh-CN").ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.True &&
                root.TryGetProperty("latitude", out var latEl) && root.TryGetProperty("longitude", out var lonEl))
            {
                LastLocateCity = root.TryGetProperty("city", out var c) ? c.GetString() ?? "" : "";
                return (latEl.GetDouble(), lonEl.GetDouble());
            }
            errors.Add("ipwho: 无效响应");
        }
        catch (Exception ex) { errors.Add($"ipwho: {ex.GetType().Name}"); }

        // 3) ipinfo.io（HTTPS，loc 为 "lat,lon"）
        try
        {
            var json = await Http.GetStringAsync("https://ipinfo.io/json").ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("loc", out var locEl))
            {
                var parts = (locEl.GetString() ?? "").Split(',');
                if (parts.Length == 2 &&
                    double.TryParse(parts[0], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var la) &&
                    double.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var lo))
                {
                    LastLocateCity = root.TryGetProperty("city", out var c) ? c.GetString() ?? "" : "";
                    return (la, lo);
                }
            }
            errors.Add("ipinfo: 无 loc");
        }
        catch (Exception ex) { errors.Add($"ipinfo: {ex.GetType().Name}"); }

        throw new InvalidOperationException("自动定位失败（" + string.Join(" / ", errors) + "）");
    }

    /// <summary>自动定位得到的城市名（供状态提示）</summary>
    public string LastLocateCity { get; private set; } = string.Empty;

    /// <summary>最近一次失败原因（成功时清空）</summary>
    public string LastError { get; private set; } = string.Empty;

    /// <summary>经纬度反查城市（ClassIsland 同款：精度逐级降级）</summary>
    private static async Task<CityInfo> ReverseGeocodeAsync(double lat, double lon)
    {
        var precisions = new[] { 4, 3, 2, 1, 0 };
        foreach (var precision in precisions)
        {
            var factor = Math.Pow(10, precision);
            var candidates = precision == 0
                ? new[] { (Math.Round(lon, 0), Math.Round(lat, 0)) }
                : new[]
                {
                    (Math.Round(lon, precision), Math.Round(lat, precision)),
                    (Math.Truncate(lon * factor) / factor, Math.Truncate(lat * factor) / factor)
                };

            foreach (var (cLon, cLat) in candidates)
            {
                try
                {
                    var url = $"{Base}/location/city/geo?longitude={cLon.ToString(System.Globalization.CultureInfo.InvariantCulture)}" +
                              $"&latitude={cLat.ToString(System.Globalization.CultureInfo.InvariantCulture)}&locale=zh_cn";
                    var json = await Http.GetStringAsync(url).ConfigureAwait(false);
                    using var doc = JsonDocument.Parse(json);
                    foreach (var item in doc.RootElement.EnumerateArray())
                    {
                        if (!item.TryGetProperty("locationKey", out var keyEl)) continue;
                        var key = keyEl.GetString();
                        if (string.IsNullOrWhiteSpace(key)) continue;
                        if (item.TryGetProperty("status", out var st) && st.GetInt32() != 0) continue;

                        return new CityInfo
                        {
                            LocationKey = key!,
                            Name = GetString(item, "name"),
                            Affiliation = GetString(item, "affiliation"),
                            Latitude = ParseLatLonString(item, "latitude", cLat),
                            Longitude = ParseLatLonString(item, "longitude", cLon)
                        };
                    }
                }
                catch { /* 尝试下一级精度 */ }
            }
        }
        throw new InvalidOperationException("无法通过经纬度获取城市信息");
    }

    /// <summary>按城市名搜索（ClassIsland 同款接口）</summary>
    public static async Task<List<CityInfo>> SearchCitiesAsync(string name)
    {
        var url = string.IsNullOrWhiteSpace(name)
            ? $"{Base}/location/city/hots?locale=zh_cn"
            : $"{Base}/location/city/search?name={Uri.EscapeDataString(name)}&locale=zh_cn";

        var json = await Http.GetStringAsync(url).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        var result = new List<CityInfo>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            result.Add(new CityInfo
            {
                LocationKey = GetString(item, "locationKey"),
                Name = GetString(item, "name"),
                Affiliation = GetString(item, "affiliation"),
                Latitude = ParseLatLonString(item, "latitude", 0),
                Longitude = ParseLatLonString(item, "longitude", 0)
            });
        }
        return result;
    }

    private static string GetString(JsonElement obj, string name)
        => obj.TryGetProperty(name, out var el) ? el.GetString() ?? string.Empty : string.Empty;

    private static double ParseLatLonString(JsonElement obj, string name, double fallback)
    {
        if (!obj.TryGetProperty(name, out var el)) return fallback;
        if (el.ValueKind == JsonValueKind.Number) return el.GetDouble();
        return double.TryParse(el.GetString(), System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;
    }

    private static double ParseDouble(JsonElement el)
    {
        if (el.ValueKind == JsonValueKind.Number) return el.GetDouble();
        if (el.ValueKind == JsonValueKind.String)
            return double.TryParse(el.GetString(), System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;
        // 若传进来的是 {"unit":"℃","value":"3"} 这样的对象，取 value
        if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty("value", out var inner))
            return ParseDouble(inner);
        return 0;
    }

    private void SaveCache(WeatherInfo info)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_cachePath)!);
            File.WriteAllText(_cachePath, JsonSerializer.Serialize(info));
        }
        catch { /* 缓存写入失败不影响显示 */ }
    }

    // ===== 小米天气码表（ClassIsland 官方 xiaomi_weather_status.json）=====
    private static readonly Dictionary<int, string> WeatherNames = new()
    {
        [0] = "晴", [1] = "多云", [2] = "阴", [3] = "阵雨", [4] = "雷阵雨",
        [5] = "雷阵雨并伴有冰雹", [6] = "雨夹雪", [7] = "小雨", [8] = "中雨",
        [9] = "大雨", [10] = "暴雨", [11] = "大暴雨", [12] = "特大暴雨",
        [13] = "阵雪", [14] = "小雪", [15] = "中雪", [16] = "大雪", [17] = "暴雪",
        [18] = "雾", [19] = "冻雨", [20] = "沙尘暴", [21] = "小雨-中雨",
        [22] = "中雨-大雨", [23] = "大雨-暴雨", [24] = "暴雨-大暴雨",
        [25] = "大暴雨-特大暴雨", [26] = "小雪-中雪", [27] = "中雪-大雪",
        [28] = "大雪-暴雪", [29] = "浮尘", [30] = "扬沙", [31] = "强沙尘暴",
        [32] = "飑", [33] = "龙卷风", [34] = "弱高吹雪", [35] = "轻雾",
        [53] = "霾", [301] = "雨", [302] = "雪", [99] = "未知"
    };

    public static string GetWeatherDescription(int code)
        => WeatherNames.TryGetValue(code, out var name) ? name : "未知";

    public static string GetWeatherIcon(int code) => code switch
    {
        0 => "☀️",
        1 => "⛅",
        2 => "☁️",
        3 or 21 or 22 or 23 or 24 or 25 or 301 => "🌦️",
        4 or 5 => "⛈️",
        6 or 13 or 14 or 15 or 16 or 17 or 26 or 27 or 28 or 302 => "🌨️",
        7 or 8 or 9 or 10 or 11 or 12 or 19 => "🌧️",
        18 or 35 => "🌫️",
        20 or 29 or 30 or 31 or 32 or 33 => "🌪️",
        34 => "❄️",
        53 => "😷",
        _ => "🌡️"
    };
}

/// <summary>天气实况（字段对应小米 weather/all 的 current 节点）</summary>
public class WeatherInfo
{
    public double Temperature { get; set; }
    public double FeelsLike { get; set; }
    public int WeatherCode { get; set; }
    public int Humidity { get; set; }
    public int Pressure { get; set; }
    public double WindSpeed { get; set; }
    public string CityName { get; set; } = string.Empty;
    public DateTime PublishTime { get; set; }
    public DateTime UpdatedAt { get; set; }

    [JsonIgnore]
    public string Icon => WeatherService.GetWeatherIcon(WeatherCode);

    [JsonIgnore]
    public string Description => WeatherService.GetWeatherDescription(WeatherCode);

    [JsonIgnore]
    public string DisplayText => $"{Icon} {Temperature:0}°C {Description}";

    [JsonIgnore]
    public string DetailText => $"{Icon} {Description} · {Temperature:0}°C · 湿度{Humidity}% · 风{WindSpeed:0}km/h";
}

/// <summary>城市信息（对应小米 geo/search 接口）</summary>
public class CityInfo
{
    public string LocationKey { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Affiliation { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }

    [JsonIgnore]
    public string DisplayName => string.IsNullOrWhiteSpace(Affiliation) ? Name : $"{Name} ({Affiliation})";
}
