"""Read-only consistency checks for handbooks, source index and role evidence (Python 3.10+)."""
import argparse
from collections import Counter
from html.parser import HTMLParser
import json
from pathlib import Path, PurePosixPath
import re
import subprocess
from urllib.parse import unquote, urlsplit

from chapters import CHAPTERS, SKILLS

DOCS = Path(__file__).resolve().parents[1]
ROOT = DOCS.parent
MD_LINK = re.compile(r'\[([^\]\n]+)\]\(([^)\n]+)\)')
BASE_ROW = re.compile(r'^\| \[([^\]]+)\]\(\.\./\.\./([^)]+)\) \| ([^|]+) \| (.+) \|$')
DRAFT_ROW = re.compile(r'^\| `([^`]+)` \| 本地稿 · [^|]+ \| .+ \|$')
SUBJECTS = ('architecture', 'roles', 'runtime', 'shaders', 'qa', 'reference')
PRIVATE = re.compile(r'(?i)(?:[a-z]:[/\\]Users[/\\]|[a-z]:[/\\]EFToffline[/\\]|/home/[^/]+/|file://[a-z]:)')


def read(path):
    return path.read_text('utf-8-sig')


def require(value, message):
    if not value:
        raise ValueError(message)


def local_path(parent, href):
    link = urlsplit(href)
    require(not (link.scheme or link.netloc or link.query or link.fragment), f'Unexpected URL: {href}')
    path = PurePosixPath(unquote(link.path))
    require(not path.is_absolute() and '\\' not in link.path, f'Use relative links: {href}')
    result = parent
    for part in path.parts:
        if part == '..':
            result = result.parent
            require(result.is_relative_to(ROOT), f'Path outside repository: {href}')
        else:
            # Compare directory listings too. Windows itself often ignores casing.
            require(result.is_dir() and part in {p.name for p in result.iterdir()},
                    f'Missing file or wrong case: {href} (under {parent.relative_to(ROOT)})')
            result = result / part
            require(not result.is_symlink() and result.resolve() == result, f'Unexpected linked path {href}')
    return result.relative_to(ROOT).as_posix()


def prose(text):
    block = False
    for line in text.splitlines():
        if line.lstrip().startswith('```'):
            block = not block
        elif not block:
            yield line
    require(not block, 'Unclosed fenced code block')


def markdown_links(text):
    for line in prose(text):
        yield from (url for _, url in MD_LINK.findall(re.sub(r'`[^`]*`', '', line)))


def catalog_files():
    def is_doc(name):
        return (not name.startswith('docs/') and name != 'AGENTS.md' and
                (Path(name).suffix.lower() in {'.md', '.mdx', '.html', '.htm', '.txt', '.rst', '.cff'}
                 or Path(name).name == 'LICENSE'))

    if (ROOT / '.git').exists():
        def listing(*args):
            output = subprocess.check_output(['git', 'ls-files', '-z', *args], cwd=ROOT)
            return {p for p in output.decode('utf-8').split('\0') if p and is_doc(p)}
        sources = listing('--cached')
        return sources | listing('--others', '--exclude-standard'), sources
    # Source archives have no Git index. Include only source trees and omit generated build directories.
    return {p.relative_to(ROOT).as_posix() for p in ROOT.rglob('*') if p.is_file()
            and not {'bin', 'obj', 'Library', 'Logs', 'Build', 'Temp', 'UserSettings'}.intersection(p.relative_to(ROOT).parts)
            and is_doc(p.relative_to(ROOT).as_posix())}, None


