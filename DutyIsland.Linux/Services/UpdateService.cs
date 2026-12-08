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
    public const string CurrentVersion = "1.0.6";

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
                    var hash = Convert.ToHexString(await sha.ComputeHashAsync(fs));
                    if (!string.Equals(hash, info.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("更新包校验失败，文件可能已损坏");
                }
                await Task.Delay(220);

                progress?.Report(new UpdateProgress(UpdateStage.Extracting, 85));
                await Task.Delay(220);
                var filesDir = Path.Combine(root, "files");
                if (Directory.Exists(filesDir)) Directory.Delete(filesDir, true);
                ZipFile.ExtractToDirectory(zipPath, filesDir, true);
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
        var root = Path.Combine(Path.GetTempPath(), "DutyIslandUpdate");
        var sh = Path.Combine(root, "apply.sh");

        // 路径通过参数传入脚本，避免写死中文路径导致编码问题。
        // 等旧进程退出后再用 cp -a 覆盖文件，最后重新启动。
        var lines = new[]
        {
            "#!/bin/sh",
            "SRC=\"$1\"",
            "DST=\"$2\"",
            "EXE=\"$3\"",
            "rm -f \"$DST/.update_failed\"",
            "# 等待旧进程退出（最多约 6 秒）",
            "i=0",
            "while pgrep -f 'DutyIsland' >/dev/null 2>&1 && [ $i -lt 30 ]; do",
            "  sleep 0.2",
            "  i=$((i+1))",
            "done",
            "OK=0",
            "ROUND=0",
            "while [ $ROUND -lt 3 ]; do",
            "  cp -a \"$SRC\"/. \"$DST\"/ 2>/dev/null",
            "  if [ -f \"$SRC/.update_marker\" ] && [ -f \"$DST/.update_marker\" ]; then OK=1; break; fi",
            "  ROUND=$((ROUND+1))",
            "  sleep 1",
            "done",
            "if [ $OK -eq 1 ]; then",
            "  chmod +x \"$DST/DutyIsland\" 2>/dev/null",
            "  nohup \"$EXE\" >/dev/null 2>&1 &",
            "  exit 0",
            "fi",
            "echo update-failed > \"$DST/.update_failed\"",
            "nohup \"$EXE\" >/dev/null 2>&1 &",
            "exit 1"
        };
        File.WriteAllLines(sh, lines, new UTF8Encoding(false));
        try { File.SetUnixFileMode(sh, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
        catch { /* Windows 上编译/调试时忽略 */ }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "/bin/sh",
                Arguments = $"\"{sh}\" \"{filesDir}\" \"{appDir}\" \"{Path.Combine(appDir, "DutyIsland")}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }
        catch
        {
            // 极端情况下脚本启动失败：直接重启当前程序，避免用户桌面没有图标
            Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(appDir, "DutyIsland"),
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }
    }
}
