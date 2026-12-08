(function () {
  'use strict';

  const els = {
    dragRegion: document.getElementById('dragRegion'),
    appIcon: document.getElementById('appIcon'),
    testTag: document.getElementById('testTag'),
    statusBadge: document.getElementById('statusBadge'),
    statusText: document.getElementById('statusText'),
    subTitle: document.getElementById('subTitle'),
    themeToggleBtn: document.getElementById('themeToggleBtn'),
    themeIcon: document.getElementById('themeIcon'),
    closeBtn: document.getElementById('closeBtn'),
    toggleBtn: document.getElementById('toggleBtn'),
    toggleBtnText: document.getElementById('toggleBtnText'),
    blackoutBtn: document.getElementById('blackoutBtn'),
    lidVal: document.getElementById('lidVal'),
    lockVal: document.getElementById('lockVal'),
    powerVal: document.getElementById('powerVal'),
    lowBatteryCheck: document.getElementById('lowBatteryCheck'),
    autoStartCheck: document.getElementById('autoStartCheck'),
    iconBtns: Array.from(document.querySelectorAll('[data-icon-theme]')),
    backdropBtns: Array.from(document.querySelectorAll('[data-glass-mode]')),
    exitBtn: document.getElementById('exitBtn'),
  };

  let currentGlassTheme = 'dark';
  let backdropLoaded = false;

  function send(payload) {
    if (window.chrome && window.chrome.webview) {
      window.chrome.webview.postMessage(JSON.stringify(payload));
    }
  }

  function applyGlassTheme(theme) {
    const next = theme === 'light' ? 'light' : 'dark';
    currentGlassTheme = next;
    document.body.setAttribute('data-theme', next);
    els.themeIcon.textContent = next === 'light' ? '☀️' : '🌙';
    if (window.LiquidGlass) {
      window.LiquidGlass.setTheme(next);
    }
  }

  function applyState(s) {
    if (!s) return;

    if (s.iconDataUrl) {
      els.appIcon.src = s.iconDataUrl;
    }

    els.testTag.classList.toggle('hidden', !s.isTestBranch);

    const active = !!s.isGuardEnabled;
    els.statusBadge.classList.toggle('active', active);
    els.statusText.textContent = active ? '合盖不睡眠 · 守护中' : '正常睡眠 · 已关闭';
    els.subTitle.textContent = active
      ? '合盖或锁屏熄屏时，系统不进 S0 待机，Agent 持续运行'
      : '当前遵循系统默认合盖睡眠策略，点击下方按钮一键开启';

    els.toggleBtn.classList.toggle('is-active', active);
    els.toggleBtn.classList.toggle('is-idle', !active);
    els.toggleBtnText.textContent = active
      ? '关闭合盖不睡眠（恢复正常睡眠）'
      : '开启合盖不睡眠（插电 / 电池通用）';

    els.lidVal.textContent = s.lidText || '—';
    els.lidVal.className = 'kv-val ' + (!s.lidOk ? 'val-err' : (s.lidGuardActive ? 'val-ok' : ''));

    els.lockVal.textContent = s.lockText || '—';
    els.lockVal.className = 'kv-val ' + (s.lockActive ? 'val-ok' : 'val-muted');

    els.powerVal.textContent = s.powerText || '—';
    els.powerVal.className = 'kv-val ' + (s.lowBatWarn ? 'val-warn' : '');

    els.lowBatteryCheck.checked = !!s.lowBatteryGuard;
    els.autoStartCheck.checked = !!s.autoStart;

    els.iconBtns.forEach((btn) => {
      btn.classList.toggle('active', btn.dataset.iconTheme === s.iconTheme);
    });

    const mode = s.glassMode === 'wallpaper' ? 'wallpaper' : 'live';
    els.backdropBtns.forEach((btn) => {
      btn.classList.toggle('active', btn.dataset.glassMode === mode);
    });

    applyGlassTheme(s.glassTheme);
  }

  function sendTelemetry() {
    send({
      type: 'telemetry',
      webgl: !!(window.LiquidGlass && window.LiquidGlass.available),
      panelCount: document.querySelectorAll('[data-glass]').length,
      hasBackdrop: backdropLoaded,
    });
  }

  // Incoming messages from C# WebView2 host
  if (window.chrome && window.chrome.webview) {
    window.chrome.webview.addEventListener('message', (event) => {
      const msg = typeof event.data === 'string' ? JSON.parse(event.data) : event.data;
      if (!msg || !msg.type) return;

      if (msg.type === 'state') {
        applyState(msg);
      } else if (msg.type === 'backdrop') {
        backdropLoaded = !!msg.dataUrl;
        if (window.LiquidGlass) {
          window.LiquidGlass.setBackdrop({
            dataUrl: msg.dataUrl,
            screenW: msg.screenW,
            screenH: msg.screenH,
            winX: msg.winX,
            winY: msg.winY,
            transparent: false,
          });
        }
      } else if (msg.type === 'winPos') {
        if (window.LiquidGlass) {
          window.LiquidGlass.setWindowPos(msg.x, msg.y);
        }
      } else if (msg.type === 'requestTelemetry') {
        sendTelemetry();
      }
    });
  }

  // UI interactions
  els.toggleBtn.addEventListener('click', () => send({ type: 'toggleGuard' }));
  els.blackoutBtn.addEventListener('click', () => send({ type: 'enterBlackout' }));
  els.closeBtn.addEventListener('click', () => send({ type: 'hide' }));
  els.exitBtn.addEventListener('click', () => send({ type: 'exitApp' }));

  els.themeToggleBtn.addEventListener('click', () => {
    const next = currentGlassTheme === 'dark' ? 'light' : 'dark';
    applyGlassTheme(next);
    send({ type: 'setGlassTheme', theme: next });
  });

  els.lowBatteryCheck.addEventListener('change', () => {
    send({ type: 'setLowBattery', enabled: els.lowBatteryCheck.checked });
  });

  els.autoStartCheck.addEventListener('change', () => {
    send({ type: 'setAutoStart', enabled: els.autoStartCheck.checked });
  });

  els.iconBtns.forEach((btn) => {
    btn.addEventListener('click', () => {
      send({ type: 'setIconTheme', theme: btn.dataset.iconTheme });
    });
  });

  els.backdropBtns.forEach((btn) => {
    btn.addEventListener('click', () => {
      send({ type: 'setGlassMode', mode: btn.dataset.glassMode });
    });
  });

  // Header native drag
  els.dragRegion.addEventListener('pointerdown', (e) => {
    if (e.button !== 0) return;
    if (e.target.closest('button')) return;
    send({ type: 'startDrag' });
  });

  window.addEventListener('keydown', (e) => {
    if (e.key === 'Escape') {
      send({ type: 'hide' });
    }
  });

  // Notify C# host that DOM + glass.js are initialized
  if (document.readyState === 'complete') {
    send({ type: 'ready' });
  } else {
    window.addEventListener('load', () => send({ type: 'ready' }));
  }
})();
