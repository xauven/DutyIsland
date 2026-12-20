<?php
declare(strict_types=1);
/* DutyIsland 云同步 API —— 账号 + 云端配置（与 lib.php 同一套 JSON 存储风格） */

const SYNC_DIR     = DATA_DIR . '/sync';
const USERS_FILE   = SYNC_DIR . '/users.json';
const CONFIGS_DIR  = SYNC_DIR . '/configs';

function syncEnsureDirs(): void
{
    if (!is_dir(SYNC_DIR))    @mkdir(SYNC_DIR, 0750, true);
    if (!is_dir(CONFIGS_DIR)) @mkdir(CONFIGS_DIR, 0750, true);
}

/** 跨域：仅放行自有域名，带 token 时不能回显 * */
function syncCors(): void
{
    $origin = $_SERVER['HTTP_ORIGIN'] ?? '';
    $allowHosts = ['zr.xauven.top', 'zrht.xauven.top', 'localhost', '127.0.0.1'];
    $host = $origin !== '' ? (string)(parse_url($origin, PHP_URL_HOST) ?? '') : '';
    if ($origin !== '' && in_array(strtolower($host), $allowHosts, true)) {
        header('Access-Control-Allow-Origin: ' . $origin);
        header('Vary: Origin');
        header('Access-Control-Allow-Credentials: true');
    }
    header('Access-Control-Allow-Headers: Content-Type, Authorization, X-Sync-Token');
    header('Access-Control-Allow-Methods: GET, POST, OPTIONS');
    header('Access-Control-Max-Age: 86400');
    if (($_SERVER['REQUEST_METHOD'] ?? '') === 'OPTIONS') {
        http_response_code(204);
        exit;
    }
}

function syncUsers(): array { syncEnsureDirs(); return loadJson(USERS_FILE, []); }
function syncSaveUsers(array $u): bool { syncEnsureDirs(); return saveJson(USERS_FILE, $u); }

/** 把请求里的 token 取出来：优先 Authorization: Bearer，其次 X-Sync-Token / query */
function syncToken(): string
{
    $h = $_SERVER['HTTP_AUTHORIZATION'] ?? '';
    if (preg_match('/^Bearer\s+(.+)$/i', $h, $m)) return trim($m[1]);
    $t = $_SERVER['HTTP_X_SYNC_TOKEN'] ?? ($_GET['token'] ?? '');
    return is_string($t) ? trim($t) : '';
}

/** 返回 token 对应的用户，找不到返回 null */
function syncAuthUser(): ?array
{
    $token = syncToken();
    if ($token === '') return null;
    foreach (syncUsers() as $u) {
        if (($u['token'] ?? '') !== '' && hash_equals((string)$u['token'], $token)) return $u;
    }
    return null;
}

function syncConfigPath(string $uid): string
{
    // uid 是 16 位 hex，杜绝路径穿越
    return CONFIGS_DIR . '/' . $uid . '.json';
}

/** 读取用户云端配置记录：{rev, updated_at, config} */
function syncReadConfig(string $uid): array
{
    syncEnsureDirs();
    $p = syncConfigPath($uid);
    $d = loadJson($p, []);
    return [
        'rev'        => (int)($d['rev'] ?? 0),
        'updated_at' => (string)($d['updated_at'] ?? ''),
        'config'     => is_array($d['config'] ?? null) ? $d['config'] : new stdClass(),
    ];
}

/** 写入用户云端配置：rev+1，返回新记录。last-write-wins */
function syncWriteConfig(string $uid, array $config): array
{
    syncEnsureDirs();
    $cur = syncReadConfig($uid);
    $rec = [
        'rev'        => $cur['rev'] + 1,
        'updated_at' => gmdate('Y-m-d\TH:i:s\Z'),
        'config'     => $config,
    ];
    saveJson(syncConfigPath($uid), $rec);
    return $rec;
}

function syncValidUsername(string $s): bool
{
    return (bool)preg_match('/^[A-Za-z0-9_]{3,32}$/', $s);
}

/* ================= 接口处理函数 ================= */