def catalog():
    text = read(DOCS / 'reference/README.md')
    linked, drafts = [], []
    for line in text.splitlines():
        if m := BASE_ROW.fullmatch(line):
            require(m[1] == m[2], f'Original path differs from label: {line}')
            linked.append(m[1])
        elif m := DRAFT_ROW.fullmatch(line):
            drafts.append(m[1])
    files, tracked = catalog_files()
    dup = sorted(key for key, n in Counter(linked + drafts).items() if n != 1)
    require(not dup, f'Duplicate entries: {dup}')
    require(not (new := sorted(files - set(linked + drafts))), f'Unclassified original documents: {new}')
    require(not (lost := sorted(set(linked) - files)), f'Originals missing from source listing: {lost}')
    if tracked is not None:
        require(not (local := sorted(set(linked) - tracked)), f'Untracked links instead of optional drafts: {local}')
        require(not (published := sorted(set(drafts) & tracked)), f'Promote drafts to repository links: {published}')
    counts = [len(linked) + len(drafts), len(linked), len(drafts)]
    summary = re.search(r'登记 (\d+) 份已有资料。(\d+) 份带链接.*?其余 (\d+) 份', text)
    require(summary and [int(v) for v in summary.groups()] == counts, f'Update catalog count: {counts}')
    print(f'CATALOG PASS {len(linked)} linked + {len(drafts)} optional ({len(files & set(drafts))} present)')


def sources():
    names = [x[2] for x in CHAPTERS]
    slugs = [x[0] for x in CHAPTERS]
    require(len(set(names)) == len(names) == len(set(slugs)), 'Duplicate chapter file or slug')
    actual = {p.relative_to(DOCS).as_posix() for p in DOCS.rglob('*.md') if p.name != 'SKILL.md'}
    require(actual == set(names), f'Book chapters out of sync: {actual.symmetric_difference(names)}')
    home = read(DOCS / 'README.md')
    ai = read(DOCS / 'AI.md')
    for subject in SUBJECTS:
        human_page = f'{subject}/' + ('界限.md' if subject == 'architecture' else 'README.md')
        ai_page = f'{subject}/AI.md'
        require(f']({ai_page})' in ai and f']({ai_page})' in home and f']({human_page})' in home,
                f'Unpaired handbook links for {subject}')
    paths = [ROOT / 'AGENTS.md'] + sorted(DOCS.rglob('*.md'))
    edges = 0
    for p in paths:
        text = read(p)
        require(not PRIVATE.search(text), f'Private absolute path in {p}')
        if p.name != 'SKILL.md':
            require(sum(line.startswith('# ') for line in prose(text)) == 1, f'Need exactly one title in {p}')
        for link in markdown_links(text):
            try:
                local_path(p.parent, link)
            except ValueError as e:
                raise ValueError(f'{p.relative_to(ROOT)}: {e}') from e
            edges += 1
    require('](docs/README.md)' in read(ROOT / 'README.md'), 'README does not link to the handbooks')
    installer = read(DOCS / 'tools/Install-Skills.ps1')
    dirs = {p.name for p in (DOCS / 'skills').iterdir() if p.is_dir()}
    require(dirs == set(SKILLS), f'Unexpected skill set: {dirs}')
    for name in SKILLS:
        path = DOCS / 'skills' / name
        task = read(path / 'SKILL.md')
        prompt = read(path / 'agents/openai.yaml')
        require(task.startswith(f'---\nname: {name}\ndescription: ') and '\n---\n' in task[4:],
                f'Skill frontmatter: {name}')
        require('$' + name in prompt and f"'{name}'" in installer and f'](skills/{name}/SKILL.md)' in home,
                f'Skill invocation, guide and installer must agree: {name}')
    print(f'GUIDES PASS {len(names)} chapters, {len(SKILLS)} skills, {edges} Markdown links')


class Reader(HTMLParser):
    def __init__(self):
        super().__init__()
        self.ids = set()
        self.articles = []
        self.links = []

    def handle_starttag(self, tag, attrs):
        attrs = dict(attrs)
        if 'id' in attrs:
            require(attrs['id'] not in self.ids, f'Duplicate id {attrs["id"]}')
            self.ids.add(attrs['id'])
        if tag == 'article':
            self.articles.append((attrs['id'], attrs['data-group']))
        if 'href' in attrs:
            self.links.append(attrs['href'])
        require('src' not in attrs, 'The book must not depend on other files to load')


def reader():
    page = Reader()
    page.feed(read(DOCS / 'index.html'))
    page.close()
    require(page.articles == [(s, a) for s, _, _, a in CHAPTERS], 'Rebuild index.html after changing chapters')
    for link in page.links:
        if link.startswith('#'):
            require(link[1:] in page.ids, f'Broken book link {link}')
        else:
            local_path(DOCS, link)
    print(f'READER PASS {len(page.links)} hrefs, {len(page.ids)} unique IDs')


