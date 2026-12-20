using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DutyIsland.Models;

namespace DutyIsland.Services;

/// <summary>
/// 云同步服务：账号登录 + 配置双向同步。
/// 谁最后修改谁生效（last-write-wins），以服务端 rev 判定新旧。
/// </summary>
public class SyncService
{
    private const string BaseUrl = "https://zrht.xauven.top/api/sync";
    private const string AuthFileName = "sync_auth.json";
    private const string FingerprintFileName = "sync_fingerprint.txt";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly ConfigService _config;
    private readonly string _authPath;
    private readonly string _fingerprintPath;
    private readonly HttpClient _http;

    private string _token = string.Empty;
    private string _username = string.Empty;
    private int _lastRev;
    private bool _syncing;
    private readonly object _syncLock = new();

    public string Username => _username;
    public bool IsLoggedIn => !string.IsNullOrEmpty(_token);
    public int LastRev => _lastRev;
    public string Status { get; private set; } = "未登录";
    public string LastError { get; private set; } = string.Empty;

    /// <summary>同步状态变化时触发（用于刷新设置页 UI）</summary>
    public event Action? StateChanged;

    public SyncService(ConfigService config)
    {
        _config = config;
        var dir = Path.GetDirectoryName(config.ConfigPath)!;
        _authPath = Path.Combine(dir, AuthFileName);
        _fingerprintPath = Path.Combine(dir, FingerprintFileName);
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        LoadAuth();
    }

    #region 本地凭据

    private void LoadAuth()
    {
        try
        {
            if (!File.Exists(_authPath)) return;
            var json = JsonSerializer.Deserialize<AuthData>(File.ReadAllText(_authPath), JsonOpts);
            if (json == null) return;
            _token = json.Token ?? string.Empty;
            _username = json.Username ?? string.Empty;
            _lastRev = json.LastRev;
        }
        catch { _token = string.Empty; _username = string.Empty; _lastRev = 0; }
    }

