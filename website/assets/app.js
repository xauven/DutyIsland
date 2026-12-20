/* DutyIsland 官网交互 */
(function () {
  'use strict';

  // 界面预览里的实时时钟：一个真实的小细节
  var clock = document.getElementById('demoClock');
  if (clock) {
    function tick() {
      var d = new Date();
      clock.textContent = String(d.getHours()).padStart(2, '0') + ':' + String(d.getMinutes()).padStart(2, '0');
    }
    tick();
    setInterval(tick, 15000);
  }

  // 导航栏滚动样式
  var nav = document.getElementById('nav');
  function onScroll() {
    if (nav) nav.classList.toggle('scrolled', window.scrollY > 10);
  }
  window.addEventListener('scroll', onScroll, { passive: true });
  onScroll();

  // 移动端菜单
  var toggle = document.getElementById('navToggle');
  var links = document.querySelector('.nav-links');
  if (toggle && links) {
    toggle.addEventListener('click', function () {
      links.classList.toggle('open');
    });
    links.addEventListener('click', function (e) {
      if (e.target.tagName === 'A') links.classList.remove('open');
    });
  }

  // 滚动显现动画
  if ('IntersectionObserver' in window) {
    var io = new IntersectionObserver(function (entries) {
      entries.forEach(function (entry) {
        if (entry.isIntersecting) {
          entry.target.classList.add('visible');
          io.unobserve(entry.target);
        }
      });
    }, { threshold: 0.12, rootMargin: '0px 0px -40px 0px' });
    document.querySelectorAll('.reveal').forEach(function (el) { io.observe(el); });
  } else {
    document.querySelectorAll('.reveal').forEach(function (el) { el.classList.add('visible'); });
  }

  // 从更新中心拉取最新版本，动态填充下载区与更新日志
  function humanSize(bytes) {
    if (bytes >= 1048576) return (bytes / 1048576).toFixed(1) + ' MB';
    if (bytes >= 1024) return (bytes / 1024).toFixed(1) + ' KB';
    return bytes + ' B';
  }
  function fmtDate(s) { return s ? String(s).slice(0, 10) : ''; }

  fetch('https://zrht.xauven.top/api/versions', { mode: 'cors' })
    .then(function (r) { return r.ok ? r.json() : null; })
    .then(function (data) {
      if (!data || !Array.isArray(data.versions)) return;
      var versions = data.versions;
      // 最新版本（已启用）
      var enabled = versions.filter(function (v) { return v.enabled; });
      if (!enabled.length) return;
      var latest = enabled[0];
      var latestVer = document.getElementById('latestVer');
      var winSize = document.getElementById('winSize');
      var winDate = document.getElementById('winDate');
      if (latestVer) latestVer.textContent = latest.version;
      if (winSize) winSize.textContent = '约 ' + humanSize(latest.size || 0);
      if (winDate) winDate.textContent = fmtDate(latest.published_at);

      // 更新便携版按钮链接指向最新版本文件（安装包为官网同域固定文件，无需动态更新）
      var mainBtn = document.getElementById('winPortableBtn');
      if (mainBtn && latest.filename) {
        mainBtn.href = 'https://zrht.xauven.top/api/download?f=' + encodeURIComponent(latest.filename);
      }

      // 重建更新日志
      var tl = document.getElementById('timeline');
      if (tl && versions.length) {
        tl.innerHTML = versions.slice(0, 6).map(function (v) {
          return '<div class="tl-item reveal">' +
            '<div class="tl-ver">' + escapeHtml(v.version) + '</div>' +
            '<div class="tl-body"><h4>' + escapeHtml(v.title || '版本更新') +
            ' <span class="tl-date">' + fmtDate(v.published_at) + '</span></h4>' +
            '<p>' + escapeHtml(v.changelog || '') + '</p></div></div>';
        }).join('');
        // 重新观察新增的 reveal 元素
        if ('IntersectionObserver' in window) {
          tl.querySelectorAll('.reveal').forEach(function (el) { io && io.observe(el); });
        }
      }
    })
    .catch(function () { /* 拉取失败时保留静态兜底内容 */ });

  // GitHub 仓库 star / fork 数据
  fetch('https://api.github.com/repos/xauven/DutyIsland')
    .then(function (r) { return r.ok ? r.json() : null; })
    .then(function (d) {
      if (!d) return;
      var s = document.getElementById('ghStars');
      var f = document.getElementById('ghForks');
      if (s) s.textContent = d.stargazers_count != null ? d.stargazers_count : '—';
      if (f) f.textContent = d.forks_count != null ? d.forks_count : '—';
    })
    .catch(function () { /* 拉取失败时保留 — */ });

  function escapeHtml(s) {
    return String(s).replace(/[&<>"']/g, function (c) {
      return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
    });
  }
})();
