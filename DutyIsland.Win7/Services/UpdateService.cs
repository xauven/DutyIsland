using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace DutyIsland.Services;

/// <summary>更新阶段</summary>
public enum UpdateStage
{
    Preparing,    // 准备中
    Downloading,  // 下载中
    Verifying,    // 校验中
    Extracting,   // 解压中
    Installing,   // 安装中
    Done          // 完成
}

/// <summary>细粒度更新进度</summary>
public class UpdateProgress
{
    public UpdateStage Stage { get; }
    /// <summary>0~100</summary>
    public double Percent { get; }
    public long BytesRead { get; }
    public long TotalBytes { get; }

    public UpdateProgress(UpdateStage stage, double percent, long bytesRead = 0, long totalBytes = 0)
    {
        Stage = stage;
        Percent = Math.Max(0, Math.Min(100, percent));
        BytesRead = bytesRead;
        TotalBytes = totalBytes;
    }
}

public class UpdateInfo
{
    [JsonPropertyName("has_update")]   public bool   HasUpdate    { get; set; }
    [JsonPropertyName("latest")]       public string Latest       { get; set; } = string.Empty;
    [JsonPropertyName("title")]        public string Title        { get; set; } = string.Empty;
    [JsonPropertyName("changelog")]    public string Changelog    { get; set; } = string.Empty;
    [JsonPropertyName("download_url")] public string DownloadUrl  { get; set; } = string.Empty;
    [JsonPropertyName("size")]         public long   Size         { get; set; }
    [JsonPropertyName("sha256")]       public string Sha256       { get; set; } = string.Empty;
    [JsonPropertyName("force")]        public bool   Force        { get; set; }
    [JsonPropertyName("published_at")] public string PublishedAt  { get; set; } = string.Empty;
}

/// <summary>软件在线更新：检查、下载、校验、替换并重启</summary>
public class UpdateService
{
    public const string CurrentVersion = "1.0.7";

    // https 优先，证书或网络异常时自动降级到 http
    private static readonly string[] Hosts =
    {
        "https://zrht.xauven.top",
        "http://zrht.xauven.top"
    };

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public static async Task<UpdateInfo?> CheckAsync()
    {
#if WIN7
        // Win7 版 .NET Framework 4.8 不参与在线更新（服务器包是 net8 构建）
        await Task.CompletedTask;
        return null;
#else
        foreach (var host in Hosts)
        {
            try
            {
                var url = $"{host}/api/check?v={Uri.EscapeDataString(CurrentVersion)}";
                using var resp = await Http.GetAsync(url);
                if (!resp.IsSuccessStatusCode) continue;
                var json = await resp.Content.ReadAsStringAsync();
                var info = JsonSerializer.Deserialize<UpdateInfo>(json, JsonOpts);
                if (info == null) continue;

                // 把下载地址对齐到本次实际连通的协议/主机。
                // 否则 https 检查失败降级到 http 后，下载仍会去撞不可用的 https。
                info.DownloadUrl = NormalizeDownloadUrl(info.DownloadUrl, host);
                return info;
            }
            catch { /* 换下一个地址重试 */ }
        }
        return null;
#endif
    }

