// node --test scripts/build-site.test.mjs
import assert from 'node:assert/strict';
import { readFile, readdir } from 'node:fs/promises';
import { test } from 'node:test';
import { fill, inline, releases, toHtml, values } from './build-site.mjs';

const changelog = `# Changelog

About it.

## [Unreleased]

- Not out yet.

## [1.1.0] - 2027-01-02

### Added

- **Films:** now
  in colour.
- More.

## [1.0.0] - 2026-12-31

The first version.
`;

test('sections are read newest first, without Unreleased', () => {
  assert.deepEqual(releases(changelog).map(r => [r.version, r.date]), [['1.1.0', '2027-01-02'], ['1.0.0', '2026-12-31']]);
});

test('a line that goes on belongs to the item before it', () => {
  assert.equal(toHtml(releases(changelog)[0].body), '<h3>Added</h3>\n<ul><li><strong>Films:</strong> now in colour.</li>\n<li>More.</li></ul>');
});

test('text from the changelog cannot bring markup or other links', () => {
  assert.equal(inline('<b>"x"</b> & [a](javascript:alert(1))'), '&lt;b&gt;&quot;x&quot;&lt;/b&gt; &amp; [a](javascript:alert(1))');
  assert.equal(inline('[a](https://example.org/b)'), '<a href="https://example.org/b">a</a>');
});

test('a version that is not released yet stays out', () => {
  const known = values(changelog, '1.0.0');
  assert.equal(known.version, '1.0.0');
  assert.equal(known.date, '31 December 2026');
  assert.ok(!known.changelog.includes('1.1.0'));
});

test('a version without a section, or a name the build does not know, stops the build', () => {
  assert.throws(() => values(changelog, '9.9.9'), /no section for version 9\.9\.9/);
  assert.throws(() => fill('{{other}}', { version: '1' }), /other/);
});

test('the pages only point to files and parts that exist', async () => {
  const site = new URL('../site/', import.meta.url);
  const files = new Set((await readdir(site, { recursive: true })).map(name => name.replaceAll('\\', '/')));
  for (const name of [...files].filter(file => file.endsWith('.html'))) {
    const page = await readFile(new URL(name, site), 'utf8');
    const used = [...page.matchAll(/(?:src|href|data-thumb)="(?!https:\/\/)([^"]+)"/g)].map(match => match[1]);
    for (const target of used) {
      const exists = target === './' || (target.startsWith('#') ? page.includes(`id="${target.slice(1)}"`) : files.has(target));
      assert.ok(exists, `${name} points to ${target}`);
    }
  }
});