function apiSyncRegister(): void
{
    syncCors();
    if (loginThrottled()) jsonOut(['ok' => false, 'error' => '尝试次数过多，请 10 分钟后再试'], 429);

    $raw = file_get_contents('php://input');
    $b = json_decode($raw !== false ? $raw : '', true);
    if (!is_array($b)) jsonOut(['ok' => false, 'error' => '请求格式错误'], 400);

    $username = strtolower(trim((string)($b['username'] ?? '')));
    $password = (string)($b['password'] ?? '');

    if (!syncValidUsername($username)) jsonOut(['ok' => false, 'error' => '用户名需 3-32 位字母、数字或下划线'], 400);
    if (strlen($password) < 6 || strlen($password) > 128) jsonOut(['ok' => false, 'error' => '密码需 6-128 位'], 400);

    $users = syncUsers();
    foreach ($users as $u) {
        if (($u['username'] ?? '') === $username) jsonOut(['ok' => false, 'error' => '该用户名已注册'], 409);
    }

    $token = bin2hex(random_bytes(32));
    $users[] = [
        'username'   => $username,
        'passhash'   => password_hash($password, PASSWORD_DEFAULT),
        'token'      => $token,
        'created_at' => gmdate('Y-m-d\TH:i:s\Z'),
    ];
    if (!syncSaveUsers($users)) jsonOut(['ok' => false, 'error' => '服务器存储失败'], 500);

    jsonOut(['ok' => true, 'token' => $token, 'username' => $username]);
}

function apiSyncLogin(): void
{
    syncCors();
    if (loginThrottled()) jsonOut(['ok' => false, 'error' => '尝试次数过多，请 10 分钟后再试'], 429);

    $raw = file_get_contents('php://input');
    $b = json_decode($raw !== false ? $raw : '', true);
    if (!is_array($b)) jsonOut(['ok' => false, 'error' => '请求格式错误'], 400);

    $username = strtolower(trim((string)($b['username'] ?? '')));
    $password = (string)($b['password'] ?? '');

    $users = syncUsers();
    $found = null;
    foreach ($users as $u) {
        if (($u['username'] ?? '') === $username) { $found = $u; break; }
    }
    if ($found === null || !password_verify($password, (string)($found['passhash'] ?? ''))) {
        recordLoginFail();
        jsonOut(['ok' => false, 'error' => '用户名或密码错误'], 401);
    }

    // 多设备共用同一账号：token 保持不变，避免电脑端登录把手机端顶下线
    // （仅当历史数据缺失 token 时才补生成一个）
    $token = (string)($found['token'] ?? '');
    if ($token === '') {
        $token = bin2hex(random_bytes(32));
        foreach ($users as &$u) {
            if (($u['username'] ?? '') === $username) { $u['token'] = $token; break; }
        }
        unset($u);
        syncSaveUsers($users);
    }

    jsonOut(['ok' => true, 'token' => $token, 'username' => $username]);
}

function apiSyncConfigGet(): void
{
    syncCors();
    $user = syncAuthUser();
    if ($user === null) jsonOut(['ok' => false, 'error' => '未登录或登录已过期'], 401);

    $uid = (string)($user['username'] ?? '');
    $rec = syncReadConfig($uid);
    jsonOut([
        'ok'         => true,
        'rev'        => $rec['rev'],
        'updated_at' => $rec['updated_at'],
        'config'     => $rec['config'],
    ]);
}

function apiSyncConfigPost(): void
{
    syncCors();
    $user = syncAuthUser();
    if ($user === null) jsonOut(['ok' => false, 'error' => '未登录或登录已过期'], 401);

    $raw = file_get_contents('php://input');
    $b = json_decode($raw !== false ? $raw : '', true);
    if (!is_array($b)) jsonOut(['ok' => false, 'error' => '请求格式错误'], 400);

    // 兼容两种提交：{"config": {...}} 或直接把配置对象放在顶层
    $config = $b['config'] ?? $b;
    if (!is_array($config)) jsonOut(['ok' => false, 'error' => '配置内容错误'], 400);
    // 去掉客户端可能带的信封字段，避免污染配置
    foreach (['token', 'rev', 'baseRev', 'config'] as $k) unset($config[$k]);

    // 限制体积，防止异常写入（正常配置几十 KB）
    $encoded = json_encode($config);
    if ($encoded === false || strlen($encoded) > 2 * 1024 * 1024) jsonOut(['ok' => false, 'error' => '配置过大'], 413);

    $uid = (string)($user['username'] ?? '');
    $rec = syncWriteConfig($uid, $config);
    jsonOut(['ok' => true, 'rev' => $rec['rev'], 'updated_at' => $rec['updated_at']]);
}

function apiSyncPing(): void
{
    syncCors();
    jsonOut(['ok' => true, 'service' => 'DutyIsland Sync', 'time' => gmdate('Y-m-d\TH:i:s\Z')]);
}