    private void SaveAuth()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_authPath)!);
            var data = new AuthData { Token = _token, Username = _username, LastRev = _lastRev };
            File.WriteAllText(_authPath, JsonSerializer.Serialize(data, JsonOpts));
        }
        catch { }
    }

    private void ClearAuth()
    {
        _token = string.Empty; _username = string.Empty; _lastRev = 0;
        try { if (File.Exists(_authPath)) File.Delete(_authPath); } catch { }
        try { if (File.Exists(_fingerprintPath)) File.Delete(_fingerprintPath); } catch { }
    }

    #endregion

    #region 指纹：判断本地配置是否相对上次同步发生变化

    private static string Fingerprint(DutyConfig c)
    {
        var json = JsonSerializer.Serialize(c);
        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(json));
        var sb = new StringBuilder();
        foreach (var b in hash) sb.Append(b.ToString("X2"));
        return sb.ToString();
    }

    private string LoadFingerprint()
    {
        try { return File.Exists(_fingerprintPath) ? File.ReadAllText(_fingerprintPath).Trim() : string.Empty; }
        catch { return string.Empty; }
    }

    private void SaveFingerprint(string fp)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_fingerprintPath)!);
            File.WriteAllText(_fingerprintPath, fp);
        }
        catch { }
    }

    #endregion

    #region HTTP

    private async Task<JsonDocument?> PostJson(string path, object body, string? token = null)
    {
        try
        {
            var json = JsonSerializer.Serialize(body, JsonOpts);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var req = new HttpRequestMessage(HttpMethod.Post, BaseUrl + path) { Content = content };
            if (!string.IsNullOrEmpty(token)) req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
            using var resp = await _http.SendAsync(req);
            var text = await resp.Content.ReadAsStringAsync();
            return JsonDocument.Parse(text);
        }
        catch (Exception ex)
        {
            LastError = "网络错误：" + ex.Message;
            return null;
        }
    }

    private async Task<JsonDocument?> GetJson(string path, string? token = null)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, BaseUrl + path);
            if (!string.IsNullOrEmpty(token)) req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
            using var resp = await _http.SendAsync(req);
            var text = await resp.Content.ReadAsStringAsync();
            return JsonDocument.Parse(text);
        }
        catch (Exception ex)
        {
            LastError = "网络错误：" + ex.Message;
            return null;
        }
    }

    private static bool Ok(JsonDocument? doc) =>
        doc != null && doc.RootElement.ValueKind == JsonValueKind.Object &&
        doc.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean();

    private static string Err(JsonDocument? doc)
    {
        if (doc == null) return "无法连接服务器";
        if (doc.RootElement.TryGetProperty("error", out var e)) return e.GetString() ?? "未知错误";
        return "操作失败";
    }

    #endregion

    #region 账号

    /// <summary>注册并返回结果消息（成功时自动登录）</summary>
    public async Task<(bool ok, string msg)> RegisterAsync(string username, string password)
    {
        var doc = await PostJson("/register", new { username, password });
        if (!Ok(doc)) return (false, Err(doc));
        var token = doc!.RootElement.GetProperty("token").GetString() ?? string.Empty;
        var name = doc.RootElement.GetProperty("username").GetString() ?? username;
        _token = token; _username = name; _lastRev = 0;
        SaveAuth();
        // 注册后把本机当前配置作为初始版本上传
        var fp = Fingerprint(_config.Config);
        await PushAsync(force: true);
        SaveFingerprint(fp);
        Status = "已连接"; StateChanged?.Invoke();
        return (true, "注册成功，已连接云端");
    }

    public async Task<(bool ok, string msg)> LoginAsync(string username, string password)
    {
        var doc = await PostJson("/login", new { username, password });
        if (!Ok(doc)) return (false, Err(doc));
        var token = doc!.RootElement.GetProperty("token").GetString() ?? string.Empty;
        var name = doc.RootElement.GetProperty("username").GetString() ?? username;
        _token = token; _username = name; _lastRev = 0;
        SaveAuth();
        // 登录先拉取云端配置覆盖本机
        var pull = await PullAsync();
        if (pull.ok)
        {
            Status = "已连接"; StateChanged?.Invoke();
            return (true, "登录成功，已同步云端数据");
        }
        Status = "已登录（同步失败）"; StateChanged?.Invoke();
        return (true, "登录成功，但拉取失败：" + pull.msg);
    }

    public void Logout()
    {
        ClearAuth();
        Status = "未登录"; LastError = string.Empty;
        StateChanged?.Invoke();
    }

    #endregion

    #region 同步

    /// <summary>上传本机配置到云端。force=true 时忽略指纹判断。</summary>
    public async Task<(bool ok, string msg)> PushAsync(bool force = false)
    {
        if (!IsLoggedIn) return (false, "请先登录");
        var fp = Fingerprint(_config.Config);
        if (!force && fp == LoadFingerprint()) return (true, "无本地改动");

        lock (_syncLock) { if (_syncing) return (true, "同步进行中"); _syncing = true; }
        try
        {
            var doc = await PostJson("/config", new { config = _config.Config }, _token);
            if (!Ok(doc)) { LastError = Err(doc); return (false, LastError); }
            _lastRev = doc!.RootElement.GetProperty("rev").GetInt32();
            SaveAuth();
            SaveFingerprint(fp);
            Status = "已同步 · " + DateTime.Now.ToString("HH:mm:ss");
            LastError = string.Empty;
            StateChanged?.Invoke();
            return (true, "已上传到云端");
        }
        finally { lock (_syncLock) { _syncing = false; } }
    }

    /// <summary>从云端拉取配置并应用到本机</summary>
    public async Task<(bool ok, string msg)> PullAsync()
    {
        if (!IsLoggedIn) return (false, "请先登录");
        lock (_syncLock) { if (_syncing) return (true, "同步进行中"); _syncing = true; }
        try
        {
            var doc = await GetJson("/config", _token);
            if (!Ok(doc)) { LastError = Err(doc); return (false, LastError); }
            var root = doc!.RootElement;
            var rev = root.GetProperty("rev").GetInt32();
            var cfgEl = root.GetProperty("config");
            var remote = JsonSerializer.Deserialize<DutyConfig>(cfgEl.GetRawText(), JsonOpts);

            if (rev > _lastRev && remote != null)
            {
                _config.ApplyRemote(remote);       // 静默写盘，不触发 ConfigChanged
                SaveFingerprint(Fingerprint(remote));
                _lastRev = rev;
                SaveAuth();
                LastError = string.Empty;
                Status = "已同步 · " + DateTime.Now.ToString("HH:mm:ss");
                StateChanged?.Invoke();
                // 通知界面刷新（灵动岛、详情窗口等订阅 ConfigChanged）
                _config.NotifyConfigChanged();
                return (true, "已拉取云端最新数据");
            }

            // 云端为空但 rev=0：把本机配置推上去作为初始版本
            if (rev == 0 && _lastRev == 0)
            {
                var fpNow = Fingerprint(_config.Config);
                if (LoadFingerprint() != fpNow)
                {
                    lock (_syncLock) { _syncing = false; }
                    return await PushAsync(force: true);
                }
            }

            Status = "已是最新 · " + DateTime.Now.ToString("HH:mm:ss");
            StateChanged?.Invoke();
            return (true, "已是最新");
        }
        finally { lock (_syncLock) { _syncing = false; } }
    }

    /// <summary>一次轮询：本地有改动则上传，否则检查云端更新</summary>
    public async Task PollOnceAsync()
    {
        if (!IsLoggedIn) return;
        var fp = Fingerprint(_config.Config);
        if (fp != LoadFingerprint())
            await PushAsync();
        else
            await PullAsync();
    }

    /// <summary>手动立即同步：先上传本地改动，再拉取云端</summary>
    public async Task<(bool ok, string msg)> SyncNowAsync()
    {
        if (!IsLoggedIn) return (false, "请先登录");
        var up = await PushAsync();
        if (!up.ok) return up;
        var down = await PullAsync();
        return down;
    }

    #endregion

    private class AuthData
    {
        public string Token { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public int LastRev { get; set; }
    }
}
