<?php
declare(strict_types=1);
require __DIR__ . '/lib.php';
require __DIR__ . '/sync.php';
ensureDirs();
syncEnsureDirs();

$path   = rtrim(parse_url($_SERVER['REQUEST_URI'] ?? '/', PHP_URL_PATH) ?: '/', '/') ?: '/';
$method = $_SERVER['REQUEST_METHOD'] ?? 'GET';

/* 静态资源兜底（正常由 Nginx 直接返回） */
if (preg_match('#^/assets/([\w.-]+\.(?:css|js))$#', $path, $m)) {
    $f = __DIR__ . '/assets/' . $m[1];
    if (is_file($f)) {
        header('Content-Type: ' . (str_ends_with($f, '.css') ? 'text/css' : 'application/javascript') . '; charset=utf-8');
        readfile($f);
        exit;
    }
}

$routes = [
    '/'                 => 'homePage',
    '/api/check'        => 'apiCheck',
    '/api/download'     => 'apiDownload',
    '/api/versions'     => 'apiVersions',
    '/api/sync/ping'    => 'apiSyncPing',
    '/api/sync/register'=> 'apiSyncRegister',
    '/api/sync/login'   => 'apiSyncLogin',
    '/admin'            => 'adminPage',
    '/admin/login'      => 'adminLogin',
    '/admin/logout'     => 'adminLogout',
    '/admin/publish'    => 'adminPublish',
    '/admin/delete'     => 'adminDelete',
    '/admin/toggle'     => 'adminToggle',
];

// 云同步接口统一处理 CORS 预检
if ($method === 'OPTIONS' && str_starts_with($path, '/api/sync/')) { syncCors(); exit; }

// 云同步配置：GET 拉取 / POST 上传（OPTIONS 预检由 syncCors 处理）
if ($path === '/api/sync/config') {
    if ($method === 'GET') apiSyncConfigGet();
    elseif ($method === 'POST') apiSyncConfigPost();
    elseif ($method === 'OPTIONS') { syncCors(); }
    else { http_response_code(405); echo '405 Method Not Allowed'; }
    exit;
}

if (isset($routes[$path])) {
    $fn = $routes[$path];
    $needPost = in_array($path, ['/admin/login', '/admin/publish', '/admin/delete', '/admin/toggle',
        '/api/sync/register', '/api/sync/login'], true);
    if ($needPost && $method !== 'POST') { http_response_code(405); echo '405 Method Not Allowed'; exit; }
    $fn();
    exit;
}
http_response_code(404);
echo '<!doctype html><meta charset="utf-8"><h1>404 Not Found</h1><p><a href="/">返回首页</a></p>';

/* ================= 页面框架 ================= */
function renderHead(string $title, bool $wide = false): void
{
    $cfg = getConfig();
    $name = h((string)($cfg['site_name'] ?? '班级值日灵动岛'));
    ?><!doctype html>
<html lang="zh-CN">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="robots" content="noindex, nofollow">
<title><?= h($title) ?> · <?= $name ?></title>
<link rel="stylesheet" href="/assets/app.css">
</head>
<body>
<div class="wrap <?= $wide ? 'wrap-wide' : '' ?>">
<header class="topbar">
  <a class="brand" href="/"><span class="brand-dot"></span><?= $name ?></a>
  <nav><a href="/#changelog">更新日志</a><a href="/admin">管理后台</a></nav>
</header>
<?php
}

function renderFoot(): void
{
    ?>
<footer class="foot">
  <span>DutyIsland Update Center</span>
  <span class="dim">zrht.xauven.top</span>
</footer>
</div>
</body>
</html>
<?php
}