def load_json(path):
    return json.loads(read(path))


def role_rows():
    roles = load_json(ROOT / 'RolePacks/Migration5/roles.json')
    plugins = set(read(ROOT / 'SDK/Tools/RoleExtensions.txt').splitlines())
    doc = read(DOCS / 'roles/案例.md')
    rows = {}
    for line in doc.splitlines():
        if not line.startswith('| ') or ' · ' not in line:
            continue
        cells = [v.strip() for v in line.strip('|').split('|')]
        if len(cells) != 6:
            continue
        key, label = cells[0].split(' · ', 1)
        role = key.strip('`').lstrip('[').split(']')[0]
        require(role not in rows, f'Duplicate role {role}')
        expected = f'[{role}](../../RolePacks/{role}/)' if role in plugins else f'`{role}`'
        require(key == expected and cells[-1], f'Incorrect extension path or empty example for {role}')
        rows[role] = [label, *cells[1:5]]
    require(len(rows) == len(roles) and set(rows) == {r['id'] for r in roles}, 'Role IDs changed')
    require(plugins <= rows.keys(), 'Review unlisted extension(s)')
    for r in roles:
        expected = [r['label'], r['route'] + ' · ' + (r.get('game') or '未指定'), r.get('hands') or '未指定']
        require(rows[r['id']][:3] == expected, f'Role metadata mismatch for {r["id"]}: {expected}')
    require(f'有链接的 {len(plugins)} 个 ID' in doc and f'其他 {len(roles)-len(plugins)} 个' in doc,
            'Review role count and extension summary')
    print(f'ROLES PASS {len(rows)} records, {len(plugins)} local extensions')
    return rows


def proof(directory, rows):
    ids = {p.name for p in directory.iterdir() if p.is_dir() and (p / 'validation.json').is_file()}
    require(ids == set(rows), f'Review proof coverage: {ids.symmetric_difference(rows)}')
    blink = 0
    rain = {}
    for role, row in rows.items():
        profile, report, render = [load_json(directory / role / (name + '.json'))
                                   for name in ('profile', 'validation', 'render')]
        require(role == profile['id'] == report['role'] == render['id'], f'ID mismatch for {role}')
        require(report['passed'] is True and render['renderer'] == 'embedded' and
                profile['renderApi'] == render['renderApi'] == 2, f'Review status or renderer for {role}')
        counts = [len(render['slots']), len(profile.get('secondary') or []), len(report.get('expressions') or [])]
        missing = ', '.join(report['unavailable'] or []) or '—'
        require(row[3:] == [' / '.join(map(str, counts)), missing],
                f'Proof mismatch: {role} slots/secondary/expressions {counts}, missing {missing}')
        blink += int(len(profile.get('blinkKeys') or []) == 2)
        tags = dict(entry.split('=', 1) for entry in render['tags'] if '=' in entry)
        rain.setdefault(tags.get('CBRainModule') or '未声明', []).append(role)
    text = read(DOCS / 'roles/案例.md')
    published = {}
    for key, role_list in re.findall(r'^\| (`[^`]+`|未声明) \| ([A-Za-z0-9、]+) \|$', text, re.M):
        published[key.strip('`')] = sorted(role_list.split('、'))
    require(published == {key: sorted(values) for key, values in rain.items()}, 'Review rain module table')
    require(f'{blink} 份 Profile 有一对 blinkKeys' in text and f'{len(rows)} 份回读报告' in text,
            'Review proof aggregate counts')
    print(f'PROOF PASS {len(ids)} historical reports, {blink} profile blink key pairs, {len(rain)} rain groups')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--proof', type=Path, help='optional historical batch Proof directory')
    args = parser.parse_args()
    sources()
    catalog()
    reader()
    rows = role_rows()
    if args.proof is not None:
        proof(args.proof, rows)
    else:
        print('PROOF NOT RUN (external historical reports, use --proof PATH)')


if __name__ == '__main__':
    try:
        main()
    except (OSError, KeyError, ValueError, subprocess.CalledProcessError) as exc:
        raise SystemExit(f'DOCS CHECK FAILED: {exc}') from exc
