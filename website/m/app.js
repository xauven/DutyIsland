/* DutyIsland 手机端 —— 与电脑端共用云端配置，自动双向同步 */
(function () {
  'use strict';

  var API = 'https://zrht.xauven.top/api/sync';
  var TOKEN_KEY = 'di_token';
  var USER_KEY = 'di_user';
  var FP_KEY = 'di_fp';
  var REV_KEY = 'di_rev';
  var CACHE_KEY = 'di_config_cache';

  var token = localStorage.getItem(TOKEN_KEY) || '';
  var username = localStorage.getItem(USER_KEY) || '';
  var lastFp = localStorage.getItem(FP_KEY) || '';
  var lastRev = parseInt(localStorage.getItem(REV_KEY) || '0', 10) || 0;
  var config = null;
  var syncing = false;
  var pollTimer = null;
  var saveTimer = null;

  var $ = function (id) { return document.getElementById(id); };

  function toast(msg) {
    var t = $('toast');
    t.textContent = msg;
    t.hidden = false;
    clearTimeout(toast._t);
    toast._t = setTimeout(function () { t.hidden = true; }, 2200);
  }

  function setBadge(text, cls) {
    var b = $('syncBadge');
    b.textContent = text;
    b.className = 'sync-badge' + (cls ? ' ' + cls : '');
    $('syncText').textContent = text;
  }

  // ---------- 默认配置（与电脑端 DutyConfig.CreateDefault 对齐） ----------
  function defaultConfig() {
    return {
      ClassName: '高一(1)班',
      Students: [],
      Tasks: [
        { Name: '扫地', Icon: '🧹', Color: '#62CDFF' },
        { Name: '拖地', Icon: '🧽', Color: '#A78BFA' },
        { Name: '擦黑板', Icon: '📋', Color: '#FFB86C' },
        { Name: '倒垃圾', Icon: '🗑️', Color: '#7EE2B8' }
      ],
      Mode: 0,
      StudentsPerDay: 4,
      UseGroups: false,
      Groups: [],
      StartDate: '2026-09-01',
      SkipWeekend: true,
      Theme: 'Dark',
      AccentColor: '#5B8DEF',
      Overrides: {},
      ShowCountdown: true,
      CountdownTitle: '期末考试',
      CountdownDate: '2027-01-15',
      ShowWeather: true,
      WeatherAutoLocate: true,
      WeatherCity: '',
      WeatherText: '',
      ReminderEnabled: true,
      ReminderTime: '07:30',
      ReminderDuration: 10,
      AnimationsEnabled: true,
      SetupCompleted: true,
      SkippedUpdateVersion: ''
    };
  }

  function normalize(c) {
    var d = defaultConfig();
    if (!c || typeof c !== 'object') return d;
    Object.keys(d).forEach(function (k) {
      if (c[k] === undefined || c[k] === null) c[k] = d[k];
    });
    if (!Array.isArray(c.Students)) c.Students = [];
    if (!Array.isArray(c.Tasks)) c.Tasks = d.Tasks;
    if (!Array.isArray(c.Groups)) c.Groups = [];
    if (!c.Overrides || typeof c.Overrides !== 'object') c.Overrides = {};
    return c;
  }

  // ---------- 指纹（与电脑端一致：序列化后 SHA-256；浏览器用 Async 不支持，改用简单 hash） ----------
  // 注意：指纹只在本机比较"我上次同步的是什么"，不与电脑端共享，故算法可不同。
  function fingerprint(c) {
    var s = JSON.stringify(c);
    var h = 5381, i;
    for (i = 0; i < s.length; i++) h = ((h << 5) + h + s.charCodeAt(i)) | 0;
    return 'w' + (h >>> 0).toString(16) + '-' + s.length;
  }

  // ---------- API ----------
  function api(path, method, body) {
    var headers = { 'Content-Type': 'application/json' };
    if (token) headers['Authorization'] = 'Bearer ' + token;
    // 超时保护：网络差时不要让请求无限挂起，避免误判为需要重新登录
    var ctrl = typeof AbortController !== 'undefined' ? new AbortController() : null;
    var timer = ctrl ? setTimeout(function () { ctrl.abort(); }, 12000) : null;
    return fetch(API + path, {
      method: method || 'GET',
      headers: headers,
      body: body ? JSON.stringify(body) : undefined,
      signal: ctrl ? ctrl.signal : undefined
    }).then(function (r) {
      if (timer) clearTimeout(timer);
      return r.json().catch(function () { throw new Error('服务器返回异常'); })
        .then(function (d) { d._status = r.status; return d; });
    }).catch(function (e) {
      if (timer) clearTimeout(timer);
      throw e;
    });
  }

  // 是否因 token 失效（401）而需要登出：只有服务端明确拒绝才登出，网络错误不登出
  function isUnauthorized(d) {
    return d && (d._status === 401 || /未登录|登录已过期/.test(d.error || ''));
  }

  function saveCache() {
    try { localStorage.setItem(CACHE_KEY, JSON.stringify(config)); } catch (e) {}
  }
  function loadCache() {
    try {
      var s = localStorage.getItem(CACHE_KEY);
      return s ? normalize(JSON.parse(s)) : null;
    } catch (e) { return null; }
  }

  function login(register) {
    var u = $('authUser').value.trim();
    var p = $('authPass').value;
    $('authMsg').textContent = '';
    if (!u || !p) { $('authMsg').textContent = '请填写用户名和密码'; return; }
    $('loginBtn').disabled = true;
    $('registerBtn').disabled = true;
    api(register ? '/register' : '/login', 'POST', { username: u, password: p })
      .then(function (d) {
        if (!d.ok) { $('authMsg').textContent = d.error || '登录失败'; return; }
        token = d.token; username = d.username;
        localStorage.setItem(TOKEN_KEY, token);
        localStorage.setItem(USER_KEY, username);
        lastRev = 0; localStorage.setItem(REV_KEY, '0');
        // 登录先确保有一份可用配置（缓存或默认），再拉云端覆盖
        config = loadCache() || defaultConfig();
        return pull().then(function () {
          if (!config) config = defaultConfig();
          saveCache();
          enterApp();
          toast(register ? '注册成功' : '登录成功');
        });
      })
      .catch(function (e) { $('authMsg').textContent = e.message || '网络错误'; })
      .then(function () {
        $('loginBtn').disabled = false;
        $('registerBtn').disabled = false;
      });
  }

  function logout() {
    token = ''; username = ''; lastFp = ''; lastRev = 0;
    localStorage.removeItem(TOKEN_KEY);
    localStorage.removeItem(USER_KEY);
    localStorage.removeItem(FP_KEY);
    localStorage.removeItem(REV_KEY);
    if (pollTimer) { clearInterval(pollTimer); pollTimer = null; }
    $('appScreen').hidden = true;
    $('authScreen').hidden = false;
  }

  function enterApp() {
    $('authScreen').hidden = true;
    $('appScreen').hidden = false;
    renderAll();
    if (!pollTimer) pollTimer = setInterval(pollOnce, 10000);
    setBadge('已连接', 'ok');
  }

  function push(force) {
    if (!token || syncing) return Promise.resolve();
    var fp = fingerprint(config);
    if (!force && fp === lastFp) return Promise.resolve();
    syncing = true; setBadge('上传中…');
    return api('/config', 'POST', { config: config })
      .then(function (d) {
        if (isUnauthorized(d)) { logout(); return; }
        if (!d.ok) { setBadge('上传失败', 'err'); return; }
        lastRev = d.rev; lastFp = fp;
        localStorage.setItem(REV_KEY, String(lastRev));
        localStorage.setItem(FP_KEY, lastFp);
        saveCache();
        setBadge('已同步 ' + nowTime(), 'ok');
      })
      .catch(function () { setBadge('离线 · 改动待同步', 'err'); })
      .then(function () { syncing = false; });
  }

  function pull() {
    if (!token || syncing) return Promise.resolve();
    syncing = true; setBadge('同步中…');
    return api('/config', 'GET')
      .then(function (d) {
        if (isUnauthorized(d)) { logout(); return; }
        if (!d.ok) { setBadge('拉取失败', 'err'); return; }
        var rev = d.rev || 0;
        var remote = normalize(d.config);
        if (rev > lastRev) {
          config = remote;
          lastRev = rev; lastFp = fingerprint(config);
          localStorage.setItem(REV_KEY, String(lastRev));
          localStorage.setItem(FP_KEY, lastFp);
          saveCache();
          renderAll();
          setBadge('已同步 ' + nowTime(), 'ok');
        } else if (rev === 0 && lastRev === 0) {
          // 云端为空：把本机默认配置作为初始版本上传
          syncing = false;
          return push(true);
        } else {
          setBadge('已是最新 ' + nowTime(), 'ok');
        }
      })
      .catch(function () { setBadge('离线 · 使用本机数据', 'err'); })
      .then(function () { syncing = false; });
  }

  function pollOnce() {
    if (!token) return;
    if (fingerprint(config) !== lastFp) push();
    else pull();
  }

  function nowTime() {
    var d = new Date();
    return ('0' + d.getHours()).slice(-2) + ':' + ('0' + d.getMinutes()).slice(-2);
  }

  // 本机编辑后：防抖上传
  function scheduleSave() {
    renderToday();
    saveCache();
    clearTimeout(saveTimer);
    saveTimer = setTimeout(function () { push(); }, 1200);
  }

  // ---------- 渲染 ----------
  function bindFields() {
    document.querySelectorAll('[data-key]').forEach(function (el) {
      var key = el.getAttribute('data-key');
      if (el.type === 'checkbox') {
        el.checked = !!config[key];
        el.onchange = function () { config[key] = el.checked; scheduleSave(); };
      } else if (el.tagName === 'SELECT') {
        el.value = String(config[key]);
        el.onchange = function () {
          config[key] = (key === 'Mode' || key === 'StudentsPerDay' || key === 'ReminderDuration')
            ? parseInt(el.value, 10) : el.value;
          scheduleSave();
        };
      } else {
        el.value = config[key] == null ? '' : config[key];
        el.oninput = function () {
          config[key] = (el.type === 'number' || el.type === 'date') ? el.value : el.value;
          if (key === 'StudentsPerDay' || key === 'ReminderDuration') config[key] = parseInt(el.value, 10) || 0;
          scheduleSave();
        };
      }
    });
  }

  function renderStudents() {
    var box = $('studentList');
    box.innerHTML = '';
    config.Students.forEach(function (s, idx) {
      var row = document.createElement('div');
      row.className = 'list-item';
      var input = document.createElement('input');
      input.type = 'text'; input.value = s.Name || '';
      input.oninput = function () { s.Name = input.value; scheduleSave(); };
      var sw = document.createElement('input');
      sw.type = 'checkbox'; sw.className = 'switch'; sw.checked = s.Enabled !== false;
      sw.onchange = function () { s.Enabled = sw.checked; scheduleSave(); };
      var del = document.createElement('button');
      del.className = 'del-btn'; del.textContent = '✕';
      del.onclick = function () { config.Students.splice(idx, 1); renderStudents(); scheduleSave(); };
      row.appendChild(input); row.appendChild(sw); row.appendChild(del);
      box.appendChild(row);
    });
  }

  function renderGroups() {
    var box = $('groupList');
    box.innerHTML = '';
    config.Groups.forEach(function (g, idx) {
      var row = document.createElement('div');
      row.className = 'list-item';
      row.style.flexWrap = 'wrap';
      var main = document.createElement('div');
      main.className = 'item-main';
      var n = document.createElement('input');
      n.type = 'text'; n.value = g.Name || ''; n.placeholder = '组名';
      n.oninput = function () { g.Name = n.value; scheduleSave(); };
      var m = document.createElement('input');
      m.type = 'text'; m.value = (g.Members || []).join(','); m.placeholder = '成员，逗号分隔';
      m.style.fontSize = '12px'; m.style.color = '#6b6b70';
      m.oninput = function () {
        g.Members = m.value.split(/[,，、\s]+/).filter(Boolean);
        scheduleSave();
      };
      main.appendChild(n); main.appendChild(m);
      var sw = document.createElement('input');
      sw.type = 'checkbox'; sw.className = 'switch'; sw.checked = g.Enabled !== false;
      sw.onchange = function () { g.Enabled = sw.checked; scheduleSave(); };
      var del = document.createElement('button');
      del.className = 'del-btn'; del.textContent = '✕';
      del.onclick = function () { config.Groups.splice(idx, 1); renderGroups(); scheduleSave(); };
      row.appendChild(main); row.appendChild(sw); row.appendChild(del);
      box.appendChild(row);
    });
  }

  function renderTasks() {
    var box = $('taskList');
    box.innerHTML = '';
    config.Tasks.forEach(function (t, idx) {
      var row = document.createElement('div');
      row.className = 'list-item';
      var icon = document.createElement('input');
      icon.type = 'text'; icon.value = t.Icon || '🧹'; icon.style.width = '38px'; icon.style.textAlign = 'center';
      icon.oninput = function () { t.Icon = icon.value; scheduleSave(); };
      var main = document.createElement('div');
      main.className = 'item-main';
      var n = document.createElement('input');
      n.type = 'text'; n.value = t.Name || '';
      n.oninput = function () { t.Name = n.value; scheduleSave(); };
      main.appendChild(n);
      var del = document.createElement('button');
      del.className = 'del-btn'; del.textContent = '✕';
      del.onclick = function () { config.Tasks.splice(idx, 1); renderTasks(); scheduleSave(); };
      row.appendChild(icon); row.appendChild(main); row.appendChild(del);
      box.appendChild(row);
    });
  }

  function renderAll() {
    if (!config) return;
    bindFields();
    renderStudents();
    renderGroups();
    renderTasks();
    renderToday();
  }

  // ---------- 今日值日（与电脑端 DutyService 逻辑一致） ----------
  function positiveMod(a, b) { var r = a % b; return r < 0 ? r + b : r; }
  function countWorkDays(start, end) {
    if (end < start) return 0;
    var count = 0, d = new Date(start);
    while (d < end) {
      var w = d.getDay();
      if (w !== 0 && w !== 6) count++;
      d.setDate(d.getDate() + 1);
    }
    return count;
  }
  function parseDate(s) {
    var p = String(s || '').split('-');
    return new Date(parseInt(p[0], 10), parseInt(p[1], 10) - 1, parseInt(p[2], 10));
  }
  function todayDuty() {
    var now = new Date();
    var today = new Date(now.getFullYear(), now.getMonth(), now.getDate());
    var key = today.getFullYear() + '-' + ('0' + (today.getMonth() + 1)).slice(-2) + '-' + ('0' + today.getDate()).slice(-2);
    if (config.Overrides && config.Overrides[key] && config.Overrides[key].length) {
      return { names: config.Overrides[key].slice(), rest: false, manual: true };
    }
    var isRest = config.SkipWeekend && (today.getDay() === 0 || today.getDay() === 6);
    if (isRest) return { names: [], rest: true };
    var start = parseDate(config.StartDate || '2026-09-01');
    if (isNaN(start.getTime())) start = today;

    if (config.UseGroups) {
      var groups = (config.Groups || []).filter(function (g) { return g.Enabled !== false && g.Members && g.Members.length; });
      if (!groups.length) return { names: [], rest: false };
      var gIndex = 0;
      if (config.Mode === 1) {
        var weeks = Math.floor((today - start) / 86400000 / 7);
        gIndex = positiveMod(weeks, groups.length);
      } else if (config.Mode === 2) {
        var weeks2 = Math.floor((today - start) / 86400000 / 7);
        var dayIdx = (today.getDay() + 6) % 7;
        gIndex = positiveMod(weeks2 * 5 + dayIdx, groups.length);
      } else {
        var days = Math.round((today - start) / 86400000);
        if (config.SkipWeekend) days = countWorkDays(start, today);
        gIndex = positiveMod(days, groups.length);
      }
      var g = groups[gIndex];
      return { names: (g.Members || []).filter(Boolean), rest: false, group: g.Name };
    }

    var enabled = (config.Students || []).filter(function (s) { return s.Enabled !== false; });
    if (!enabled.length) return { names: [], rest: false };
    var perDay = Math.max(1, Math.min(config.StudentsPerDay || 1, enabled.length));
    var index = 0;
    if (config.Mode === 1) {
      var w = Math.floor((today - start) / 86400000 / 7);
      index = positiveMod(w * perDay, enabled.length);
    } else if (config.Mode === 2) {
      var w2 = Math.floor((today - start) / 86400000 / 7);
      var di = (today.getDay() + 6) % 7;
      index = positiveMod((w2 * 5 + di) * perDay, enabled.length);
    } else {
      var dd = Math.round((today - start) / 86400000);
      if (config.SkipWeekend) dd = countWorkDays(start, today);
      index = positiveMod(dd * perDay, enabled.length);
    }
    var names = [];
    for (var i = 0; i < perDay; i++) names.push(enabled[positiveMod(index + i, enabled.length)].Name);
    return { names: names, rest: false };
  }

  function renderToday() {
    if (!config) return;
    var now = new Date();
    $('todayDate').textContent = now.getFullYear() + '年' + (now.getMonth() + 1) + '月' + now.getDate() + '日 · 今日值日';
    var duty = todayDuty();
    var namesBox = $('todayNames');
    if (duty.rest) {
      namesBox.innerHTML = '<span class="today-rest">周末休息 ☕</span>';
    } else if (duty.names.length) {
      namesBox.innerHTML = (duty.group ? '<span class="chip">' + esc(duty.group) + '</span>' : '') +
        duty.names.map(function (n) { return '<span class="chip">' + esc(n) + '</span>'; }).join('');
    } else {
      namesBox.innerHTML = '<span class="today-rest">暂无值日安排</span>';
    }
    $('todayTasks').textContent = (config.Tasks || []).map(function (t) { return (t.Icon || '') + ' ' + (t.Name || ''); }).join('   ');

    var cd = $('todayCountdown');
    if (config.ShowCountdown && config.CountdownDate) {
      var days = Math.round((parseDate(config.CountdownDate) - new Date(now.getFullYear(), now.getMonth(), now.getDate())) / 86400000);
      cd.textContent = (config.CountdownTitle || '倒计时') + ' ' + (days >= 0 ? days + ' 天' : '已过 ' + (-days) + ' 天');
      cd.hidden = false;
    } else { cd.hidden = true; }

    var w = $('todayWeather');
    if (config.ShowWeather && config.WeatherText) { w.textContent = '🌤 ' + config.WeatherText; w.hidden = false; }
    else { w.hidden = true; }
  }

  function esc(s) {
    return String(s).replace(/[&<>"']/g, function (c) {
      return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
    });
  }

  // ---------- 事件 ----------
  $('loginBtn').onclick = function () { login(false); };
  $('registerBtn').onclick = function () { login(true); };
  $('logoutBtn').onclick = function () {
    if (confirm('退出登录？本机将不再显示数据。')) logout();
  };
  $('syncNowBtn').onclick = function () {
    var btn = $('syncNowBtn'); btn.disabled = true;
    push().then(function () { return pull(); }).then(function () { btn.disabled = false; });
  };

  $('addStudentBtn').onclick = function () {
    var v = $('newStudent').value.trim();
    if (!v) return;
    config.Students.push({ Name: v, Note: '', Enabled: true });
    $('newStudent').value = '';
    renderStudents(); scheduleSave();
  };
  $('newStudent').onkeydown = function (e) { if (e.key === 'Enter') $('addStudentBtn').click(); };

  $('addGroupBtn').onclick = function () {
    var n = $('newGroupName').value.trim();
    var m = $('newGroupMembers').value.trim();
    if (!n) return;
    config.Groups.push({ Name: n, Members: m.split(/[,，、\s]+/).filter(Boolean), Enabled: true });
    $('newGroupName').value = ''; $('newGroupMembers').value = '';
    renderGroups(); scheduleSave();
  };

  $('addTaskBtn').onclick = function () {
    var v = $('newTask').value.trim();
    if (!v) return;
    config.Tasks.push({ Name: v, Icon: '🧹', Color: '#62CDFF' });
    $('newTask').value = '';
    renderTasks(); scheduleSave();
  };
  $('newTask').onkeydown = function (e) { if (e.key === 'Enter') $('addTaskBtn').click(); };

  // ---------- 启动 ----------
  // 关键：本地已有 token 时，绝不因为一次网络请求失败就清掉登录状态。
  // 先用缓存配置直接进入应用（离线也能看数据），再在后台尝试同步。
  if (token && username) {
    config = loadCache() || defaultConfig();
    enterApp();
    setBadge('同步中…');
    api('/config', 'GET')
      .then(function (d) {
        if (isUnauthorized(d)) { logout(); return; }  // 仅 token 真正失效才登出
        if (d.ok) {
          config = normalize(d.config);
          lastRev = d.rev || 0;
          lastFp = fingerprint(config);
          localStorage.setItem(REV_KEY, String(lastRev));
          localStorage.setItem(FP_KEY, lastFp);
          saveCache();
          renderAll();
          setBadge('已同步 ' + nowTime(), 'ok');
        } else {
          setBadge('离线 · 使用本机数据', 'err');
        }
      })
      .catch(function () {
        setBadge('离线 · 使用本机数据', 'err');
      });
  }
})();