/* ================= 前台首页 ================= */
function homePage(): void
{
    $cfg = getConfig();
    $versions = array_values(array_filter(getVersions(), fn($v) => !empty($v['enabled'])));
    usort($versions, fn($a, $b) => strcmp((string)($b['published_at'] ?? ''), (string)($a['published_at'] ?? '')));
    $latest = latestVersion($versions);
    $name = (string)($cfg['site_name'] ?? '班级值日灵动岛');

    renderHead('软件更新中心', true);
    ?>
<section class="hero">
  <div class="hero-badge">持续更新 · 免费使用</div>
  <h1><?= h($name) ?></h1>
  <p class="hero-sub">一款运行在 Windows 桌面上的班级值日工具，顶部灵动岛实时展示今日值日安排、倒计日与天气。</p>
  <?php if ($latest): ?>
  <div class="hero-ver">
    最新版本 <strong>v<?= h((string)$latest['version']) ?></strong>
    <span class="dim">· <?= h((string)($latest['published_at'] ?? '')) ?> · <?= humanSize((int)($latest['size'] ?? 0)) ?></span>
  </div>
  <div class="hero-actions">
    <a class="btn primary" href="/api/download?f=<?= urlencode((string)$latest['filename']) ?>">下载最新版</a>
    <a class="btn ghost" href="#changelog">查看更新日志</a>
  </div>
  <?php else: ?>
  <div class="hero-ver">暂无发布版本</div>
  <p class="dim">管理员登录后可在后台发布第一个版本。</p>
  <?php endif; ?>
</section>

<section class="features">
  <div class="feat"><div class="feat-ico">🪟</div><h3>灵动岛常驻</h3><p>屏幕顶部窄横条，日期、值日任务、天气、时间一目了然，鼠标穿透不挡操作。</p></div>
  <div class="feat"><div class="feat-ico">🔄</div><h3>自动轮换</h3><p>按日 / 按周 / 按周次+星期轮换，支持跳过周末与手动指定某天值日生。</p></div>
  <div class="feat"><div class="feat-ico">⬆️</div><h3>在线更新</h3><p>软件内一键检查更新，自动下载安装，始终使用最新版本。</p></div>
</section>

<section id="changelog" class="log">
  <h2>更新日志</h2>
  <?php if (!$versions): ?>
    <div class="empty">还没有发布任何版本。</div>
  <?php else: foreach ($versions as $v): ?>
    <article class="log-item">
      <div class="log-meta">
        <span class="tag">v<?= h((string)$v['version']) ?></span>
        <time><?= h((string)($v['published_at'] ?? '')) ?></time>
        <span class="dim"><?= humanSize((int)($v['size'] ?? 0)) ?> · 下载 <?= (int)($v['downloads'] ?? 0) ?> 次</span>
      </div>
      <?php if (!empty($v['title'])): ?><h3><?= h((string)$v['title']) ?></h3><?php endif; ?>
      <?php if (!empty($v['changelog'])): ?><div class="log-body"><?= nl2br(h((string)$v['changelog'])) ?></div><?php endif; ?>
      <a class="dl-link" href="/api/download?f=<?= urlencode((string)$v['filename']) ?>">下载此版本 →</a>
    </article>
  <?php endforeach; endif; ?>
</section>
<?php
    renderFoot();
}

/* ================= 公开 API ================= */
/** 供官网展示的公开版本列表（CORS 开放，仅含展示所需字段） */
function apiVersions(): void
{
    header('Access-Control-Allow-Origin: *');
    $all = getVersions();
    $out = [];
    foreach ($all as $v) {
        if (empty($v['enabled'])) continue;
        $out[] = [
            'version'      => (string)($v['version'] ?? ''),
            'title'        => (string)($v['title'] ?? ''),
            'changelog'    => (string)($v['changelog'] ?? ''),
            'filename'     => (string)($v['filename'] ?? ''),
            'size'         => (int)($v['size'] ?? 0),
            'published_at' => (string)($v['published_at'] ?? ''),
            'force'        => (bool)($v['force'] ?? false),
        ];
    }
    usort($out, fn($a, $b) => versionCompare($b['version'], $a['version']));
    jsonOut(['versions' => $out]);
}

