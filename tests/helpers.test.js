const { describe, it } = require('node:test');
const assert = require('node:assert/strict');
const helpers = require('../src/helpers.js');

describe('DeskInboxHelpers', () => {
  describe('escapeHtml', () => {
    it('escapes HTML special characters and handles empty inputs', () => {
      assert.equal(helpers.escapeHtml(''), '');
      assert.equal(helpers.escapeHtml(null), '');
      assert.equal(
        helpers.escapeHtml('<script>alert("xss" & \'test\')</script>'),
        '&lt;script&gt;alert(&quot;xss&quot; &amp; &#039;test&#039;)&lt;/script&gt;'
      );
    });
  });

  describe('normalizeTag', () => {
    it('normalizes tags with # prefix, hyphens, lowercase, and rejects empty', () => {
      assert.equal(helpers.normalizeTag('Research'), '#research');
      assert.equal(helpers.normalizeTag('  #UI Design!! '), '#ui-design');
      assert.equal(helpers.normalizeTag(''), null);
      assert.equal(helpers.normalizeTag('#'), null);
      assert.equal(helpers.normalizeTag('   '), null);
    });
  });

  describe('isValidHttpUrl and safeDomain', () => {
    it('allows only http:// and https:// URLs and rejects unsafe schemes', () => {
      assert.equal(helpers.isValidHttpUrl('https://www.deskinbox.online/privacy'), true);
      assert.equal(helpers.isValidHttpUrl('http://localhost:8080/test'), true);
      assert.equal(helpers.isValidHttpUrl('javascript:alert(1)'), false);
      assert.equal(helpers.isValidHttpUrl('file:///C:/Windows/System32/cmd.exe'), false);
      assert.equal(helpers.isValidHttpUrl('not a url'), false);
      assert.equal(helpers.isValidHttpUrl(null), false);
    });

    it('extracts clean hostname without www.', () => {
      assert.equal(helpers.safeDomain('https://www.deskinbox.online/updates/latest.json'), 'deskinbox.online');
      assert.equal(helpers.safeDomain('https://sadiqtbh.dev/projects'), 'sadiqtbh.dev');
      assert.equal(helpers.safeDomain('javascript:alert(1)'), '');
    });
  });

  describe('countWords and formatFileSize', () => {
    it('counts words accurately', () => {
      assert.equal(helpers.countWords(''), 0);
      assert.equal(helpers.countWords('   '), 0);
      assert.equal(helpers.countWords('One two   three\nfour'), 4);
    });

    it('formats byte counts across B, KB, MB, GB and handles invalid input', () => {
      assert.equal(helpers.formatFileSize(-1), '—');
      assert.equal(helpers.formatFileSize(NaN), '—');
      assert.equal(helpers.formatFileSize(512), '512 B');
      assert.equal(helpers.formatFileSize(2048), '2.0 KB');
      assert.equal(helpers.formatFileSize(5 * 1024 * 1024), '5.0 MB');
      assert.equal(helpers.formatFileSize(2 * 1024 * 1024 * 1024), '2.00 GB');
    });
  });

  describe('computeReminder and formatReminderDisplay', () => {
    it('computes +3h for later, 9am next day for tomorrow, and 9am next Monday for monday', () => {
      const base = new Date('2026-04-15T12:00:00.000Z'); // Wednesday
      const later = helpers.computeReminder('later', base);
      assert.equal(later.label, 'Later Today');
      assert.equal(new Date(later.reminderAt).getTime() - base.getTime(), 3 * 60 * 60 * 1000);

      const tomorrow = helpers.computeReminder('tomorrow', base);
      assert.equal(tomorrow.label, 'Tomorrow 9:00 AM');
      const tomDate = new Date(tomorrow.reminderAt);
      assert.equal(tomDate.getHours(), 9);
      assert.equal(tomDate.getMinutes(), 0);

      const monday = helpers.computeReminder('monday', base);
      assert.equal(monday.label, 'Mon 9:00 AM');
      const monDate = new Date(monday.reminderAt);
      assert.equal(monDate.getDay(), 1);
      assert.equal(monDate.getHours(), 9);

      // Sunday -> Monday is +1 day
      const sundayBase = new Date(2026, 3, 19, 10, 0, 0);
      const fromSunday = helpers.computeReminder('monday', sundayBase);
      assert.equal(new Date(fromSunday.reminderAt).getDay(), 1);

      assert.equal(helpers.computeReminder('unknown', base), null);
      assert.equal(helpers.computeReminder('later', 'invalid-date'), null);
    });

    it('formats reminder display strings', () => {
      assert.equal(helpers.formatReminderDisplay(null), null);
      assert.equal(helpers.formatReminderDisplay({}), null);
      assert.equal(helpers.formatReminderDisplay({ reminder: 'Tomorrow 9:00 AM' }), 'Tomorrow 9:00 AM');
      const formatted = helpers.formatReminderDisplay({ reminderAt: '2026-04-16T09:00:00.000Z' });
      assert.equal(typeof formatted, 'string');
      assert.ok(formatted.length > 0);
      assert.equal(helpers.formatReminderDisplay({ reminderAt: 'not-a-date' }), 'not-a-date');
    });
  });

  describe('matchesRoute, matchesSearch, and sortItems', () => {
    const sampleItems = [
      {
        id: '1',
        type: 'link',
        title: 'Beta Link',
        content: 'https://www.deskinbox.online',
        url: 'https://www.deskinbox.online',
        tags: ['#work', '#reading'],
        starred: true,
        archived: false,
        trashed: false,
        reminder: 'Later Today',
        reminderAt: '2026-04-16T10:00:00.000Z',
        createdAt: '2026-04-15T10:00:00.000Z'
      },
      {
        id: '2',
        type: 'note',
        title: 'Alpha Note',
        content: 'Sprint planning notes',
        tags: ['#work'],
        starred: false,
        archived: false,
        trashed: false,
        reminder: null,
        reminderAt: null,
        createdAt: '2026-04-15T12:00:00.000Z'
      },
      {
        id: '3',
        type: 'file',
        title: 'Archived Spec',
        content: 'C:\\Specs\\q3.pdf',
        tags: ['#reference'],
        starred: false,
        archived: true,
        trashed: false,
        createdAt: '2026-04-14T08:00:00.000Z'
      },
      {
        id: '4',
        type: 'screenshot',
        title: 'Trashed Shot',
        content: 'Capture',
        tags: [],
        starred: false,
        archived: false,
        trashed: true,
        createdAt: '2026-04-13T08:00:00.000Z'
      }
    ];

    it('filters routes properly across inbox, starred, reminders, archive, trash, type, and tag', () => {
      assert.equal(helpers.matchesRoute(null, 'inbox'), false);
      assert.equal(helpers.matchesRoute(sampleItems[0], 'inbox'), true);
      assert.equal(helpers.matchesRoute(sampleItems[0], 'starred'), true);
      assert.equal(helpers.matchesRoute(sampleItems[1], 'starred'), false);
      assert.equal(helpers.matchesRoute(sampleItems[0], 'reminders'), true);
      assert.equal(helpers.matchesRoute(sampleItems[1], 'reminders'), false);
      assert.equal(helpers.matchesRoute(sampleItems[2], 'inbox'), false);
      assert.equal(helpers.matchesRoute(sampleItems[2], 'archive'), true);
      assert.equal(helpers.matchesRoute(sampleItems[3], 'inbox'), false);
      assert.equal(helpers.matchesRoute(sampleItems[3], 'trash'), true);
      assert.equal(helpers.matchesRoute(sampleItems[0], 'type-link'), true);
      assert.equal(helpers.matchesRoute(sampleItems[0], 'type-note'), false);
      assert.equal(helpers.matchesRoute(sampleItems[0], 'tag-#reading'), true);
      assert.equal(helpers.matchesRoute(sampleItems[1], 'tag-#reading'), false);
    });

    it('matches search queries across title, content, url, and tags', () => {
      assert.equal(helpers.matchesSearch(sampleItems[0], ''), true);
      assert.equal(helpers.matchesSearch(sampleItems[0], 'deskinbox'), true);
      assert.equal(helpers.matchesSearch(sampleItems[0], '#reading'), true);
      assert.equal(helpers.matchesSearch(sampleItems[1], 'sprint'), true);
      assert.equal(helpers.matchesSearch(sampleItems[1], 'nonexistent'), false);
    });

    it('sorts items by newest, oldest, title, and due date without mutating input array', () => {
      const active = [sampleItems[0], sampleItems[1]];
      const byNewest = helpers.sortItems(active, 'newest');
      assert.equal(byNewest[0].id, '2');
      assert.equal(active[0].id, '1'); // Immutable check

      const byOldest = helpers.sortItems(active, 'oldest');
      assert.equal(byOldest[0].id, '1');

      const byTitle = helpers.sortItems(active, 'title');
      assert.equal(byTitle[0].title, 'Alpha Note');

      const byDue = helpers.sortItems(active, 'due');
      assert.equal(byDue[0].id, '1');
    });
  });
});
