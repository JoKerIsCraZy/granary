// Builds the website (site/) into a folder: fills in the released version and turns CHANGELOG.md into its page.
//   node scripts/build-site.mjs <output folder> [released version]
// Without a version it takes the newest one in the changelog. Needs nothing but Node.
import { cp, mkdir, readFile, readdir, writeFile } from 'node:fs/promises';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');

const escapeHtml = text => text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');

/** Bold, code and https links; everything else is shown as written. */
export const inline = text => escapeHtml(text)
  .replace(/`([^`]+)`/g, '<code>$1</code>')
  .replace(/\*\*([^*]+)\*\*/g, '<strong>$1</strong>')
  .replace(/\[([^\]]+)\]\((https:\/\/[^\s)]+)\)/g, '<a href="$2">$1</a>');

/** The released sections of a changelog, newest first: { version, date, body }. */
export const releases = changelog => changelog.replace(/\r\n/g, '\n').split(/^(?=## \[)/m)
  .map(part => ({ head: /^## \[(\d+\.\d+\.\d+)\] - (\d{4}-\d{2}-\d{2})\n/.exec(part), part }))
  .filter(({ head }) => head)
  .map(({ head, part }) => ({ version: head[1], date: head[2], body: part.slice(head[0].length).trim() }));

/** A section's headings, lists and paragraphs as HTML. A line that starts none of them goes on with the one before. */
export const toHtml = body => {
  const blocks = body.split('\n').reduce((done, line) => {
    const start = /^(### |- |)(?=\S)(.*)$/.exec(line);
    if (!line.trim()) { return [...done, { kind: 'gap', text: '' }]; }
    const last = done.at(-1);
    if (start && (start[1] || !last || last.kind === 'gap')) { return [...done, { kind: start[1].trim() || 'p', text: start[2] }]; }
    return last && last.kind !== 'gap' ? [...done.slice(0, -1), { ...last, text: last.text + ' ' + line.trim() }] : [...done, { kind: 'p', text: line.trim() }];
  }, []).filter(block => block.kind !== 'gap');
  return blocks.map(({ kind, text }, i) => {
    if (kind === '###') { return `<h3>${inline(text)}</h3>`; }
    if (kind === 'p') { return `<p>${inline(text)}</p>`; }
    return (blocks[i - 1]?.kind === '-' ? '' : '<ul>') + `<li>${inline(text)}</li>` + (blocks[i + 1]?.kind === '-' ? '' : '</ul>');
  }).join('\n');
};

/** Such as "2 January 2027". */
export const longDate = date => new Intl.DateTimeFormat('en-GB', { dateStyle: 'long', timeZone: 'UTC' }).format(new Date(date + 'T00:00:00Z'));

/** What goes in for each {{name}}. Versions newer than the released one are left out: nobody can download them yet. */
export const values = (changelog, released) => {
  const all = releases(changelog);
  const from = released ? all.findIndex(r => r.version === released) : 0;
  if (from < 0 || all.length === 0) { throw new Error(`CHANGELOG.md has no section for version ${released ?? '(any)'}.`); }
  const out = all.slice(from);
  return {
    version: out[0].version,
    date: longDate(out[0].date),
    changelog: out.map(r => `<article id="v${r.version}">\n<h2>${r.version}</h2>\n<p>${longDate(r.date)}</p>\n${toHtml(r.body)}\n</article>`).join('\n'),
  };
};

/** Fills every {{name}}; one without a value is a mistake in the page. */
export const fill = (page, known) => page.replace(/\{\{(\w+)\}\}/g, (_, name) => {
  if (!(name in known)) { throw new Error(`The page asks for {{${name}}}, which the build does not know.`); }
  return known[name];
});

export async function build(output, released) {
  const site = join(root, 'site');
  const known = values(await readFile(join(root, 'CHANGELOG.md'), 'utf8'), released);
  await mkdir(output, { recursive: true });
  await cp(site, output, { recursive: true });
  const pages = (await readdir(site)).filter(name => name.endsWith('.html'));
  await Promise.all(pages.map(async name => writeFile(join(output, name), fill(await readFile(join(site, name), 'utf8'), known))));
  return known.version;
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const [output, released] = process.argv.slice(2);
  if (!output) { throw new Error('Name the output folder: node scripts/build-site.mjs <output folder> [released version]'); }
  const version = await build(resolve(output), released?.replace(/^v/, '') || undefined);
  process.stdout.write(`Built the site for Granary ${version} in ${resolve(output)}\n`);
}