function apiCheck(): void
{
    $client = trim((string)($_GET['v'] ?? $_GET['version'] ?? '0'));
    $latest = latestVersion(getVersions());
    if (!$latest) {
        jsonOut(['has_update' => false, 'latest' => $client, 'message' => '暂无可用版本']);
    }
    $lv = (string)$latest['version'];
    if (versionCompare($lv, $client) <= 0) {
        jsonOut(['has_update' => false, 'latest' => $lv]);
    }
    jsonOut([
        'has_update'    => true,
        'latest'        => $lv,
        'title'         => (string)($latest['title'] ?? ''),
        'changelog'     => (string)($latest['changelog'] ?? ''),
        'download_url'  => siteUrl('/api/download?f=' . urlencode((string)$latest['filename'])),
        'size'          => (int)($latest['size'] ?? 0),
        'sha256'        => (string)($latest['sha256'] ?? ''),
        'force'         => (bool)($latest['force'] ?? false),
        'published_at'  => (string)($latest['published_at'] ?? ''),
    ]);
}

function apiDownload(): void
{
    $f = basename((string)($_GET['f'] ?? ''));
    $versions = getVersions();
    $idx = -1;
    foreach ($versions as $i => $v) {
        if (($v['filename'] ?? '') === $f && !empty($v['enabled'])) { $idx = $i; break; }
    }
    if ($idx < 0) { http_response_code(404); echo 'Not Found'; exit; }
    $path = FILES_DIR . '/' . $f;
    if (!is_file($path)) { http_response_code(404); echo 'File Missing'; exit; }

    $versions[$idx]['downloads'] = (int)($versions[$idx]['downloads'] ?? 0) + 1;
    saveVersions($versions);

    header('Content-Type: application/zip');
    header('Content-Disposition: attachment; filename="' . $f . '"');
    header('Content-Length: ' . filesize($path));
    header('Cache-Control: no-store');
    header('X-Content-Type-Options: nosniff');
    while (ob_get_level()) ob_end_clean();
    readfile($path);
    exit;
}