    private static string NormalizeDownloadUrl(string url, string activeHost)
    {
        if (string.IsNullOrWhiteSpace(url)) return url;
        if (url.StartsWith("/")) return activeHost + url;
        try
        {
            var u = new Uri(url);
            var h = new Uri(activeHost);
            if (!string.Equals(u.Scheme, h.Scheme, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(u.Host, h.Host, StringComparison.OrdinalIgnoreCase))
            {
                var port = h.IsDefaultPort ? "" : ":" + h.Port;
                return $"{h.Scheme}://{h.Host}{port}{u.PathAndQuery}";
            }
        }
        catch { /* 地址异常时原样返回，由下载阶段报错 */ }
        return url;
    }

    /// <summary>下载更新包、校验 SHA256、解压；网络抖动时自动重试 3 次</summary>
    public static async Task<string> DownloadAsync(UpdateInfo info, IProgress<UpdateProgress>? progress = null)
    {
        // 用唯一子目录，避免旧进程锁住 update.zip 导致删除失败
        var root = Path.Combine(Path.GetTempPath(), "DutyIslandUpdate", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var zipPath = Path.Combine(root, "update.zip");

        // 进度分段：下载 0~70%，校验 70~85%，解压 85~100%
        progress?.Report(new UpdateProgress(UpdateStage.Preparing, 0));
        await Task.Delay(180);

        Exception? lastError = null;
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                progress?.Report(new UpdateProgress(UpdateStage.Downloading, 0));
                if (File.Exists(zipPath)) File.Delete(zipPath);

                using (var resp = await Http.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead))
                {
                    resp.EnsureSuccessStatusCode();
                    var total = resp.Content.Headers.ContentLength ?? info.Size;
                    using var src = await resp.Content.ReadAsStreamAsync();
                    using var dst = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None, 8192, true);
                    var buffer = new byte[8192];
                    long read = 0;
                    int n;
                    while ((n = await src.ReadAsync(buffer, 0, buffer.Length)) > 0)
                    {
                        await dst.WriteAsync(buffer, 0, n);
                        read += n;
                        var pct = total > 0 ? (double)read / total * 70.0 : 35.0;
                        progress?.Report(new UpdateProgress(UpdateStage.Downloading, pct, read, total));
                    }
                }

                if (new FileInfo(zipPath).Length == 0)
                    throw new InvalidOperationException("更新包为空，服务器未返回数据");
                progress?.Report(new UpdateProgress(UpdateStage.Downloading, 70, info.Size, info.Size));
                await Task.Delay(220);

                if (!string.IsNullOrWhiteSpace(info.Sha256))
                {
                    progress?.Report(new UpdateProgress(UpdateStage.Verifying, 72));
                    using var sha = SHA256.Create();
                    using var fs = File.OpenRead(zipPath);
                    var hash = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", ""); // net48 兼容
                    if (!string.Equals(hash, info.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("更新包校验失败，文件可能已损坏");
                }
                await Task.Delay(220);

                progress?.Report(new UpdateProgress(UpdateStage.Extracting, 85));
                await Task.Delay(220);
                var filesDir = Path.Combine(root, "files");
                if (Directory.Exists(filesDir)) Directory.Delete(filesDir, true);
                ZipFile.ExtractToDirectory(zipPath, filesDir); // net48 无 overwrite 重载，目录已新建
                await Task.Delay(220);

                File.WriteAllText(Path.Combine(filesDir, ".update_marker"), "ok");
                progress?.Report(new UpdateProgress(UpdateStage.Installing, 100));
                await Task.Delay(280);
                return filesDir;
            }
            catch (Exception ex)
            {
                lastError = ex;
                if (attempt < 3) await Task.Delay(TimeSpan.FromSeconds(attempt));
            }
        }

        throw new InvalidOperationException(
            $"更新包下载失败（已重试 3 次）：{lastError?.Message}", lastError);
    }

    /// <summary>启动外部更新脚本；调用方随后应立即退出程序</summary>
    public static void Apply(string filesDir)
    {
        var appDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        var exe = Path.Combine(appDir, "DutyIsland.exe");
        var root = Path.Combine(Path.GetTempPath(), "DutyIslandUpdate");
        var bat = Path.Combine(root, "apply.bat");

        // 路径通过命令行参数传入（不写进 bat 内容），因此中文路径也不会乱码。
        // 关键改进：强制结束旧进程释放 dll 锁；用 robocopy 带重试；逐文件校验大小。
        var lines = new[]
        {
            "@echo off",
            "set \"SRC=%~1\"",
            "set \"DST=%~2\"",
            "set \"EXE=%~3\"",
            "taskkill /F /IM DutyIsland.exe >nul 2>&1",
            "timeout /t 1 /nobreak >nul",
            "set /a ROUND=0",
            ":doreplace",
            "del \"%DST%\\.update_failed\" >nul 2>&1",
            "robocopy \"%SRC%\" \"%DST%\" /E /R:3 /W:1 /NFL /NDL /NJH /NJS /NP >nul 2>&1",
            "set \"OK=1\"",
            "for %%F in (DutyIsland.exe DutyIsland.dll DutyIsland.deps.json DutyIsland.runtimeconfig.json) do (",
            "  if exist \"%SRC%\\%%F\" (",
            "    if not exist \"%DST%\\%%F\" set \"OK=0\"",
            "    for %%A in (\"%SRC%\\%%F\") do for %%B in (\"%DST%\\%%F\") do if not %%~zA==%%~zB set \"OK=0\"",
            "  )",
            ")",
            "if \"%OK%\"==\"1\" goto success",
            "taskkill /F /IM DutyIsland.exe >nul 2>&1",
            "set /a ROUND+=1",
            "if %ROUND% LSS 3 goto doreplace",
            ":fail",
            "echo update-failed > \"%DST%\\.update_failed\"",
            "start \"\" \"%EXE%\"",
            "exit /b 1",
            ":success",
            "start \"\" \"%EXE%\"",
            "exit /b 0"
        };
        File.WriteAllLines(bat, lines, Encoding.ASCII);

        Process.Start(new ProcessStartInfo
        {
            FileName = bat,
            Arguments = $"\"{filesDir}\" \"{appDir}\" \"{exe}\"",
            UseShellExecute = true,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        });
    }
}
