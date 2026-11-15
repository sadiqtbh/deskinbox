/* DeskInbox — app logic (state + rendering + native desktop bridge). */
(() => {
  'use strict';

  const H = window.DeskInboxHelpers;

  const SEED = [
    { id: 'win-1', type: 'link', title: 'WinUI 3 & Windows App SDK Guidelines', content: 'Official Microsoft desktop engineering specifications for building native Windows 11 apps using Fluent Design.', url: 'https://learn.microsoft.com/windows/apps/design/', tags: ['#windows-app', '#design-system'], starred: true, createdAt: '2026-11-10T22:30:00Z', reminder: 'Tomorrow 9:00 AM', reminderAt: '2026-11-12T09:00:00Z', metadata: { domain: 'learn.microsoft.com' } },
    { id: 'win-2', type: 'note', title: 'Windows Clipboard Hook Script', content: '// Native Windows Shell Clipboard Listener\nAddClipboardFormatListener(hwnd);', tags: ['#dev-tools', '#windows-app'], starred: true, createdAt: '2026-11-10T21:45:00Z', metadata: { wordCount: 8 } },
    { id: 'win-3', type: 'file', title: 'DeskInbox-v1.2.0-Setup-x64.msix', content: 'Windows MSIX signed installer bundle for desktop release.', url: 'C:\\Users\\Yeasin\\Downloads\\DeskInbox-v1.2.0-Setup-x64.msix', tags: ['#windows-app', '#release'], createdAt: '2026-11-10T20:10:00Z', metadata: { fileSize: '64.8 MB', extension: 'MSIX' } },
    { id: 'win-4', type: 'task', title: 'Verify MSIX Store Packaging with Yeasin', content: 'Confirm Square44x44 and Square150x150 assets are verified in AppxManifest.', tags: ['#work', '#release'], createdAt: '2026-11-10T19:00:00Z', reminder: 'Friday 5:00 PM', reminderAt: '2026-11-13T17:00:00Z', metadata: { priority: 'High' } },
    { id: 'win-5', type: 'screenshot', title: 'Dark Mode Contrast Test', content: 'Screenshot testing contrast ratio on OLED monitors with dark Mica backdrop.', tags: ['#design-system', '#research'], createdAt: '2026-11-10T18:15:00Z', metadata: { dimensions: '1920 × 1080' } },
    { id: 'win-6', type: 'link', title: 'Universal Inboxes for PC Productivity', content: 'Capturing tabs and snippets in one inbox eliminates context switching across desktop workflows.', url: 'https://techcrunch.com/2026/11/10/universal-pc-inbox-productivity/', tags: ['#reading', '#research'], createdAt: '2026-11-10T16:20:00Z', reminder: 'Later Today', reminderAt: '2026-11-11T18:00:00Z', metadata: { domain: 'techcrunch.com' } },
    { id: 'win-7', type: 'note', title: 'Local SQLite Storage Architecture', content: 'Local database stored in AppData\\Local\\DeskInbox for offline search.', tags: ['#dev-tools'], createdAt: '2026-11-10T14:40:00Z', metadata: { wordCount: 9 } },
    { id: 'win-8', type: 'task', title: 'Validate DNS and SSL for www.deskinbox.online', content: 'Check Cloudflare edge rules and support@deskinbox.online routing.', url: 'https://www.deskinbox.online', tags: ['#dev-tools', '#work'], completed: true, createdAt: '2026-11-10T12:00:00Z', metadata: { priority: 'Normal' } },
    { id: 'win-9', type: 'link', title: 'Yeasin Arafat Sadiq — Portfolio', content: 'Creator and developer behind DeskInbox. Systems and desktop tools.', url: 'https://sadiqtbh.dev', tags: ['#dev-tools'], createdAt: '2026-11-10T10:00:00Z', metadata: { domain: 'sadiqtbh.dev' } },
    { id: 'win-10', type: 'file', title: 'DeskInbox-Brand-StyleGuide.pdf', content: 'Color definitions and original icon assets for DeskInbox.', url: 'C:\\Users\\Yeasin\\Documents\\DeskInbox-Brand-StyleGuide.pdf', tags: ['#design-system'], createdAt: '2026-11-10T09:30:00Z', metadata: { fileSize: '3.4 MB', extension: 'PDF' } }
  ];

  const DEFAULTS = { url: '', tags: [], starred: false, archived: false, trashed: false, completed: false, reminder: null, reminderAt: null, metadata: {} };

  const TYPE = {
    link: { label: 'Link', icon: 'i-link', cls: 't-link' },
    note: { label: 'Snippet', icon: 'i-note', cls: 't-note' },
    screenshot: { label: 'Screenshot', icon: 'i-image', cls: 't-screenshot' },
    file: { label: 'File', icon: 'i-folder', cls: 't-file' },
    task: { label: 'Task', icon: 'i-task', cls: 't-task' }
  };

  const TAG_COLORS = { '#windows-app': '#22B8CF', '#design-system': '#E46FB4', '#dev-tools': '#7B6BFF', '#work': '#4C8DF6', '#research': '#E3A008', '#reading': '#2FB57C', '#release': '#A26BF5' };

  const ROUTES = {
    inbox: { title: 'Inbox', sub: 'Everything you saved, in one place.' },
    starred: { title: 'Starred', sub: 'Your most important saves.' },
    reminders: { title: 'Reminders', sub: 'Items scheduled to resurface.' },
    archive: { title: 'Archive', sub: 'Done with it, but kept for reference.' },
    trash: { title: 'Trash', sub: 'Deleted items you can still recover.' },
    'type-link': { title: 'Links', sub: 'Web pages saved for later.' },
    'type-note': { title: 'Snippets', sub: 'Notes and code snippets.' },
    'type-screenshot': { title: 'Screenshots', sub: 'Captured screens and images.' },
    'type-file': { title: 'Files', sub: 'Local files you pinned.' },
    'type-task': { title: 'Tasks', sub: 'Things to get done.' }
  };

  // ---------- Native Bridge (WebView2 / Tauri / Browser fallback) ----------
  const pendingCalls = new Map();
  let callSeq = 1;

  function isNativeHost() {
    return !!(
      (window.chrome && window.chrome.webview) ||
      (window.__TAURI_INTERNALS__ && typeof window.__TAURI_INTERNALS__.invoke === 'function')
    );
  }

  function invokeNative(cmd, payload = {}) {
    if (window.__TAURI_INTERNALS__ && typeof window.__TAURI_INTERNALS__.invoke === 'function') {
      return window.__TAURI_INTERNALS__.invoke(cmd, payload);
    }
    if (window.chrome && window.chrome.webview) {
      return new Promise((resolve, reject) => {
        const id = 'rpc-' + callSeq++;
        pendingCalls.set(id, { resolve, reject });
        window.chrome.webview.postMessage(JSON.stringify({ id, cmd, payload }));
        setTimeout(() => {
          if (pendingCalls.has(id)) {
            pendingCalls.delete(id);
            reject(new Error(`RPC timeout: ${cmd}`));
          }
        }, 15000);
      });
    }
    return Promise.resolve(null);
  }

  window.__deskinboxRpcReply = function (msg) {
    const data = typeof msg === 'string' ? JSON.parse(msg) : msg;
    if (data && data.id && pendingCalls.has(data.id)) {
      const { resolve, reject } = pendingCalls.get(data.id);
      pendingCalls.delete(data.id);
      if (data.error) reject(new Error(data.error));
      else resolve(data.result);
    }
  };

  // ---------- State (replaced immutably) ----------
  const isQuickCaptureWindow = new URLSearchParams(location.search).get('mode') === 'quick-capture';
  if (isQuickCaptureWindow) {
    document.documentElement.classList.add('quick-capture-window');
  }

  let state = {
    items: SEED.map(s => ({ ...DEFAULTS, ...s })),
    nav: 'inbox',
    typeFilter: 'all',
    search: '',
    sort: 'newest',
    layout: 'grid',
    selectedId: 'win-1',
    themeMode: 'system', // 'system' | 'normal' | 'dark'
    dark: true,
    captureType: 'note',
    stagedScreenshot: null, // { path, thumbnailUrl, dataUrl, dimensions, title }
    lightboxItemId: null,
    lastTrashedId: null,
    settings: {
      theme: 'system',
      closeToTray: true,
      startWithWindows: false,
      autoSaveOnPaste: true,
      hotkey: 'Ctrl+Shift+Space',
      keepFileCopy: false,
      dataFolder: '%LOCALAPPDATA%\\DeskInbox',
      version: '1.0.0'
    }
  };

  const $ = id => document.getElementById(id);
  const setState = patch => { state = { ...state, ...patch }; };
  const findItem = id => state.items.find(i => i.id === id);
  const updateItemLocal = (id, patch) => setState({ items: state.items.map(i => (i.id === id ? { ...i, ...patch, updatedAt: new Date().toISOString() } : i)) });
  const icon = (name, cls = 'ic') => `<svg class="${cls}"><use href="#${name}"/></svg>`;

  const escapeHtml = H.escapeHtml;
  const normalizeTag = H.normalizeTag;
  const safeDomain = H.safeDomain;
  const countWords = H.countWords;

  // ---------- Smooth 60fps Modal, Toast & FLIP Helpers ----------
  function isReducedMotion() {
    return document.documentElement.classList.contains('reduce-motion') ||
      !!(window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches);
  }

  function openModal(el) {
    if (!el) return;
    el.classList.remove('is-closing', 'hidden');
  }

  function closeModal(el, onClosed) {
    if (!el || el.classList.contains('hidden')) {
      if (onClosed) onClosed();
      return;
    }
    if (isReducedMotion()) {
      el.classList.remove('is-closing');
      el.classList.add('hidden');
      if (onClosed) onClosed();
      return;
    }
    el.classList.add('is-closing');
    setTimeout(() => {
      el.classList.remove('is-closing');
      el.classList.add('hidden');
      if (onClosed) onClosed();
    }, 150);
  }

  function flipStreamLayout(mutate) {
    const container = $('itemsContainer');
    if (!container || isReducedMotion() || typeof Element.prototype.animate !== 'function') {
      mutate();
      return;
    }
    // 1. Batch all layout reads (First)
    const firstRects = new Map();
    container.querySelectorAll('.card[data-id]').forEach(el => {
      firstRects.set(el.dataset.id, el.getBoundingClientRect());
    });
    // 2. Apply DOM mutation
    mutate();
    // 3. Batch all layout reads (Last) before any animation writes
    const animTargets = [];
    container.querySelectorAll('.card[data-id]').forEach(el => {
      const first = firstRects.get(el.dataset.id);
      if (!first) return;
      const last = el.getBoundingClientRect();
      const dx = first.left - last.left;
      const dy = first.top - last.top;
      if (Math.abs(dx) > 1 || Math.abs(dy) > 1) {
        animTargets.push({ el, dx, dy });
      }
    });
    // 4. Compositor-only Play (transform only)
    animTargets.forEach(({ el, dx, dy }) => {
      el.style.animation = 'none';
      el.animate(
        [
          { transform: `translate3d(${dx}px, ${dy}px, 0)` },
          { transform: 'translate3d(0, 0, 0)' }
        ],
        { duration: 240, easing: 'cubic-bezier(0.2, 0, 0, 1)' }
      );
    });
  }

  // ---------- Toast ----------
  let toastTimer = null;
  function dismissToast() {
    const el = $('winToastNotification');
    if (!el || el.classList.contains('hidden')) return;
    if (isReducedMotion()) {
      el.classList.add('hidden');
      return;
    }
    el.classList.add('is-closing');
    setTimeout(() => {
      el.classList.remove('is-closing');
      el.classList.add('hidden');
    }, 160);
  }

  function toast(title, msg, undoId = null) {
    if (!$('winToastTitle')) return;
    $('winToastTitle').textContent = title;
    $('winToastMessage').textContent = msg || '';
    setState({ lastTrashedId: undoId });
    $('toastUndoBtn').classList.toggle('hidden', !undoId);
    const el = $('winToastNotification');
    el.classList.remove('is-closing');
    el.classList.add('hidden');
    void el.offsetWidth;
    el.classList.remove('hidden');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(dismissToast, 4200);
  }

  // ---------- Persistence Sync ----------
  async function persistItemUpdate(id) {
    const it = findItem(id);
    if (!it || !isNativeHost()) return;
    try {
      await invokeNative('items_upsert', { item: it });
    } catch {
      // Handled optimistically
    }
  }

  async function reloadFromNative() {
    if (!isNativeHost()) return;
    try {
      const res = await invokeNative('app_bootstrap', {});
      if (!res) return;
      if (Array.isArray(res.items)) {
        const items = res.items.map(s => ({ ...DEFAULTS, ...s }));
        const selectedId = items.some(i => i.id === state.selectedId)
          ? state.selectedId
          : (items.find(i => !i.trashed && !i.archived)?.id || null);
        setState({ items, selectedId });
      }
      if (res.settings) {
        const mergedSettings = { ...state.settings, ...res.settings };
        setState({ settings: mergedSettings });
        syncSettingsUi(mergedSettings);
        if (mergedSettings.reducedMotion) {
          document.documentElement.classList.add('reduce-motion');
        }
        const forced = new URLSearchParams(location.search).get('theme');
        if (!forced) {
          applyThemeMode(mergedSettings.theme || 'system', false);
        }
      }
      renderAll();
    } catch {
      // Fallback to local state
    }
  }

  function updateAutoSaveIndicators(active) {
    const badges = document.querySelectorAll('.badge-auto-save');
    badges.forEach(b => {
      b.classList.toggle('badge-auto-save--disabled', !active);
      b.title = active ? 'Instant auto-save active (paste saves directly)' : 'Auto-save disabled (requires clicking Save)';
    });
  }

  function syncSettingsUi(cfg) {
    if ($('settingCloseToTrayChk')) $('settingCloseToTrayChk').checked = cfg.closeToTray !== false;
    if ($('settingStartWithWindowsChk')) $('settingStartWithWindowsChk').checked = !!cfg.startWithWindows;
    if ($('settingAutoSaveOnPasteChk')) $('settingAutoSaveOnPasteChk').checked = cfg.autoSaveOnPaste !== false;
    if ($('settingHotkeyInput')) $('settingHotkeyInput').value = cfg.hotkey || 'Ctrl+Shift+Space';
    if ($('settingDataFolderPath')) $('settingDataFolderPath').textContent = cfg.dataFolder || '%LOCALAPPDATA%\\DeskInbox';
    if ($('quickBarKeepCopyChk')) $('quickBarKeepCopyChk').checked = !!cfg.keepFileCopy;
    updateAutoSaveIndicators(cfg.autoSaveOnPaste !== false);
    if (cfg.version) {
      if ($('navAppVersion')) $('navAppVersion').textContent = `v${cfg.version}`;
      if ($('settingsVersionText')) $('settingsVersionText').textContent = `A universal “save it for later” inbox for Windows · Version ${cfg.version}`;
      if ($('settingsFooterCopyright')) $('settingsFooterCopyright').textContent = `© 2026 DeskInbox · v${cfg.version}`;
    }
  }

  async function saveSetting(key, value) {
    const next = { ...state.settings, [key]: value };
    setState({ settings: next });
    if (isNativeHost()) {
      try {
        await invokeNative('settings_update', { key, value });
      } catch (err) {
        toast('Settings error', err.message || 'Could not update setting');
      }
    }
  }

  // ---------- Selectors ----------
  function visibleItems() {
    const q = state.search.trim().toLowerCase();
    const filtered = state.items
      .filter(i => H.matchesRoute(i, state.nav))
      .filter(i => state.typeFilter === 'all' || i.type === state.typeFilter)
      .filter(i => H.matchesSearch(i, q));
    return H.sortItems(filtered, state.sort);
  }

  // ---------- Navigation counts & tags ----------
  function renderCounts() {
    const live = state.items.filter(i => !i.trashed);
    const inbox = live.filter(i => !i.archived);
    const counts = {
      badgeInbox: inbox.length,
      badgeStarred: inbox.filter(i => i.starred).length,
      badgeReminders: inbox.filter(i => i.reminder || i.reminderAt).length,
      badgeLinks: inbox.filter(i => i.type === 'link').length,
      badgeNotes: inbox.filter(i => i.type === 'note').length,
      badgeScreenshots: inbox.filter(i => i.type === 'screenshot').length,
      badgeFiles: inbox.filter(i => i.type === 'file').length,
      badgeTasks: inbox.filter(i => i.type === 'task').length,
      badgeArchive: live.filter(i => i.archived).length,
      badgeTrash: state.items.filter(i => i.trashed).length
    };
    Object.entries(counts).forEach(([id, n]) => {
      if ($(id)) $(id).textContent = n;
    });
  }

  function renderNavTags() {
    const inbox = state.items.filter(i => !i.trashed && !i.archived);
    const tagCounts = inbox.reduce((acc, i) => {
      (i.tags || []).forEach(t => { acc[t] = (acc[t] || 0) + 1; });
      return acc;
    }, {});
    $('navTagsList').innerHTML = Object.entries(tagCounts).map(([t, n]) => `
      <button class="nav-item ${state.nav === 'tag-' + t ? 'is-active' : ''}" data-tag="${escapeHtml(t)}">
        <span class="tag-dot" style="background:${TAG_COLORS[t] || '#2FB5A8'}"></span>
        <span class="nav-item__label">${escapeHtml(t.slice(1))}</span>
        <span class="nav-item__count">${n}</span>
      </button>`).join('');
  }

  function renderNavActive() {
    document.querySelectorAll('.nav-item[data-nav]').forEach(b => b.classList.toggle('is-active', b.dataset.nav === state.nav));
    const route = ROUTES[state.nav];
    const isTag = state.nav.startsWith('tag-');
    $('currentNavTitle').textContent = route ? route.title : (isTag ? state.nav.slice(4) : 'Inbox');
    $('pageSubtitle').textContent = route ? route.sub : 'Items with this tag.';
  }

  // ---------- Cards ----------
  function cardMeta(item) {
    const m = item.metadata || {};
    if (item.type === 'link') return escapeHtml(m.domain || safeDomain(item.url) || 'Web');
    if (item.type === 'note') return `${m.wordCount || countWords(item.content)} words`;
    if (item.type === 'screenshot') return escapeHtml(m.dimensions || 'Image');
    if (item.type === 'file') return `${escapeHtml(m.extension || 'File')} · ${escapeHtml(m.fileSize || '—')}`;
    if (item.type === 'task') return item.completed ? 'Completed' : (m.priority ? `${escapeHtml(m.priority)} priority` : 'Open');
    return '';
  }

  const relTime = iso => {
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return '';
    return d.toLocaleDateString([], { month: 'short', day: 'numeric' }) + ', ' + d.toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' });
  };

  function screenshotVisualHtml(item, heightStyle = '') {
    const m = item.metadata || {};
    const thumb = m.thumbnailUrl || (item.url && (item.url.startsWith('data:image/') || item.url.startsWith('https://screenshots.deskinbox.local/')) ? item.url : '');
    const styleAttr = heightStyle ? ` style="${heightStyle}"` : '';
    if (thumb) {
      return `<div class="card__shot card__shot--real" data-lightbox-id="${escapeHtml(item.id)}" title="Click to preview screenshot"${styleAttr}><img src="${escapeHtml(thumb)}" alt="${escapeHtml(item.title)}"></div>`;
    }
    return `<div class="card__shot"${styleAttr}></div>`;
  }

  function cardBody(item) {
    const title = `<h3 class="card__title ${item.type === 'task' && item.completed ? 'is-done' : ''}">${escapeHtml(item.title)}</h3>`;
    if (item.type === 'note') return `${title}<div class="card__code"><span class="clamp">${escapeHtml(item.content)}</span></div>`;
    if (item.type === 'screenshot') return `${screenshotVisualHtml(item)}${title}`;
    if (item.type === 'file') return `${title}<p class="card__body" style="font-family:var(--mono);font-size:11px">${escapeHtml(item.url || 'Local file')}</p>`;
    return `${title}<p class="card__body">${escapeHtml(item.content)}</p>`;
  }

  function cardHtml(item, idx = 0) {
    const t = TYPE[item.type] || TYPE.note;
    const lead = item.type === 'task'
      ? `<input type="checkbox" class="checkbox item-task-chk" data-id="${item.id}" ${item.completed ? 'checked' : ''} title="Mark complete">`
      : `<div class="type-tile ${t.cls}">${icon(t.icon)}</div>`;
    const reminderLabel = H.formatReminderDisplay(item);
    const reminder = reminderLabel && !item.trashed ? `<span class="chip chip--teal">${icon('i-clock', 'ic ic-xs')}${escapeHtml(reminderLabel)}</span>` : '';
    const tags = (item.tags || []).slice(0, 3).map(tg => `<span class="chip">${escapeHtml(tg)}</span>`).join('');
    const action = item.trashed
      ? `<button class="card__restore card-restore-btn" data-id="${item.id}">${icon('i-restore', 'ic ic-xs')}Restore</button>`
      : `<button class="card__star card-star-btn ${item.starred ? 'is-on' : ''}" data-id="${item.id}" title="${item.starred ? 'Unstar' : 'Star'}">${icon('i-star', item.starred ? 'ic ic-sm ic-fill' : 'ic ic-sm')}</button>`;

    return `
      <article class="card ${item.id === state.selectedId ? 'is-selected' : ''}" data-id="${item.id}" style="--i:${Math.min(idx, 8)}" tabindex="0">
        <div class="card__head">
          ${lead}
          <div class="card__meta">
            <div class="card__kind">${t.label}</div>
            <div class="card__sub">${cardMeta(item)} · ${relTime(item.createdAt)}</div>
          </div>
        </div>
        <div class="card__main">${cardBody(item)}</div>
        <div class="card__foot">
          <div class="card__tags">${reminder}${tags}</div>
          ${action}
        </div>
      </article>`;
  }

  function renderStream() {
    const list = visibleItems();
    const isTrash = state.nav === 'trash';
    const container = $('itemsContainer');

    $('itemsCountPill').textContent = list.length;
    $('statusItemsLoaded').textContent = `${list.length} ${list.length === 1 ? 'item' : 'items'}`;
    $('trashRecoveryBanner').classList.toggle('hidden', !isTrash || list.length === 0);
    $('emptyTrashBtn').classList.toggle('hidden', !isTrash);
    $('cmdPasteBtn').classList.toggle('hidden', isTrash);
    if ($('cmdPasteScreenshotBtn')) $('cmdPasteScreenshotBtn').classList.toggle('hidden', isTrash);
    $('filterPillsBar').classList.toggle('hidden', isTrash);
    $('emptyTitleText').textContent = isTrash ? 'Trash is empty' : (state.search ? 'No matches' : 'Nothing here yet');
    $('emptySubText').textContent = isTrash
      ? 'Deleted items appear here and can be restored anytime.'
      : (state.search ? `Nothing matches “${state.search}”. Try a different word or tag.` : 'Press Ctrl+N to capture a note, link, screenshot, file or task.');

    $('emptyNotice').classList.toggle('hidden', list.length > 0);
    container.className = state.layout === 'grid' ? 'grid' : 'list';
    container.innerHTML = list.map((it, idx) => cardHtml(it, idx)).join('');
  }

  // ---------- Inspector ----------
  function typePanel(item) {
    const m = item.metadata || {};
    if (item.type === 'link') return { html: `<div class="panel__title"><span>${icon('i-link', 'ic ic-sm')}Destination</span></div><div class="mono-box">${escapeHtml(item.url)}</div>`, label: 'Open in browser', icon: 'i-open' };
    if (item.type === 'file') return { html: `<div class="panel__title"><span>${icon('i-folder', 'ic ic-sm')}File location</span><span class="field-hint">${escapeHtml(m.fileSize || '')}</span></div><div class="mono-box">${escapeHtml(item.url || 'Local file')}</div>`, label: 'Open file', icon: 'i-open' };
    if (item.type === 'screenshot') return { html: `${screenshotVisualHtml(item, 'height:120px')}<div class="panel__title"><span>${icon('i-image', 'ic ic-sm')}Resolution</span><span class="field-hint">${escapeHtml(m.dimensions || '—')}</span></div>`, label: 'Open in Photos', icon: 'i-open' };
    if (item.type === 'task') {
      const pill = item.completed
        ? '<span class="status-pill" style="background:var(--emerald-soft);color:var(--emerald)">Completed</span>'
        : '<span class="status-pill" style="background:var(--accent-soft);color:var(--accent-text)">Open</span>';
      return { html: `<div class="panel__title"><span>${icon('i-task', 'ic ic-sm')}Status</span>${pill}</div>`, label: item.completed ? 'Mark as open' : 'Mark complete', icon: 'i-check' };
    }
    return { html: `<div class="panel__title"><span>${icon('i-note', 'ic ic-sm')}Snippet</span><span class="field-hint">${(item.content || '').length} characters</span></div>`, label: 'Copy text', icon: 'i-copy' };
  }

  function renderInspector() {
    const pane = $('winDetailInspector');
    const item = findItem(state.selectedId);
    if (!item) { pane.classList.add('hidden'); return; }
    pane.classList.remove('hidden');

    const t = TYPE[item.type] || TYPE.note;
    const badge = $('inspTypeTag');
    badge.className = `type-badge ${t.cls}`;
    badge.textContent = t.label;
    $('inspDateLabel').textContent = 'Saved ' + new Date(item.createdAt).toLocaleDateString([], { month: 'short', day: 'numeric', year: 'numeric' });

    $('inspRegularActions').classList.toggle('hidden', item.trashed);
    $('inspTrashActions').classList.toggle('hidden', !item.trashed);

    const star = $('inspStarBtn');
    star.classList.toggle('is-on', item.starred);
    star.title = item.starred ? 'Unstar' : 'Star';
    star.innerHTML = icon('i-star', item.starred ? 'ic ic-fill' : 'ic');
    $('inspArchiveBtn').title = item.archived ? 'Move to Inbox' : 'Archive';

    if (document.activeElement !== $('inspTitleInput')) $('inspTitleInput').value = item.title;
    if (document.activeElement !== $('inspContentArea')) $('inspContentArea').value = item.content;

    const panel = typePanel(item);
    $('inspTypeSpecificCard').innerHTML = panel.html;
    $('inspPrimaryActionLabel').textContent = item.trashed ? 'Restore to Inbox' : panel.label;
    $('inspPrimaryActionBtn').querySelector('use').setAttribute('href', '#' + (item.trashed ? 'i-restore' : panel.icon));

    const reminderLabel = H.formatReminderDisplay(item);
    $('inspActiveReminderText').innerHTML = reminderLabel
      ? `${icon('i-clock', 'ic ic-xs')}<span><strong>Scheduled</strong> · ${escapeHtml(reminderLabel)}</span>`
      : 'No reminder set';
    if ($('inspClearReminderBtn')) {
      $('inspClearReminderBtn').classList.toggle('hidden', !reminderLabel);
    }

    $('inspTagsChips').innerHTML = (item.tags || []).length
      ? item.tags.map(tg => `<button class="chip chip--remove" data-remove-tag="${escapeHtml(tg)}" title="Remove tag">${escapeHtml(tg)}${icon('i-close', 'ic ic-xs')}</button>`).join('')
      : '<span class="field-hint">No tags yet</span>';
  }

  function renderAll() {
    renderCounts();
    renderNavTags();
    renderNavActive();
    renderStream();
    renderInspector();
  }

  // ---------- Actions ----------
  function selectFirstVisible() {
    const list = visibleItems();
    setState({ selectedId: list.length ? list[0].id : null });
  }

  function selectCard(id) {
    if (!id || state.selectedId === id) {
      renderInspector();
      return;
    }
    setState({ selectedId: id });
    const box = $('itemsContainer');
    if (box) {
      box.querySelectorAll('.card').forEach(el => {
        el.classList.toggle('is-selected', el.dataset.id === id);
      });
    }
    renderInspector();
    if (!isReducedMotion()) {
      const body = document.querySelector('#winDetailInspector .inspector__body');
      if (body) {
        body.classList.remove('is-swapping');
        void body.offsetWidth;
        body.classList.add('is-swapping');
      }
    }
  }

  function goTo(route) {
    setState({ nav: route });
    selectFirstVisible();
    renderAll();
  }

  function toggleStar(id) {
    const it = findItem(id);
    if (!it) return;
    const nextStarred = !it.starred;
    updateItemLocal(id, { starred: nextStarred });
    persistItemUpdate(id);

    if (state.nav === 'starred') {
      selectFirstVisible();
      flipStreamLayout(() => renderAll());
    } else {
      renderCounts();
      renderInspector();
      const box = $('itemsContainer');
      const card = box && box.querySelector(`.card[data-id="${CSS.escape(id)}"]`);
      const starBtn = card && card.querySelector('.card-star-btn');
      if (starBtn) {
        starBtn.classList.toggle('is-on', nextStarred);
        starBtn.setAttribute('aria-label', nextStarred ? 'Unstar item' : 'Star item');
        starBtn.innerHTML = icon('i-star', nextStarred ? 'ic ic-sm ic-fill' : 'ic ic-sm');
        if (!isReducedMotion()) {
          starBtn.classList.remove('is-pop');
          void starBtn.offsetWidth;
          starBtn.classList.add('is-pop');
        }
      }
    }
    toast(nextStarred ? 'Added to Starred' : 'Removed from Starred', it.title);
  }

  function toggleTask(id, done) {
    const it = findItem(id);
    if (!it) return;
    updateItemLocal(id, { completed: done });
    persistItemUpdate(id);
    renderCounts();
    renderInspector();
    const box = $('itemsContainer');
    const card = box && box.querySelector(`.card[data-id="${CSS.escape(id)}"]`);
    if (card) {
      const chk = card.querySelector('.item-task-chk');
      if (chk) chk.checked = done;
      const titleEl = card.querySelector('.card__title');
      if (titleEl) titleEl.classList.toggle('is-done', done);
      const subEl = card.querySelector('.card__sub');
      if (subEl) subEl.textContent = done ? 'Completed' : 'Open task';
    }
    toast(done ? 'Task completed' : 'Task reopened', it.title);
  }

  function trashItem(id) {
    const it = findItem(id);
    if (!it) return;
    updateItemLocal(id, { trashed: true });
    persistItemUpdate(id);
    selectFirstVisible();
    flipStreamLayout(() => renderAll());
    toast('Moved to Trash', it.title, id);
  }

  function restoreItem(id) {
    const it = findItem(id);
    if (!it) return;
    updateItemLocal(id, { trashed: false });
    persistItemUpdate(id);
    if (state.nav === 'trash') selectFirstVisible(); else setState({ selectedId: id });
    flipStreamLayout(() => renderAll());
    toast('Restored to Inbox', it.title);
  }

  async function deleteForever(id) {
    const it = findItem(id);
    if (!it) return;
    setState({ items: state.items.filter(i => i.id !== id) });
    if (isNativeHost()) {
      try { await invokeNative('items_delete', { id }); } catch { /* ignore */ }
    }
    selectFirstVisible();
    flipStreamLayout(() => renderAll());
    toast('Deleted permanently', it.title);
  }

  function addTag(id, raw) {
    const it = findItem(id);
    const tag = normalizeTag(raw);
    if (!it || !tag || it.tags.includes(tag)) return false;
    updateItemLocal(id, { tags: [...it.tags, tag] });
    persistItemUpdate(id);
    renderAll();
    toast('Tag added', tag);
    return true;
  }

  async function primaryAction() {
    const it = findItem(state.selectedId);
    if (!it) return;
    if (it.trashed) return restoreItem(it.id);
    if (it.type === 'task') return toggleTask(it.id, !it.completed);
    if (it.type === 'link') {
      if (!H.isValidHttpUrl(it.url)) {
        toast('Blocked URL', 'Only http:// and https:// links can be opened.');
        return;
      }
      if (isNativeHost()) {
        try {
          await invokeNative('open_url', { url: it.url });
          return;
        } catch (err) {
          toast('Cannot open link', err.message);
          return;
        }
      }
      window.open(it.url, '_blank', 'noopener');
      return;
    }
    if (it.type === 'file' || it.type === 'screenshot') {
      const targetPath = (it.metadata && it.metadata.filePath) || it.url;
      if (isNativeHost() && targetPath && !String(targetPath).startsWith('data:')) {
        try {
          await invokeNative('open_file', { path: targetPath });
          return;
        } catch (err) {
          toast('File unavailable', err.message || 'File was not found on disk.');
          return;
        }
      }
      if (it.type === 'screenshot') {
        openLightbox(it.id);
        return;
      }
    }
    copyText(it.content || it.title);
    toast('Copied to clipboard', it.title);
  }

  function copyText(str) {
    if (isNativeHost()) {
      invokeNative('clipboard_write_text', { text: String(str || '') }).catch(() => fallbackCopy(str));
      return;
    }
    if (navigator.clipboard && navigator.clipboard.writeText) {
      navigator.clipboard.writeText(str).catch(() => fallbackCopy(str));
    } else {
      fallbackCopy(str);
    }
  }
  function fallbackCopy(text) {
    const t = document.createElement('textarea');
    t.value = text;
    t.style.cssText = 'position:fixed;left:-9999px';
    document.body.appendChild(t);
    t.select();
    try { document.execCommand('copy'); } catch (e) { /* clipboard unavailable */ }
    t.remove();
  }

  // ---------- Theme ----------
  function resolveDarkFromMode(mode) {
    if (mode === 'dark') return true;
    if (mode === 'normal' || mode === 'light') return false;
    return !!(window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches);
  }

  function applyThemeMode(mode, persist = true) {
    const normalizedMode = mode === 'light' ? 'normal' : mode;
    const dark = resolveDarkFromMode(normalizedMode);
    setState({ themeMode: normalizedMode, dark });
    document.documentElement.classList.toggle('dark', dark);
    if ($('themeSunIcon')) $('themeSunIcon').classList.toggle('hidden', !dark);
    if ($('themeMoonIcon')) $('themeMoonIcon').classList.toggle('hidden', dark);
    if ($('themeToggleBtn')) $('themeToggleBtn').title = dark ? 'Switch to light theme' : 'Switch to dark theme';

    if (normalizedMode === 'system' && $('radioSystem')) $('radioSystem').checked = true;
    else if (dark && $('radioDark')) $('radioDark').checked = true;
    else if (!dark && $('radioNormal')) $('radioNormal').checked = true;

    try { localStorage.setItem('deskinbox-theme', normalizedMode); } catch { /* ignore */ }
    if (persist) {
      saveSetting('theme', normalizedMode);
    }
  }

  function applyTheme(dark) {
    applyThemeMode(dark ? 'dark' : 'normal', true);
  }

  // ---------- Screenshot Paste, Capture & Lightbox ----------
  function readImageDimensions(src) {
    return new Promise(resolve => {
      if (!src) return resolve('1920 × 1080');
      const img = new Image();
      img.onload = () => resolve(`${img.naturalWidth || 1920} × ${img.naturalHeight || 1080}`);
      img.onerror = () => resolve('1920 × 1080');
      img.src = src;
    });
  }

  function setStagedScreenshot(shot) {
    setState({ stagedScreenshot: shot || null });
    const wrap = $('quickBarShotPreviewWrap');
    const img = $('quickBarShotPreviewImg');
    const dims = $('quickBarShotDimsBadge');
    const zone = $('quickBarScreenshotZone');
    if (!shot) {
      if (wrap) wrap.classList.add('hidden');
      if (img) img.removeAttribute('src');
      if (dims) dims.textContent = '';
      if (zone && state.captureType !== 'screenshot') zone.classList.add('hidden');
      return;
    }
    if (zone) zone.classList.remove('hidden');
    if (wrap) wrap.classList.remove('hidden');
    if (img) img.src = shot.thumbnailUrl || shot.dataUrl || '';
    if (dims) dims.textContent = shot.dimensions || '1920 × 1080';
    if ($('quickBarFilePathInput') && shot.path) {
      $('quickBarFilePathInput').value = shot.path;
    }
    if ($('quickBarTitleInput') && !$('quickBarTitleInput').value.trim()) {
      $('quickBarTitleInput').value = shot.title || `Screenshot ${new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })}`;
    }
  }

  function clearStagedScreenshot() {
    setStagedScreenshot(null);
    if ($('quickBarFilePathInput')) $('quickBarFilePathInput').value = '';
  }

  async function stageClipboardScreenshotIntoModal(quiet = false) {
    if (isNativeHost()) {
      try {
        const staged = await invokeNative('stage_clipboard_screenshot', {});
        if (staged && staged.hasImage) {
          setCaptureType('screenshot');
          setStagedScreenshot(staged);
          if (!quiet) toast('Screenshot ready', `${staged.dimensions || 'Clipboard image'} staged in Quick Capture`);
          return true;
        }
      } catch { /* ignore */ }
    }
    if (navigator.clipboard && navigator.clipboard.read) {
      try {
        const clipItems = await navigator.clipboard.read();
        for (const clipItem of clipItems) {
          const imgType = (clipItem.types || []).find(t => t.startsWith('image/'));
          if (imgType) {
            const blob = await clipItem.getType(imgType);
            const dataUrl = await blobToDataUrl(blob);
            const dimensions = await readImageDimensions(dataUrl);
            if (isNativeHost()) {
              const saved = await invokeNative('save_data_url_screenshot', { dataUrl, stageOnly: true });
              if (saved && saved.hasImage) {
                setCaptureType('screenshot');
                setStagedScreenshot(saved);
                if (!quiet) toast('Screenshot ready', `${saved.dimensions || dimensions} staged`);
                return true;
              }
            }
            const title = `Screenshot ${new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })}`;
            setCaptureType('screenshot');
            setStagedScreenshot({ hasImage: true, dataUrl, thumbnailUrl: dataUrl, dimensions, title });
            if (!quiet) toast('Screenshot ready', `${dimensions} staged in Quick Capture`);
            return true;
          }
        }
      } catch { /* clipboard read denied or no image */ }
    }
    if (!quiet) {
      toast('No image on clipboard', 'Press Win+Shift+S or PrintScreen first, or click Capture screen.');
    }
    return false;
  }

  function blobToDataUrl(blob) {
    return new Promise((resolve, reject) => {
      const r = new FileReader();
      r.onload = () => resolve(String(r.result || ''));
      r.onerror = reject;
      r.readAsDataURL(blob);
    });
  }

  async function saveDataUrlAsScreenshotItem(dataUrl, customTitle) {
    const dimensions = await readImageDimensions(dataUrl);
    if (isNativeHost()) {
      try {
        const created = await invokeNative('save_data_url_screenshot', {
          dataUrl,
          stageOnly: false,
          title: customTitle || ''
        });
        if (created && created.id) {
          setState({ items: [created, ...state.items.filter(i => i.id !== created.id)], selectedId: created.id, nav: state.nav === 'trash' ? 'inbox' : state.nav });
          flipStreamLayout(() => renderAll());
          toast('Screenshot pasted', created.title);
          return created;
        }
      } catch { /* fallback to local state */ }
    }
    const nowIso = new Date().toISOString();
    const title = (customTitle || `Screenshot ${new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit', second: '2-digit' })}`).slice(0, 300);
    const item = {
      ...DEFAULTS,
      id: 'shot-' + Date.now(),
      type: 'screenshot',
      title,
      content: `Captured screenshot (${dimensions})`,
      url: dataUrl,
      tags: ['#screenshot', '#inbox'],
      createdAt: nowIso,
      updatedAt: nowIso,
      metadata: {
        dimensions,
        thumbnailUrl: dataUrl,
        source: 'Clipboard Screenshot'
      }
    };
    setState({ items: [item, ...state.items], selectedId: item.id, nav: state.nav === 'trash' ? 'inbox' : state.nav });
    flipStreamLayout(() => renderAll());
    toast('Screenshot pasted', item.title);
    return item;
  }

  async function handlePasteScreenshot(inQuickCapture = false) {
    const autoSave = state.settings.autoSaveOnPaste !== false;
    if (inQuickCapture && !autoSave) {
      await stageClipboardScreenshotIntoModal(false);
      return;
    }

    let customTitle = null;
    let customContent = null;
    let customTags = null;
    if (inQuickCapture) {
      customTitle = $('quickBarTitleInput') ? $('quickBarTitleInput').value.trim() : null;
      customContent = $('quickBarContentInput') ? $('quickBarContentInput').value.trim() : null;
      if ($('quickBarTagsInput') && $('quickBarTagsInput').value.trim()) {
        customTags = $('quickBarTagsInput').value.split(',').map(normalizeTag).filter(Boolean);
      }
    }

    if (isNativeHost()) {
      try {
        const created = await invokeNative('paste_screenshot_from_clipboard', {
          title: customTitle,
          content: customContent,
          tags: customTags
        });
        if (created && created.id) {
          if (inQuickCapture) closeCapture();
          setState({ items: [created, ...state.items.filter(i => i.id !== created.id)], selectedId: created.id, nav: state.nav === 'trash' ? 'inbox' : state.nav });
          flipStreamLayout(() => renderAll());
          toast('Screenshot auto-saved', created.title);
          return;
        }
      } catch { /* fallback */ }
    }
    if (navigator.clipboard && navigator.clipboard.read) {
      try {
        const clipItems = await navigator.clipboard.read();
        for (const clipItem of clipItems) {
          const imgType = (clipItem.types || []).find(t => t.startsWith('image/'));
          if (imgType) {
            const blob = await clipItem.getType(imgType);
            const dataUrl = await blobToDataUrl(blob);
            const item = await saveDataUrlAsScreenshotItem(dataUrl, customTitle);
            if (inQuickCapture) closeCapture();
            toast('Screenshot auto-saved', item ? item.title : 'Saved to Inbox');
            return;
          }
        }
      } catch { /* fallback */ }
    }
    // No clipboard image detected: open Quick Capture on the Screenshot tab so user can press Ctrl+V or Capture screen
    if (!inQuickCapture) {
      openCapture('screenshot');
    }
    toast('No screenshot on clipboard', 'Press Win+Shift+S first or click Capture screen.');
  }

  function generateSyntheticScreenDataUrl() {
    const c = document.createElement('canvas');
    c.width = 1280;
    c.height = 720;
    const ctx = c.getContext('2d');
    const g = ctx.createLinearGradient(0, 0, 1280, 720);
    g.addColorStop(0, '#0f172a');
    g.addColorStop(0.55, '#1e1b4b');
    g.addColorStop(1, '#111827');
    ctx.fillStyle = g;
    ctx.fillRect(0, 0, 1280, 720);
    ctx.fillStyle = 'rgba(99, 102, 241, 0.22)';
    ctx.fillRect(90, 80, 1100, 560);
    ctx.strokeStyle = 'rgba(129, 140, 248, 0.5)';
    ctx.lineWidth = 2;
    ctx.strokeRect(90, 80, 1100, 560);
    ctx.fillStyle = '#e2e8f0';
    ctx.font = '600 32px "Segoe UI", sans-serif';
    ctx.fillText('DeskInbox Screen Capture', 140, 165);
    ctx.fillStyle = '#94a3b8';
    ctx.font = '400 20px "Cascadia Code", monospace';
    ctx.fillText(`Captured ${new Date().toLocaleString()} · 1920 × 1080`, 140, 210);
    return c.toDataURL('image/png');
  }

  async function handleCaptureScreen(inQuickCapture = false) {
    const autoSave = state.settings.autoSaveOnPaste !== false;
    const stageOnly = inQuickCapture && !autoSave;
    let customTitle = inQuickCapture && $('quickBarTitleInput') ? $('quickBarTitleInput').value.trim() : null;

    if (isNativeHost()) {
      try {
        const res = await invokeNative('capture_screen_now', { stageOnly, title: customTitle });
        if (stageOnly && res && res.hasImage) {
          setCaptureType('screenshot');
          setStagedScreenshot(res);
          toast('Screen captured', `${res.dimensions || 'Screen'} ready to save`);
          return;
        }
        if (res && res.id) {
          if (inQuickCapture) closeCapture();
          setState({ items: [res, ...state.items.filter(i => i.id !== res.id)], selectedId: res.id, nav: state.nav === 'trash' ? 'inbox' : state.nav });
          flipStreamLayout(() => renderAll());
          toast('Screen captured & auto-saved', res.title);
          return;
        }
      } catch (err) {
        toast('Screen capture failed', err.message || 'Could not capture screen');
        return;
      }
    }
    const dataUrl = generateSyntheticScreenDataUrl();
    const title = customTitle || `Screen Capture ${new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })}`;
    if (stageOnly) {
      setCaptureType('screenshot');
      setStagedScreenshot({ hasImage: true, dataUrl, thumbnailUrl: dataUrl, dimensions: '1920 × 1080', title });
      toast('Screen captured', '1920 × 1080 preview staged');
    } else {
      const created = await saveDataUrlAsScreenshotItem(dataUrl, title);
      if (inQuickCapture) closeCapture();
      toast('Screen captured & auto-saved', created ? created.title : title);
    }
  }

  function openLightbox(itemId) {
    const it = findItem(itemId);
    if (!it || it.type !== 'screenshot') return;
    setState({ lightboxItemId: it.id });
    const m = it.metadata || {};
    const src = m.thumbnailUrl || (typeof it.url === 'string' && (it.url.startsWith('data:image/') || it.url.startsWith('https://screenshots.deskinbox.local/')) ? it.url : '');
    if ($('shotLightboxTitle')) $('shotLightboxTitle').textContent = it.title || 'Screenshot';
    if ($('shotLightboxDims')) $('shotLightboxDims').textContent = m.dimensions || '1920 × 1080';
    const img = $('shotLightboxImg');
    if (img) {
      if (src) {
        img.src = src;
        img.classList.remove('hidden');
      } else {
        img.src = generateSyntheticScreenDataUrl();
        img.classList.remove('hidden');
      }
    }
    openModal($('shotLightboxModal'));
  }

  function closeLightbox() {
    closeModal($('shotLightboxModal'), () => {
      setState({ lightboxItemId: null });
      if ($('shotLightboxImg')) $('shotLightboxImg').removeAttribute('src');
    });
  }

  async function copyLightboxImage() {
    const it = findItem(state.lightboxItemId);
    if (!it) return;
    const m = it.metadata || {};
    const filePath = m.filePath || it.url || '';
    const imgSrc = ($('shotLightboxImg') && $('shotLightboxImg').src) || '';
    if (isNativeHost()) {
      try {
        await invokeNative('clipboard_copy_image', {
          path: filePath && !filePath.startsWith('data:') ? filePath : '',
          dataUrl: imgSrc.startsWith('data:image/') ? imgSrc : ''
        });
        toast('Image copied', 'Screenshot copied to Windows clipboard');
        return;
      } catch { /* fallback */ }
    }
    copyText(it.title);
    toast('Copied to clipboard', it.title);
  }

  // ---------- Quick capture ----------
  function openCapture(initialTab) {
    const tab = typeof initialTab === 'string' && initialTab ? initialTab : state.captureType || 'note';
    setCaptureType(tab);
    openModal($('quickBarModal'));
    if (tab === 'screenshot') {
      stageClipboardScreenshotIntoModal(true);
    }
    setTimeout(() => $('quickBarTitleInput').focus(), 30);
  }
  function closeCapture() {
    if (isQuickCaptureWindow && isNativeHost()) {
      invokeNative('window_close_quick_capture', {});
      return;
    }
    closeModal($('quickBarModal'), () => {
      clearStagedScreenshot();
      ['quickBarTitleInput', 'quickBarContentInput', 'quickBarTagsInput', 'quickBarReminderSelect', 'quickBarFilePathInput'].forEach(id => {
        if ($(id)) $(id).value = '';
      });
    });
  }
  function setCaptureType(type) {
    setState({ captureType: type });
    document.querySelectorAll('.capture-tab').forEach(b => b.classList.toggle('active', b.dataset.quickTab === type));
    if ($('quickBarScreenshotZone')) {
      $('quickBarScreenshotZone').classList.toggle('hidden', type !== 'screenshot' && !state.stagedScreenshot);
    }
    if ($('quickBarFileRow')) {
      $('quickBarFileRow').classList.toggle('hidden', type !== 'file' && type !== 'screenshot');
    }
  }

  async function saveCapture() {
    const rawTitle = $('quickBarTitleInput').value.trim();
    const filePath = $('quickBarFilePathInput') ? $('quickBarFilePathInput').value.trim() : '';
    const keepCopy = $('quickBarKeepCopyChk') ? $('quickBarKeepCopyChk').checked : false;

    if ((state.captureType === 'file' || state.captureType === 'screenshot') && filePath && isNativeHost()) {
      try {
        const created = await invokeNative('capture_file_item', {
          path: filePath,
          title: rawTitle,
          content: $('quickBarContentInput').value.trim(),
          tags: $('quickBarTagsInput').value.split(',').map(normalizeTag).filter(Boolean),
          reminderPreset: $('quickBarReminderSelect').value || null,
          keepCopy
        });
        if (created) {
          setState({ items: [created, ...state.items], selectedId: created.id, nav: state.nav === 'trash' ? 'inbox' : state.nav });
          closeCapture();
          flipStreamLayout(() => renderAll());
          toast('Saved to DeskInbox', created.title);
          return;
        }
      } catch (err) {
        toast('Could not save file', err.message);
        return;
      }
    }

    const staged = state.stagedScreenshot;
    const title = (rawTitle || (staged && staged.title) || 'Untitled').slice(0, 300);
    const isUrl = H.isValidHttpUrl(title);
    const type = staged ? 'screenshot' : (isUrl && state.captureType === 'note' ? 'link' : state.captureType);
    const tags = $('quickBarTagsInput').value.split(',').map(normalizeTag).filter(Boolean);
    const rem = H.computeReminder($('quickBarReminderSelect').value);
    const nowIso = new Date().toISOString();

    const defaultTags = type === 'screenshot' ? ['#screenshot', '#inbox'] : ['#inbox'];
    const metadata = type === 'screenshot'
      ? {
          dimensions: (staged && staged.dimensions) || '1920 × 1080',
          thumbnailUrl: (staged && (staged.thumbnailUrl || staged.dataUrl)) || '',
          filePath: (staged && staged.path) || filePath || '',
          source: 'Quick Capture'
        }
      : (isUrl ? { domain: safeDomain(title) } : { source: 'Quick Capture' });

    const item = {
      ...DEFAULTS,
      id: 'win-' + Date.now(),
      type,
      title,
      content: ($('quickBarContentInput').value.trim() || (type === 'screenshot' ? `Captured screenshot (${metadata.dimensions})` : '')).slice(0, 20000),
      url: isUrl ? title : ((staged && (staged.path || staged.dataUrl)) || filePath),
      tags: tags.length ? [...new Set(tags)] : defaultTags,
      createdAt: nowIso,
      updatedAt: nowIso,
      reminder: rem ? rem.label : null,
      reminderAt: rem ? rem.reminderAt : null,
      metadata
    };

    setState({ items: [item, ...state.items], selectedId: item.id, nav: state.nav === 'trash' ? 'inbox' : state.nav });
    if (isNativeHost()) {
      try { await invokeNative('items_upsert', { item }); } catch { /* ignore */ }
    }
    closeCapture();
    flipStreamLayout(() => renderAll());
    toast('Saved to DeskInbox', item.title);
  }

  // ---------- Clipboard Paste ----------
  async function handlePasteClipboard() {
    if (isNativeHost()) {
      try {
        const created = await invokeNative('paste_from_clipboard', {});
        if (created) {
          setState({ items: [created, ...state.items.filter(i => i.id !== created.id)], selectedId: created.id });
          flipStreamLayout(() => renderAll());
          toast(created.type === 'screenshot' ? 'Screenshot pasted' : 'Pasted to Inbox', created.title);
          return;
        }
      } catch {
        // Fallback to web clipboard
      }
    }

    if (navigator.clipboard && navigator.clipboard.read) {
      try {
        const clipItems = await navigator.clipboard.read();
        for (const clipItem of clipItems) {
          const imgType = (clipItem.types || []).find(t => t.startsWith('image/'));
          if (imgType) {
            const blob = await clipItem.getType(imgType);
            const dataUrl = await blobToDataUrl(blob);
            await saveDataUrlAsScreenshotItem(dataUrl);
            return;
          }
        }
      } catch { /* fallback to text */ }
    }

    let text = '';
    try { text = (await navigator.clipboard.readText()).trim(); } catch { text = ''; }
    const value = text || 'https://www.deskinbox.online';
    const isUrl = H.isValidHttpUrl(value);
    const nowIso = new Date().toISOString();
    const item = {
      ...DEFAULTS,
      id: 'paste-' + Date.now(),
      type: isUrl ? 'link' : 'note',
      title: isUrl ? (safeDomain(value) || value) : value.split('\n')[0].slice(0, 80),
      content: value.slice(0, 20000),
      url: isUrl ? value : '',
      tags: ['#inbox'],
      createdAt: nowIso,
      updatedAt: nowIso,
      metadata: isUrl ? { domain: safeDomain(value) } : { wordCount: countWords(value) }
    };
    setState({ items: [item, ...state.items], selectedId: item.id });
    if (isNativeHost()) {
      try { await invokeNative('items_upsert', { item }); } catch { /* ignore */ }
    }
    flipStreamLayout(() => renderAll());
    toast('Pasted to Inbox', item.title);
  }

  // ---------- Autosave ----------
  let saveTimer = null;
  function autosave(field, value) {
    if (!state.selectedId) return;
    const bounded = field === 'title' ? String(value || '').slice(0, 300) : String(value || '').slice(0, 20000);
    updateItemLocal(state.selectedId, { [field]: bounded });
    $('inspAutosaveIndicator').textContent = 'Saving…';
    clearTimeout(saveTimer);
    const targetId = state.selectedId;
    saveTimer = setTimeout(() => {
      persistItemUpdate(targetId);
      $('inspAutosaveIndicator').textContent = 'Saved';
      const box = $('itemsContainer');
      const card = box && box.querySelector(`.card[data-id="${CSS.escape(targetId)}"]`);
      const it = findItem(targetId);
      if (card && it) {
        if (field === 'title') {
          const tEl = card.querySelector('.card__title');
          if (tEl) tEl.textContent = it.title;
        } else if (field === 'content') {
          const bEl = card.querySelector('.card__body') || card.querySelector('.card__code .clamp');
          if (bEl) bEl.textContent = it.content;
        }
      }
    }, 250);
  }

  // ---------- Event bindings ----------
  function bind() {
    document.querySelectorAll('.nav-item[data-nav]').forEach(b => b.addEventListener('click', () => goTo(b.dataset.nav)));
    $('navTagsList').addEventListener('click', e => {
      const b = e.target.closest('[data-tag]');
      if (b) goTo('tag-' + b.dataset.tag);
    });

    $('itemsContainer').addEventListener('click', e => {
      const star = e.target.closest('.card-star-btn');
      const restore = e.target.closest('.card-restore-btn');
      const shotThumb = e.target.closest('[data-lightbox-id]');
      if (star) return toggleStar(star.dataset.id);
      if (restore) return restoreItem(restore.dataset.id);
      if (e.target.closest('.item-task-chk')) return;
      const card = e.target.closest('.card');
      if (card) selectCard(card.dataset.id);
      if (shotThumb && e.detail >= 2) {
        openLightbox(shotThumb.dataset.lightboxId);
      }
    });
    $('itemsContainer').addEventListener('change', e => {
      if (e.target.classList.contains('item-task-chk')) toggleTask(e.target.dataset.id, e.target.checked);
    });
    $('itemsContainer').addEventListener('keydown', e => {
      const card = e.target.closest('.card');
      if (card && (e.key === 'Enter' || e.key === ' ') && e.target === card) {
        e.preventDefault();
        selectCard(card.dataset.id);
      }
    });

    if ($('inspTypeSpecificCard')) {
      $('inspTypeSpecificCard').addEventListener('click', e => {
        const shotThumb = e.target.closest('[data-lightbox-id]');
        if (shotThumb) openLightbox(shotThumb.dataset.lightboxId);
      });
    }

    document.querySelectorAll('.type-pill').forEach(p => p.addEventListener('click', () => {
      document.querySelectorAll('.type-pill').forEach(x => x.classList.toggle('is-active', x === p));
      setState({ typeFilter: p.dataset.typeFilter });
      renderStream();
    }));

    $('winSearchInput').addEventListener('input', e => { setState({ search: e.target.value.slice(0, 200) }); renderStream(); });
    $('winSortSelect').addEventListener('change', e => { setState({ sort: e.target.value }); flipStreamLayout(() => renderStream()); });

    const setLayout = layout => {
      if (state.layout === layout) return;
      setState({ layout });
      $('viewGridModeBtn').classList.toggle('is-active', layout === 'grid');
      $('viewListModeBtn').classList.toggle('is-active', layout === 'list');
      flipStreamLayout(() => renderStream());
    };
    $('viewGridModeBtn').addEventListener('click', () => setLayout('grid'));
    $('viewListModeBtn').addEventListener('click', () => setLayout('list'));

    $('inspTitleInput').addEventListener('input', e => autosave('title', e.target.value));
    $('inspContentArea').addEventListener('input', e => autosave('content', e.target.value));
    $('inspStarBtn').addEventListener('click', () => toggleStar(state.selectedId));
    $('inspCopyBtn').addEventListener('click', () => {
      const it = findItem(state.selectedId);
      if (!it) return;
      copyText(it.url || `${it.title}\n${it.content}`);
      toast('Copied to clipboard', it.title);
    });
    $('inspArchiveBtn').addEventListener('click', () => {
      const it = findItem(state.selectedId);
      if (!it) return;
      updateItemLocal(it.id, { archived: !it.archived });
      persistItemUpdate(it.id);
      selectFirstVisible();
      flipStreamLayout(() => renderAll());
      toast(it.archived ? 'Moved to Inbox' : 'Archived', it.title);
    });
    $('inspDeleteBtn').addEventListener('click', () => state.selectedId && trashItem(state.selectedId));
    $('inspRestoreBtn').addEventListener('click', () => state.selectedId && restoreItem(state.selectedId));
    $('inspPermanentDeleteBtn').addEventListener('click', () => state.selectedId && deleteForever(state.selectedId));
    $('inspPrimaryActionBtn').addEventListener('click', primaryAction);

    $('inspTagsChips').addEventListener('click', e => {
      const chip = e.target.closest('[data-remove-tag]');
      const it = findItem(state.selectedId);
      if (!chip || !it) return;
      const tag = chip.dataset.removeTag;
      updateItemLocal(it.id, { tags: it.tags.filter(t => t !== tag) });
      persistItemUpdate(it.id);
      renderAll();
      toast('Tag removed', tag);
    });
    const submitTag = () => { if (addTag(state.selectedId, $('inspAddTagInput').value)) $('inspAddTagInput').value = ''; };
    $('inspAddTagSubmitBtn').addEventListener('click', submitTag);
    $('inspAddTagInput').addEventListener('keydown', e => { if (e.key === 'Enter') submitTag(); });

    document.querySelectorAll('[data-quick-remind]').forEach(b => b.addEventListener('click', () => {
      const it = findItem(state.selectedId);
      if (!it) return;
      const rem = H.computeReminder(b.dataset.quickRemind);
      if (!rem) return;
      updateItemLocal(it.id, { reminder: rem.label, reminderAt: rem.reminderAt });
      persistItemUpdate(it.id);
      renderAll();
      toast('Reminder set', `${it.title} · ${rem.label}`);
    }));

    if ($('inspClearReminderBtn')) {
      $('inspClearReminderBtn').addEventListener('click', () => {
        const it = findItem(state.selectedId);
        if (!it) return;
        updateItemLocal(it.id, { reminder: null, reminderAt: null });
        persistItemUpdate(it.id);
        renderAll();
        toast('Reminder cleared', it.title);
      });
    }

    $('triggerTestReminderToastBtn').addEventListener('click', () => {
      const it = findItem(state.selectedId);
      const title = it ? it.title : 'You have something saved for later';
      toast('Reminder', title);
      if (isNativeHost()) {
        invokeNative('trigger_test_toast', { itemId: it ? it.id : '', title }).catch(() => {});
      }
    });

    $('emptyTrashBtn').addEventListener('click', async () => {
      const n = state.items.filter(i => i.trashed).length;
      if (!n) return;
      setState({ items: state.items.filter(i => !i.trashed), selectedId: null });
      if (isNativeHost()) {
        try { await invokeNative('items_empty_trash', {}); } catch { /* ignore */ }
      }
      renderAll();
      toast('Trash emptied', `${n} ${n === 1 ? 'item' : 'items'} removed permanently`);
    });

    $('cmdPasteBtn').addEventListener('click', handlePasteClipboard);
    if ($('cmdPasteScreenshotBtn')) {
      $('cmdPasteScreenshotBtn').addEventListener('click', () => handlePasteScreenshot(false));
    }

    $('navNewBtn').addEventListener('click', () => openCapture('note'));
    $('quickBarCancelBtn').addEventListener('click', closeCapture);
    $('quickBarSaveBtn').addEventListener('click', saveCapture);
    $('quickBarTitleInput').addEventListener('keydown', e => { if (e.key === 'Enter') saveCapture(); });
    $('quickBarModal').addEventListener('mousedown', e => { if (e.target === $('quickBarModal')) closeCapture(); });
    document.querySelectorAll('.capture-tab').forEach(b => b.addEventListener('click', () => {
      const tab = b.dataset.quickTab;
      setCaptureType(tab);
      if (tab === 'screenshot' && !state.stagedScreenshot) {
        stageClipboardScreenshotIntoModal(true);
      }
    }));

    if ($('quickBarPasteShotBtn')) {
      $('quickBarPasteShotBtn').addEventListener('click', () => handlePasteScreenshot(true));
    }
    if ($('quickBarCaptureScreenBtn')) {
      $('quickBarCaptureScreenBtn').addEventListener('click', () => handleCaptureScreen(true));
    }
    if ($('quickBarClearShotBtn')) {
      $('quickBarClearShotBtn').addEventListener('click', clearStagedScreenshot);
    }

    if ($('shotLightboxCloseBtn')) {
      $('shotLightboxCloseBtn').addEventListener('click', closeLightbox);
    }
    if ($('shotLightboxCopyBtn')) {
      $('shotLightboxCopyBtn').addEventListener('click', copyLightboxImage);
    }
    if ($('shotLightboxModal')) {
      $('shotLightboxModal').addEventListener('mousedown', e => {
        if (e.target === $('shotLightboxModal')) closeLightbox();
      });
    }

    if ($('quickBarBrowseFileBtn')) {
      $('quickBarBrowseFileBtn').addEventListener('click', async () => {
        if (!isNativeHost()) return;
        try {
          const picked = await invokeNative('dialog_pick_file', { type: state.captureType });
          if (picked && picked.path) {
            $('quickBarFilePathInput').value = picked.path;
            if (!$('quickBarTitleInput').value.trim()) {
              $('quickBarTitleInput').value = picked.name || picked.path.split(/[\\/]/).pop();
            }
          }
        } catch { /* ignore */ }
      });
    }

    const settings = $('settingsDialogModal');
    const openSettings = () => openModal(settings);
    const closeSettings = () => closeModal(settings);
    $('openSettingsNavBtn').addEventListener('click', openSettings);
    $('closeSettingsDialogBtn').addEventListener('click', closeSettings);
    $('closeSettingsDialogFooterBtn').addEventListener('click', closeSettings);
    settings.addEventListener('mousedown', e => { if (e.target === settings) closeSettings(); });

    $('themeToggleBtn').addEventListener('click', () => applyTheme(!state.dark));
    document.querySelectorAll('input[name="appThemeRadio"]').forEach(r => r.addEventListener('change', e => applyThemeMode(e.target.value, true)));

    if ($('settingCloseToTrayChk')) {
      $('settingCloseToTrayChk').addEventListener('change', e => {
        saveSetting('closeToTray', e.target.checked);
        toast('Settings saved', e.target.checked ? 'Close button hides to system tray' : 'Close button exits DeskInbox');
      });
    }
    if ($('settingAutoSaveOnPasteChk')) {
      $('settingAutoSaveOnPasteChk').addEventListener('change', e => {
        const val = e.target.checked;
        saveSetting('autoSaveOnPaste', val ? 'true' : 'false');
        setState({ settings: { ...state.settings, autoSaveOnPaste: val } });
        try { localStorage.setItem('deskinbox-autosave', val ? 'true' : 'false'); } catch { /* ignore */ }
        updateAutoSaveIndicators(val);
        toast('Settings saved', val ? 'Instant auto-save enabled' : 'Instant auto-save disabled');
      });
    }
    if ($('settingStartWithWindowsChk')) {
      $('settingStartWithWindowsChk').addEventListener('change', e => {
        saveSetting('startWithWindows', e.target.checked);
        toast('Startup updated', e.target.checked ? 'DeskInbox will start with Windows' : 'Startup disabled');
      });
    }
    if ($('settingHotkeyInput')) {
      $('settingHotkeyInput').addEventListener('keydown', e => {
        e.preventDefault();
        if (['Control', 'Shift', 'Alt', 'Meta'].includes(e.key)) return;
        const parts = [];
        if (e.ctrlKey) parts.push('Ctrl');
        if (e.altKey) parts.push('Alt');
        if (e.shiftKey) parts.push('Shift');
        if (!parts.length) parts.push('Ctrl', 'Shift');
        const keyName = e.code === 'Space' ? 'Space' : (e.key.length === 1 ? e.key.toUpperCase() : e.key);
        const combo = [...parts, keyName].join('+');
        $('settingHotkeyInput').value = combo;
        saveSetting('hotkey', combo);
        toast('Hotkey updated', combo);
      });
    }
    if ($('settingHotkeyResetBtn')) {
      $('settingHotkeyResetBtn').addEventListener('click', () => {
        $('settingHotkeyInput').value = 'Ctrl+Shift+Space';
        saveSetting('hotkey', 'Ctrl+Shift+Space');
        toast('Hotkey reset', 'Ctrl+Shift+Space');
      });
    }
    if ($('openDataFolderBtn')) {
      $('openDataFolderBtn').addEventListener('click', () => {
        if (isNativeHost()) invokeNative('open_data_folder', {});
      });
    }
    if ($('exportJsonBtn')) {
      $('exportJsonBtn').addEventListener('click', async () => {
        if (isNativeHost()) {
          try {
            const res = await invokeNative('backup_export_json', {});
            if (res && res.path) toast('Backup exported', res.path);
          } catch (err) {
            toast('Export failed', err.message);
          }
          return;
        }
        const blob = new Blob([JSON.stringify({ version: 2, exportedAt: new Date().toISOString(), items: state.items }, null, 2)], { type: 'application/json' });
        const a = document.createElement('a');
        a.href = URL.createObjectURL(blob);
        a.download = `deskinbox-backup-${new Date().toISOString().slice(0, 10)}.json`;
        a.click();
        toast('Backup exported', a.download);
      });
    }
    if ($('importJsonBtn')) {
      $('importJsonBtn').addEventListener('click', async () => {
        if (isNativeHost()) {
          try {
            const res = await invokeNative('backup_import_json', {});
            if (res && typeof res.imported === 'number') {
              await reloadFromNative();
              toast('Backup imported', `${res.imported} items restored`);
            }
          } catch (err) {
            toast('Import failed', err.message);
          }
        }
      });
    }

    document.querySelectorAll('[data-external-link]').forEach(a => {
      a.addEventListener('click', e => {
        const url = a.dataset.externalLink;
        if (isNativeHost() && H.isValidHttpUrl(url)) {
          e.preventDefault();
          invokeNative('open_url', { url });
        }
      });
    });

    $('closeWinToastBtn').addEventListener('click', dismissToast);
    $('toastUndoBtn').addEventListener('click', () => {
      if (state.lastTrashedId) restoreItem(state.lastTrashedId);
    });

    const inlineBox = $('inlineTagContainer');
    const inlineInp = $('inlineTagNavInput');
    $('addTagNavBtn').addEventListener('click', () => {
      inlineBox.classList.toggle('hidden');
      if (!inlineBox.classList.contains('hidden')) inlineInp.focus();
    });
    inlineInp.addEventListener('keydown', e => {
      if (e.key === 'Enter') { addTag(state.selectedId, inlineInp.value); inlineInp.value = ''; inlineBox.classList.add('hidden'); }
      if (e.key === 'Escape') inlineBox.classList.add('hidden');
    });

    // Titlebar controls & dragging
    $('winMinBtn').addEventListener('click', () => {
      if (isNativeHost()) invokeNative('window_minimize', {});
      else toast('Minimized', 'DeskInbox keeps running in the system tray.');
    });
    $('winMaxBtn').addEventListener('click', () => {
      if (isNativeHost()) invokeNative('window_toggle_maximize', {});
      else toast('Window', 'Maximized');
    });
    $('winCloseBtn').addEventListener('click', () => {
      if (isNativeHost()) invokeNative('window_close', {});
      else toast('Still running', 'DeskInbox is available from the system tray.');
    });

    // Drag & double-click on custom titlebar
    const titlebar = $('winTitlebar');
    if (titlebar) {
      titlebar.addEventListener('mousedown', e => {
        if (e.button !== 0) return;
        if (e.target.closest('button, input, label, a, select')) return;
        if (isNativeHost() && e.detail === 1) {
          invokeNative('window_start_dragging', {});
        }
      });
      titlebar.addEventListener('dblclick', e => {
        if (e.target.closest('button, input, label, a, select')) return;
        if (isNativeHost()) invokeNative('window_toggle_maximize', {});
      });
    }

    // HTML5 Drag & Drop Visual Feedback + Fallback
    let dragDepth = 0;
    window.addEventListener('dragenter', e => {
      if (e.dataTransfer && Array.from(e.dataTransfer.types || []).includes('Files')) {
        e.preventDefault();
        dragDepth++;
        if ($('fileDropOverlay')) $('fileDropOverlay').classList.remove('hidden');
      }
    });
    window.addEventListener('dragover', e => {
      if (e.dataTransfer && Array.from(e.dataTransfer.types || []).includes('Files')) {
        e.preventDefault();
      }
    });
    window.addEventListener('dragleave', () => {
      dragDepth = Math.max(0, dragDepth - 1);
      if (dragDepth === 0 && $('fileDropOverlay')) $('fileDropOverlay').classList.add('hidden');
    });
    window.addEventListener('drop', async e => {
      dragDepth = 0;
      if ($('fileDropOverlay')) $('fileDropOverlay').classList.add('hidden');
      if (!e.dataTransfer || !e.dataTransfer.files || !e.dataTransfer.files.length) return;
      e.preventDefault();
      // If not handled by native OS drop hook, create items from FileList metadata
      if (!isNativeHost()) {
        for (const f of Array.from(e.dataTransfer.files)) {
          if (f.type && f.type.startsWith('image/')) {
            const dataUrl = await blobToDataUrl(f);
            await saveDataUrlAsScreenshotItem(dataUrl, f.name);
            continue;
          }
          const ext = (f.name.split('.').pop() || 'FILE').toUpperCase();
          const nowIso = new Date().toISOString();
          const item = {
            ...DEFAULTS,
            id: 'file-' + Date.now() + '-' + Math.random().toString(36).slice(2, 6),
            type: 'file',
            title: f.name.slice(0, 300),
            content: `Pinned local file (${H.formatFileSize(f.size)})`,
            url: f.name,
            tags: ['#files'],
            createdAt: nowIso,
            updatedAt: nowIso,
            metadata: { fileSize: H.formatFileSize(f.size), extension: ext }
          };
          setState({ items: [item, ...state.items], selectedId: item.id });
        }
        flipStreamLayout(() => renderAll());
        toast('File added', `${e.dataTransfer.files.length} file(s) added to Inbox`);
      }
    });

    // Global image paste handler (works inside inputs/modals and on main canvas)
    window.addEventListener('paste', async e => {
      const cd = e.clipboardData;
      if (!cd || !cd.items) return;
      const imgItem = Array.from(cd.items).find(it => it.type && it.type.startsWith('image/'));
      if (!imgItem) return;
      const file = imgItem.getAsFile();
      if (!file) return;
      e.preventDefault();
      const dataUrl = await blobToDataUrl(file);
      const dimensions = await readImageDimensions(dataUrl);
      const quickBarOpen = $('quickBarModal') && !$('quickBarModal').classList.contains('hidden');
      const autoSave = state.settings.autoSaveOnPaste !== false;

      if (autoSave) {
        let customTitle = null;
        let customContent = null;
        let customTags = null;
        if (quickBarOpen) {
          customTitle = $('quickBarTitleInput') ? $('quickBarTitleInput').value.trim() : null;
          customContent = $('quickBarContentInput') ? $('quickBarContentInput').value.trim() : null;
          if ($('quickBarTagsInput') && $('quickBarTagsInput').value.trim()) {
            customTags = $('quickBarTagsInput').value.split(',').map(normalizeTag).filter(Boolean);
          }
        }
        if (isNativeHost()) {
          try {
            const created = await invokeNative('save_data_url_screenshot', {
              dataUrl,
              stageOnly: false,
              title: customTitle || ''
            });
            if (created && created.id) {
              if (customContent || customTags) {
                const patch = {};
                if (customContent) patch.content = customContent;
                if (customTags) patch.tags = customTags;
                updateItemLocal(created.id, patch);
                persistItemUpdate(created.id);
              }
              if (quickBarOpen) closeCapture();
              setState({ items: [created, ...state.items.filter(i => i.id !== created.id)], selectedId: created.id, nav: state.nav === 'trash' ? 'inbox' : state.nav });
              flipStreamLayout(() => renderAll());
              toast('Screenshot auto-saved', created.title);
              return;
            }
          } catch { /* fallback */ }
        }
        const created = await saveDataUrlAsScreenshotItem(dataUrl, customTitle);
        if (quickBarOpen) closeCapture();
        toast('Screenshot auto-saved', created ? created.title : 'Saved to Inbox');
        return;
      }

      if (quickBarOpen) {
        if (isNativeHost()) {
          try {
            const staged = await invokeNative('save_data_url_screenshot', { dataUrl, stageOnly: true });
            if (staged && staged.hasImage) {
              setCaptureType('screenshot');
              setStagedScreenshot(staged);
              toast('Screenshot staged', `${staged.dimensions || dimensions} ready in Quick Capture`);
              return;
            }
          } catch { /* fallback */ }
        }
        const title = `Screenshot ${new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })}`;
        setCaptureType('screenshot');
        setStagedScreenshot({ hasImage: true, dataUrl, thumbnailUrl: dataUrl, dimensions, title });
        toast('Screenshot staged', `${dimensions} ready in Quick Capture`);
      } else {
        await saveDataUrlAsScreenshotItem(dataUrl);
      }
    });

    window.addEventListener('keydown', e => {
      const k = e.key.toLowerCase();
      if ((e.ctrlKey || e.metaKey) && k === 'n') { e.preventDefault(); openCapture('note'); }
      else if ((e.ctrlKey || e.metaKey) && e.shiftKey && k === 's') { e.preventDefault(); openCapture('screenshot'); }
      else if ((e.ctrlKey || e.metaKey) && (k === 'e' || k === 'f')) { e.preventDefault(); $('winSearchInput').focus(); $('winSearchInput').select(); }
      else if ((e.ctrlKey || e.metaKey) && k === 'v') {
        const tag = (document.activeElement && document.activeElement.tagName) || '';
        const quickBarOpen = $('quickBarModal') && !$('quickBarModal').classList.contains('hidden');
        if (quickBarOpen && state.captureType === 'screenshot' && !['INPUT', 'TEXTAREA'].includes(tag)) {
          e.preventDefault();
          handlePasteScreenshot(true);
        } else if (!quickBarOpen && !['INPUT', 'TEXTAREA'].includes(tag)) {
          e.preventDefault();
          handlePasteClipboard();
        }
      }
      else if (e.key === 'Escape') { closeLightbox(); closeCapture(); closeSettings(); }
    });

    if (window.matchMedia) {
      window.matchMedia('(prefers-color-scheme: dark)').addEventListener('change', () => {
        if (state.themeMode === 'system') applyThemeMode('system', false);
      });
    }
  }

  // ---------- Native Host Event Listener ----------
  window.__deskinboxOnEvent = function (eventName, payload) {
    if (eventName === 'items:changed') {
      reloadFromNative();
    } else if (eventName === 'nav:quick-capture') {
      openCapture('note');
    } else if (eventName === 'nav:settings') {
      openModal($('settingsDialogModal'));
    } else if (eventName === 'nav:select-item' && payload && payload.id) {
      setState({ nav: 'inbox', selectedId: payload.id });
      renderAll();
    } else if (eventName === 'action:paste-clipboard') {
      handlePasteClipboard();
    } else if (eventName === 'toast:show' && payload) {
      toast(payload.title || 'DeskInbox', payload.message || '');
    } else if (eventName === 'window:maximized') {
      const max = !!(payload && payload.maximized);
      const btn = $('winMaxBtn');
      if (btn) {
        btn.title = max ? 'Restore' : 'Maximize';
        btn.innerHTML = max
          ? '<svg viewBox="0 0 10 10"><path d="M2.5 2.5v-2h7v7h-2M.5 2.5h7v7h-7z" fill="none" stroke="currentColor" stroke-width="1"/></svg>'
          : '<svg viewBox="0 0 10 10"><rect x=".5" y=".5" width="9" height="9" rx="1.2" fill="none" stroke="currentColor" stroke-width="1"/></svg>';
      }
    }
  };

  // ---------- Boot ----------
  document.addEventListener('DOMContentLoaded', () => {
    let saved = null;
    try { saved = localStorage.getItem('deskinbox-theme'); } catch { saved = null; }
    const forced = new URLSearchParams(location.search).get('theme');
    if (forced === 'light' || forced === 'dark') saved = forced;
    bind();
    applyThemeMode(saved || 'system', false);
    if (isQuickCaptureWindow) {
      openCapture('note');
    } else {
      renderAll();
    }
    const shotMode = new URLSearchParams(location.search).get('shot');
    if (shotMode === '1') {
      applyThemeMode('dark', false);
      setState({ nav: 'inbox', selectedId: 'win-1' });
      renderAll();
    } else if (shotMode === '2') {
      applyThemeMode('light', false);
      setState({ nav: 'starred', selectedId: 'win-2' });
      renderAll();
    } else if (shotMode === '3') {
      applyThemeMode('dark', false);
      setState({ nav: 'inbox', selectedId: 'win-5' });
      renderAll();
      openCapture('link');
      $('quickBarTitleInput').value = 'DeskInbox — Global Hotkey & Tray Workflow Guide';
      $('quickBarTagsInput').value = '#productivity, #windows-app, #reading';
    } else if (shotMode === '4') {
      applyThemeMode('light', false);
      setState({ nav: 'reminders', selectedId: 'win-4' });
      renderAll();
      openModal($('settingsDialogModal'));
    } else if (shotMode === '5') {
      applyThemeMode('dark', false);
      setState({ nav: 'inbox', selectedId: 'win-5' });
      renderAll();
      openCapture('screenshot');
    }
    reloadFromNative();
  });
})();