/* ================= 管理后台 ================= */
function adminPage(): void
{
    renderHead('管理后台', true);
    if (!isLoggedIn()) { loginForm(); renderFoot(); return; }

    $versions = getVersions();
    usort($versions, fn($a, $b) => strcmp((string)($b['published_at'] ?? ''), (string)($a['published_at'] ?? '')));
    $totalDl = 0; foreach ($versions as $v) $totalDl += (int)($v['downloads'] ?? 0);
    $active  = count(array_filter($versions, fn($v) => !empty($v['enabled'])));
    $msg = $_GET['ok'] ?? $_GET['err'] ?? '';
    $msgText = [
        'published' => '✅ 新版本已发布', 'deleted' => '✅ 版本已删除', 'toggled' => '✅ 状态已更新',
        'csrf' => '❌ 表单已过期，请重试', 'bad' => '❌ 用户名或密码错误', 'lock' => '❌ 尝试次数过多，请 10 分钟后再试',
        'missing' => '❌ 请填写版本号并选择更新包', 'upload' => '❌ 文件上传失败', 'size' => '❌ 文件超过 100MB',
        'type' => '❌ 仅支持 .zip 格式', 'zip' => '❌ 不是有效的 ZIP 文件', 'move' => '❌ 保存文件失败，请检查目录权限',
    ];
    ?>
<div class="admin-head">
  <div><h1>管理后台</h1><p class="dim">发布新版本、管理更新包、查看下载统计</p></div>
  <a class="btn ghost sm" href="/admin/logout">退出登录</a>
</div>
<?php if ($msg && isset($msgText[$msg])): ?><div class="alert"><?= $msgText[$msg] ?></div><?php endif; ?>

<div class="stats">
  <div class="stat"><span>已发布版本</span><strong><?= count($versions) ?></strong></div>
  <div class="stat"><span>启用中</span><strong><?= $active ?></strong></div>
  <div class="stat"><span>累计下载</span><strong><?= $totalDl ?></strong></div>
</div>

<div class="grid2">
  <section class="card">
    <h2>发布新版本</h2>
    <form method="post" action="/admin/publish" enctype="multipart/form-data">
      <input type="hidden" name="csrf" value="<?= h(csrfToken()) ?>">
      <label>版本号 <span class="dim">（如 1.0.1，必须大于旧版本）</span></label>
      <input name="version" required placeholder="1.0.1" pattern="[0-9]+(\.[0-9]+)*">
      <label>更新标题</label>
      <input name="title" placeholder="例如：新增在线更新功能">
      <label>更新日志 <span class="dim">（每行一条）</span></label>
      <textarea name="changelog" rows="5" placeholder="- 新增软件在线更新&#10;- 优化灵动岛显示"></textarea>
      <label>更新包 <span class="dim">（.zip，内含 DutyIsland.exe 等文件，≤100MB）</span></label>
      <input type="file" name="package" accept=".zip" required>
      <label class="check"><input type="checkbox" name="force" value="1"> 强制更新（客户端不可跳过）</label>
      <button class="btn primary full" type="submit">发布版本</button>
    </form>
  </section>

  <section class="card">
    <h2>版本列表</h2>
    <?php if (!$versions): ?><div class="empty">还没有版本，先在左侧发布一个吧。</div><?php else: ?>
    <div class="vlist">
      <?php foreach ($versions as $v): ?>
      <div class="vitem <?= empty($v['enabled']) ? 'off' : '' ?>">
        <div class="vitem-top">
          <strong>v<?= h((string)$v['version']) ?></strong>
          <span class="pill <?= empty($v['enabled']) ? 'pill-off' : '' ?>"><?= empty($v['enabled']) ? '已停用' : '启用中' ?></span>
          <?php if (!empty($v['force'])): ?><span class="pill pill-force">强制</span><?php endif; ?>
        </div>
        <div class="dim sm"><?= h((string)($v['published_at'] ?? '')) ?> · <?= humanSize((int)($v['size'] ?? 0)) ?> · 下载 <?= (int)($v['downloads'] ?? 0) ?> 次</div>
        <?php if (!empty($v['title'])): ?><div class="vtitle"><?= h((string)$v['title']) ?></div><?php endif; ?>
        <div class="vacts">
          <form method="post" action="/admin/toggle"><input type="hidden" name="csrf" value="<?= h(csrfToken()) ?>"><input type="hidden" name="id" value="<?= h((string)$v['id']) ?>"><button class="linkbtn" type="submit"><?= empty($v['enabled']) ? '启用' : '停用' ?></button></form>
          <a class="linkbtn" href="/api/download?f=<?= urlencode((string)$v['filename']) ?>">下载</a>
          <form method="post" action="/admin/delete" onsubmit="return confirm('确定删除该版本及更新包？')"><input type="hidden" name="csrf" value="<?= h(csrfToken()) ?>"><input type="hidden" name="id" value="<?= h((string)$v['id']) ?>"><button class="linkbtn danger" type="submit">删除</button></form>
        </div>
      </div>
      <?php endforeach; ?>
    </div>
    <?php endif; ?>
  </section>
</div>
<?php
    renderFoot();
}

function loginForm(): void
{
    $err = $_GET['err'] ?? '';
    $msg = ['bad' => '用户名或密码错误', 'lock' => '尝试次数过多，请 10 分钟后再试', 'csrf' => '页面已过期，请重试'];
    ?>
<div class="login-box">
  <div class="login-logo">🪟</div>
  <h1>管理员登录</h1>
  <p class="dim">DutyIsland 更新中心后台</p>
  <?php if (isset($msg[$err])): ?><div class="alert err"><?= $msg[$err] ?></div><?php endif; ?>
  <form method="post" action="/admin/login">
    <input type="hidden" name="csrf" value="<?= h(csrfToken()) ?>">
    <label>用户名</label>
    <input name="username" required autocomplete="username" autofocus>
    <label>密码</label>
    <input type="password" name="password" required autocomplete="current-password">
    <button class="btn primary full" type="submit">登 录</button>
  </form>
  <a class="dim sm" href="/">← 返回首页</a>
</div>
<?php
}

