<?php
declare(strict_types=1);

/* DutyIsland 更新中心 —— 公共函数库 */

const DATA_DIR  = __DIR__ . '/data';
const FILES_DIR = __DIR__ . '/files';
const VERSIONS_FILE = DATA_DIR . '/versions.json';
const CONFIG_FILE   = DATA_DIR . '/config.json';
const ATTEMPTS_FILE = DATA_DIR . '/attempts.json';

function ensureDirs(): void
{
    if (!is_dir(DATA_DIR))  @mkdir(DATA_DIR, 0750, true);
    if (!is_dir(FILES_DIR)) @mkdir(FILES_DIR, 0750, true);
}

function loadJson(string $path, array $default = []): array
{
    if (!is_file($path)) return $default;
    $raw = @file_get_contents($path);
    if ($raw === false) return $default;
    $data = json_decode($raw, true);
    return is_array($data) ? $data : $default;
}

function saveJson(string $path, array $data): bool
{
    ensureDirs();
    $tmp = $path . '.tmp.' . bin2hex(random_bytes(3));
    $ok = @file_put_contents($tmp, json_encode($data, JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES | JSON_PRETTY_PRINT), LOCK_EX);
    if ($ok === false) return false;
    return @rename($tmp, $path);
}

function getVersions(): array { return loadJson(VERSIONS_FILE, []); }
function saveVersions(array $v): bool { return saveJson(VERSIONS_FILE, $v); }
function getConfig(): array { return loadJson(CONFIG_FILE, []); }

function h(string $s): string { return htmlspecialchars($s, ENT_QUOTES | ENT_SUBSTITUTE, 'UTF-8'); }

function siteUrl(string $path): string
{
    $https = (!empty($_SERVER['HTTPS']) && $_SERVER['HTTPS'] !== 'off')
        || (($_SERVER['HTTP_X_FORWARDED_PROTO'] ?? '') === 'https');
    $scheme = $https ? 'https' : 'http';
    $host = $_SERVER['HTTP_HOST'] ?? 'zrht.xauven.top';
    return $scheme . '://' . $host . $path;
}

function sessionStart(): void
{
    if (session_status() === PHP_SESSION_NONE) {
        $secure = (!empty($_SERVER['HTTPS']) && $_SERVER['HTTPS'] !== 'off');
        session_set_cookie_params([
            'httponly' => true,
            'samesite' => 'Lax',
            'secure'   => $secure,
            'path'     => '/',
        ]);
        session_start();
    }
}

function isLoggedIn(): bool
{
    sessionStart();
    return !empty($_SESSION['admin']) && $_SESSION['admin'] === true;
}

function csrfToken(): string
{
    sessionStart();
    if (empty($_SESSION['csrf'])) $_SESSION['csrf'] = bin2hex(random_bytes(16));
    return $_SESSION['csrf'];
}

function csrfCheck(?string $t): bool
{
    sessionStart();
    return is_string($t) && !empty($_SESSION['csrf']) && hash_equals($_SESSION['csrf'], $t);
}

function clientIp(): string
{
    $f = $_SERVER['HTTP_X_FORWARDED_FOR'] ?? '';
    if ($f !== '') return trim(explode(',', $f)[0]);
    return $_SERVER['REMOTE_ADDR'] ?? 'unknown';
}

function loginThrottled(): bool
{
    $all = loadJson(ATTEMPTS_FILE, []);
    $now = time();
    $ip  = clientIp();
    $cnt = 0;
    foreach ($all as $x) {
        if (($x['t'] ?? 0) > $now - 600 && ($x['ip'] ?? '') === $ip) $cnt++;
    }
    return $cnt >= 5;
}

function recordLoginFail(): void
{
    $all = loadJson(ATTEMPTS_FILE, []);
    $now = time();
    $all = array_values(array_filter($all, fn($x) => ($x['t'] ?? 0) > $now - 600));
    $all[] = ['ip' => clientIp(), 't' => $now];
    saveJson(ATTEMPTS_FILE, $all);
}

/** 比较点分版本号：a>b 返回 1，a<b 返回 -1，相等 0 */
function versionCompare(string $a, string $b): int
{
    $pa = array_map('intval', array_filter(explode('.', preg_replace('/[^0-9.]/', '', $a)), 'strlen'));
    $pb = array_map('intval', array_filter(explode('.', preg_replace('/[^0-9.]/', '', $b)), 'strlen'));
    $pa = array_values($pa); $pb = array_values($pb);
    $n = max(count($pa), count($pb));
    for ($i = 0; $i < $n; $i++) {
        $x = $pa[$i] ?? 0; $y = $pb[$i] ?? 0;
        if ($x > $y) return 1;
        if ($x < $y) return -1;
    }
    return 0;
}

function latestVersion(array $versions): ?array
{
    $enabled = array_values(array_filter($versions, fn($v) => !empty($v['enabled'])));
    if (!$enabled) return null;
    usort($enabled, fn($a, $b) => versionCompare((string)($b['version'] ?? '0'), (string)($a['version'] ?? '0')));
    return $enabled[0];
}

function jsonOut(array $data, int $code = 200): void
{
    http_response_code($code);
    header('Content-Type: application/json; charset=utf-8');
    header('Cache-Control: no-store, no-cache, must-revalidate');
    header('X-Content-Type-Options: nosniff');
    echo json_encode($data, JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES);
    exit;
}

function redirect(string $to): void
{
    header('Location: ' . $to);
    exit;
}

function humanSize(int $bytes): string
{
    if ($bytes >= 1048576) return number_format($bytes / 1048576, 1) . ' MB';
    if ($bytes >= 1024)    return number_format($bytes / 1024, 1) . ' KB';
    return $bytes . ' B';
}
