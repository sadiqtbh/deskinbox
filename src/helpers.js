/* DeskInbox — Pure helper functions (shared by UI & unit tests) */
(function (root, factory) {
  if (typeof module === 'object' && module.exports) {
    module.exports = factory();
  } else {
    root.DeskInboxHelpers = factory();
  }
})(typeof globalThis !== 'undefined' ? globalThis : this, function () {
  'use strict';

  function escapeHtml(str) {
    if (!str) return '';
    return String(str)
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;')
      .replace(/'/g, '&#039;');
  }

  function normalizeTag(raw) {
    const clean = String(raw || '')
      .trim()
      .replace(/\s+/g, '-')
      .replace(/[^\w#-]/g, '')
      .slice(0, 40);
    if (!clean || clean === '#') return null;
    return clean.startsWith('#') ? clean.toLowerCase() : '#' + clean.toLowerCase();
  }

  function isValidHttpUrl(raw) {
    if (!raw || typeof raw !== 'string') return false;
    try {
      const parsed = new URL(raw.trim());
      return parsed.protocol === 'http:' || parsed.protocol === 'https:';
    } catch {
      return false;
    }
  }

  function safeDomain(url) {
    if (!isValidHttpUrl(url)) return '';
    try {
      return new URL(url.trim()).hostname.replace(/^www\./i, '');
    } catch {
      return '';
    }
  }

  function countWords(str) {
    return String(str || '')
      .trim()
      .split(/\s+/)
      .filter(Boolean).length;
  }

  function formatFileSize(bytes) {
    const n = Number(bytes);
    if (!Number.isFinite(n) || n < 0) return '—';
    if (n < 1024) return `${n} B`;
    if (n < 1024 * 1024) return `${(n / 1024).toFixed(1)} KB`;
    if (n < 1024 * 1024 * 1024) return `${(n / (1024 * 1024)).toFixed(1)} MB`;
    return `${(n / (1024 * 1024 * 1024)).toFixed(2)} GB`;
  }

  /**
   * Computes reminder ISO timestamp & display label from preset key:
   * - "later": +3 hours from baseDate
   * - "tomorrow": 9:00 AM next day (local time)
   * - "monday": 9:00 AM next Monday (local time)
   */
  function computeReminder(preset, baseDate = new Date()) {
    const now = baseDate instanceof Date ? new Date(baseDate.getTime()) : new Date(baseDate);
    if (Number.isNaN(now.getTime())) return null;

    if (preset === 'later') {
      const target = new Date(now.getTime() + 3 * 60 * 60 * 1000);
      return {
        reminderAt: target.toISOString(),
        label: 'Later Today'
      };
    }

    if (preset === 'tomorrow') {
      const target = new Date(now.getFullYear(), now.getMonth(), now.getDate() + 1, 9, 0, 0, 0);
      return {
        reminderAt: target.toISOString(),
        label: 'Tomorrow 9:00 AM'
      };
    }

    if (preset === 'monday') {
      const dayOfWeek = now.getDay(); // 0 = Sun, 1 = Mon, ... 6 = Sat
      const daysUntilMonday = dayOfWeek === 0 ? 1 : 8 - dayOfWeek;
      const target = new Date(now.getFullYear(), now.getMonth(), now.getDate() + daysUntilMonday, 9, 0, 0, 0);
      return {
        reminderAt: target.toISOString(),
        label: 'Mon 9:00 AM'
      };
    }

    return null;
  }

  function formatReminderDisplay(item) {
    if (!item) return null;
    if (item.reminder) return String(item.reminder);
    if (!item.reminderAt) return null;
    const d = new Date(item.reminderAt);
    if (Number.isNaN(d.getTime())) return String(item.reminderAt);
    return (
      d.toLocaleDateString([], { month: 'short', day: 'numeric' }) +
      ' ' +
      d.toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' })
    );
  }

  function matchesRoute(item, nav) {
    if (!item) return false;
    if (nav === 'trash') return !!item.trashed;
    if (item.trashed) return false;
    if (nav === 'archive') return !!item.archived;
    if (item.archived) return false;
    if (nav === 'starred') return !!item.starred;
    if (nav === 'reminders') return !!(item.reminder || item.reminderAt);
    if (nav && nav.startsWith('type-')) return item.type === nav.slice(5);
    if (nav && nav.startsWith('tag-')) return Array.isArray(item.tags) && item.tags.includes(nav.slice(4));
    return true;
  }

  function matchesSearch(item, query) {
    const q = String(query || '').trim().toLowerCase();
    if (!q) return true;
    const tags = Array.isArray(item.tags) ? item.tags : [];
    const hay = [item.title || '', item.content || '', item.url || '', ...tags].join(' ').toLowerCase();
    return hay.includes(q);
  }

  function sortItems(items, sortMode = 'newest') {
    const copy = Array.isArray(items) ? items.slice() : [];
    if (sortMode === 'oldest') {
      return copy.sort((a, b) => new Date(a.createdAt) - new Date(b.createdAt));
    }
    if (sortMode === 'title') {
      return copy.sort((a, b) => String(a.title || '').localeCompare(String(b.title || '')));
    }
    if (sortMode === 'due') {
      return copy.sort((a, b) => {
        const aHas = !!(a.reminderAt || a.reminder);
        const bHas = !!(b.reminderAt || b.reminder);
        if (aHas !== bHas) return Number(bHas) - Number(aHas);
        if (a.reminderAt && b.reminderAt) return new Date(a.reminderAt) - new Date(b.reminderAt);
        return new Date(b.createdAt) - new Date(a.createdAt);
      });
    }
    return copy.sort((a, b) => new Date(b.createdAt) - new Date(a.createdAt));
  }

  return {
    escapeHtml,
    normalizeTag,
    isValidHttpUrl,
    safeDomain,
    countWords,
    formatFileSize,
    computeReminder,
    formatReminderDisplay,
    matchesRoute,
    matchesSearch,
    sortItems
  };
});