function adminLogin(): void
{
    sessionStart();
    if (!csrfCheck($_POST['csrf'] ?? null)) redirect('/admin?err=csrf');
    if (loginThrottled()) redirect('/admin?err=lock');
    $cfg = getConfig();
    $u = (string)($_POST['username'] ?? '');
    $p = (string)($_POST['password'] ?? '');
    if (hash_equals((string)($cfg['admin_user'] ?? ''), $u)
        && password_verify($p, (string)($cfg['admin_hash'] ?? ''))) {
        session_regenerate_id(true);
        $_SESSION['admin'] = true;
        redirect('/admin');
    }
    recordLoginFail();
    redirect('/admin?err=bad');
}

function adminLogout(): void
{
    sessionStart();
    $_SESSION = [];
    session_destroy();
    redirect('/admin');
}

function adminPublish(): void
{
    if (!isLoggedIn()) redirect('/admin');
    if (!csrfCheck($_POST['csrf'] ?? null)) redirect('/admin?err=csrf');

    $version   = trim((string)($_POST['version'] ?? ''));
    $title     = trim((string)($_POST['title'] ?? ''));
    $changelog = trim((string)($_POST['changelog'] ?? ''));
    $force     = !empty($_POST['force']);

    if ($version === '' || !preg_match('/^[0-9]+(\.[0-9]+)*$/', $version) || empty($_FILES['package']))
        redirect('/admin?err=missing');

    $f = $_FILES['package'];
    if (($f['error'] ?? UPLOAD_ERR_NO_FILE) !== UPLOAD_ERR_OK) redirect('/admin?err=upload');
    if ((int)($f['size'] ?? 0) > 100 * 1024 * 1024) redirect('/admin?err=size');
    if (strtolower(pathinfo((string)$f['name'], PATHINFO_EXTENSION)) !== 'zip') redirect('/admin?err=type');

    $zip = new ZipArchive();
    if ($zip->open((string)$f['tmp_name']) !== true) redirect('/admin?err=zip');
    $zip->close();

    ensureDirs();
    $id  = date('YmdHis') . '_' . bin2hex(random_bytes(3));
    $fn  = 'DutyIsland-' . $version . '-' . substr($id, -6) . '.zip';
    $dst = FILES_DIR . '/' . $fn;
    if (!move_uploaded_file((string)$f['tmp_name'], $dst)) redirect('/admin?err=move');
    @chmod($dst, 0640);

    $versions = getVersions();
    $versions[] = [
        'id'           => $id,
        'version'      => $version,
        'title'        => $title,
        'changelog'    => $changelog,
        'filename'     => $fn,
        'size'         => filesize($dst),
        'sha256'       => hash_file('sha256', $dst),
        'force'        => $force,
        'enabled'      => true,
        'downloads'    => 0,
        'published_at' => date('Y-m-d H:i:s'),
    ];
    saveVersions($versions);
    redirect('/admin?ok=published');
}

function adminDelete(): void
{
    if (!isLoggedIn()) redirect('/admin');
    if (!csrfCheck($_POST['csrf'] ?? null)) redirect('/admin?err=csrf');
    $id = (string)($_POST['id'] ?? '');
    $versions = getVersions();
    $out = [];
    foreach ($versions as $v) {
        if (($v['id'] ?? '') === $id) {
            $p = FILES_DIR . '/' . basename((string)($v['filename'] ?? ''));
            if (is_file($p)) @unlink($p);
        } else $out[] = $v;
    }
    saveVersions($out);
    redirect('/admin?ok=deleted');
}

function adminToggle(): void
{
    if (!isLoggedIn()) redirect('/admin');
    if (!csrfCheck($_POST['csrf'] ?? null)) redirect('/admin?err=csrf');
    $id = (string)($_POST['id'] ?? '');
    $versions = getVersions();
    foreach ($versions as &$v) {
        if (($v['id'] ?? '') === $id) $v['enabled'] = empty($v['enabled']);
    }
    unset($v);
    saveVersions($versions);
    redirect('/admin?ok=toggled');
}
