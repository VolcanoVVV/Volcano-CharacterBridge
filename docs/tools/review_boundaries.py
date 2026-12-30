"""Read-only CharacterBridge change review. Flags leads for human inspection, never edits files."""
from argparse import ArgumentParser
from collections import Counter
import json
from pathlib import Path, PurePosixPath
import posixpath
import re
import subprocess

ROOT = Path(__file__).resolve().parents[2]
REVIEW_TYPES = {'.cs', '.shader', '.cginc', '.hlsl', '.csproj', '.props', '.asmdef', '.py', '.ps1'}
SHADER_TYPES = {'.cginc', '.hlsl', '.shader'}
OPT_INTEGRATION = re.compile(
    r'(?i)com\.terkoiz\.freecam|MenuOverhaul|LiveGearPreview|WTT[._-]?CommonLib|'
    r'\busing\s+(?:static\s+)?(?:Fika|Freecam|FreeCamera)(?:[.;])|'
    r'<(?:Project)?Reference\b[^>]*(?:Fika|Freecam|MenuOverhaul|LiveGearPreview|WTT[._-]?CommonLib)')
OWNERS = (
    ('SDK/Client/Compatibility/', 'compatibility'),
    ('SDK/Client/', 'client'),
    ('SDK/API/', 'api'),
    ('SDK/SharedServer/', 'server'),
    ('SDK/Dance/', 'dance'),
    ('SDK/Unity/Assets/Runtime/', 'runtime'),
    ('SDK/Unity/Assets/Editor/', 'editor'),
    ('SDK/Unity/ShaderSources/Host1/', 'locked-host'),
    ('SDK/Unity/ShaderSources/Shared/', 'shared-shader'),
    ('SDK/Author/', 'import'),
)
ORIGINAL = ('SDK/Unity/ShaderSources/Host1/',)
ROLE_SOURCE = re.compile(r'^(?:RolePacks|SDK/Unity/Assets/Recipes)/([^/]+)/')
GAME_SOURCE = re.compile(r'^SDK/Unity/ShaderSources/Games/([^/]+)/')
SHARED = {'client', 'api', 'server', 'runtime', 'editor', 'shared-shader', 'dance', 'import'}
GAME_SWITCH = re.compile(r'\bCB_GAME_([A-Za-z][A-Za-z0-9_]*)\b')
INCLUDE = re.compile(r'^\s*#\s*include(?:_with_pragmas)?\b\s*(.*)')


def git(*args):
    return subprocess.check_output(['git', '-c', 'core.quotepath=false', *args], cwd=ROOT)


def owner(path):
    if path.startswith(('SDK/Tests/', 'SDK/Author/UMT/', 'RolePacks/Migration5/')):
        return None
    ext = Path(path).suffix.lower()
    if ext not in REVIEW_TYPES and not path.startswith(ORIGINAL):
        return None
    if match := ROLE_SOURCE.match(path):
        return 'role/' + match[1]
    if match := GAME_SOURCE.match(path):
        return 'game/' + match[1]
    for prefix, name in OWNERS:
        if path.startswith(prefix):
            if name == 'editor' and (path.endswith('Tests.cs') or '/Tests/' in path):
                return None
            return name
    if path.startswith('SDK/Unity/Assets/') and ext in SHADER_TYPES:
        return 'shared-shader'
    if path == 'SDK/RuntimeItems.props':
        return 'runtime'
    return None


def catalog(staged, extra):
    def source(path):
        if staged:
            return git('show', ':' + path).decode('utf-8-sig')
        return (ROOT / path).read_text('utf-8-sig')

    roles = {r['id'] for r in json.loads(source('RolePacks/Migration5/roles.json'))}
    roles.update(source('SDK/Tools/RoleExtensions.txt').splitlines())
    roles.update(extra)
    if any(not re.fullmatch('[a-zA-Z][a-zA-Z0-9]{1,29}', name) for name in roles):
        raise ValueError('Review role ID list')
    # IDs may also appear as lower-case data paths. Do not flag ETrader as Etra or seeded as Seed.
    return re.compile(r'(?<![A-Za-z0-9])(?i:' + '|'.join(sorted(roles, key=lambda n: (-len(n), n))) +
                      r')(?=$|[^A-Za-z0-9]|[A-Z][a-z])', re.ASCII)


def shader_findings(layer, line, source):
    # A shared program may select generic capabilities. A new per-game switch
    # deserves review even when no foreign file is pulled into its closure.
    for switch in GAME_SWITCH.finditer(line.split('//', 1)[0]):
        if layer != 'game/' + switch[1]:
            yield 'GAME', f'游戏条件 {switch[0]}。核对是否应由独立画风提供'
            break
    include = INCLUDE.match(line)
    if not include:
        return
    target = re.match(r'(?:"([^"]+)"|<([^>]+)>)', include[1])
    if not target:
        yield 'INCLUDE', '无法静态识别 include。核对生成的实际依赖'
        return
    name = (target[1] or target[2]).replace('\\', '/')
    # Lexical resolution only. Never open paths supplied by an include.
    if '..' in PurePosixPath(name).parts:
        name = posixpath.normpath(posixpath.join(posixpath.dirname(source), name))
        yield 'INCLUDE', f'引用使用父目录。检查编译器解析结果与允许范围 {name}'
    if re.search(r'(?i)(?:^|/)(?:Recipes|Private)/', name):
        yield 'PRIVATE', '共享着色或游戏画风引用角色私有文件'
    if game := re.search(r'(?i)(?:^|/)Games/([^/]+)/', name):
        if layer != 'game/' + game[1]:
            yield 'GAME', f'引用画风目录 {game[1]}。核对实际依赖闭包'


def findings(layer, line, known_role, source=''):
    if layer is None or line.lstrip().startswith(('//', '/*', '* ')):
        return
    if source.endswith(('.ps1', '.py')) and line.lstrip().startswith('#'):
        return
    if layer in SHARED or layer.startswith(('game/', 'role/')):
        for match in known_role.finditer(line):
            role = match[0]
            if layer.casefold() != 'role/' + role.casefold():
                yield 'ROLE', f'角色标识 {role}。核对是否应归入该角色的配方或本地扩展'
                break
    if layer in SHARED and OPT_INTEGRATION.search(line):
        yield 'ADAPTER', '外部模组引用。核对兼容层与插件缺席路径'
    if layer in SHARED and re.search(r'(?i)LocalRole\.|RolePacks[/\\]|Recipes[/\\]', line):
        yield 'DEPENDENCY', '共享模块引用特定制作目录或角色程序集。区分通用发现逻辑与硬依赖'
    if layer in {'server', 'api'} and re.search(r'\busing (?:EFT\.UI|BepInEx\.Unity\.IL2CPP|HarmonyLib)\b', line):
        yield 'HOST', '服务端或公开契约引入了客户端实现'
    if layer == 'shared-shader' or layer.startswith('game/'):
        yield from shader_findings(layer, line, source)


def added_lines(diff):
    number = None
    for text in diff.splitlines():
        if text.startswith('@@ '):
            match = re.match(r'@@ -\d+(?:,\d+)? \+(\d+)(?:,\d+)? @@', text)
            if not match:
                raise ValueError('Unexpected diff hunk')
            number = int(match[1])
        elif number is not None and text.startswith(('+', ' ')):
            if text.startswith('+'):
                yield number, text[1:]
            number += 1


def inspect(staged, extra):
    if Path(git('rev-parse', '--show-toplevel').decode().strip()).resolve() != ROOT:
        raise ValueError('Run inside the target 5.0 repository')
    known_role = catalog(staged, extra)
    flags = ['diff', '--no-ext-diff', '--no-textconv', '--no-renames', '--no-color']
    if staged:
        flags.append('--cached')
    tracked = set(git(*flags, '--name-only', '-z', 'HEAD', '--', 'SDK', 'RolePacks').decode().split('\0'))
    others = set() if staged else set(git('ls-files', '-z', '--others', '--exclude-standard',
                                          '--', 'SDK', 'RolePacks').decode().split('\0'))
    counts = Counter()
    hits = 0
    for path in sorted(tracked | others):
        layer = owner(path)
        if layer is None:
            continue
        counts[layer] += 1
        if layer == 'locked-host':
            print(f'HOST-LOCK {path} 冻结宿主有变化。检查原因、版本、锁和全量回归')
            hits += 1
            continue
        if path in others:
            file = ROOT / path
            if file.is_symlink() or not file.is_file() or file.resolve() != file:
                raise ValueError(f'Unexpected path {path}')
            lines = enumerate(file.read_text('utf-8-sig').splitlines(), 1)
        else:
            diff = git(*flags, '-U0', 'HEAD', '--', ':(literal)' + path).decode('utf-8')
            lines = added_lines(diff)
        for n, line in lines:
            for rule, reason in findings(layer, line, known_role, path):
                hits += 1
                print(f'{rule} {path}:{n} [{layer}] {reason}')
    for name, total in sorted(counts.items()):
        print(f'{name}: {total}')
    print(f'REVIEW {sum(counts.values())} files, {hits} leads. Inspect changes and run isolation tests separately.')
    return hits


if __name__ == '__main__':
    p = ArgumentParser(description=__doc__)
    p.add_argument('--staged', action='store_true', help='only changes staged for the next commit')
    p.add_argument('--role', action='append', default=[], help='also look for this role ID, repeatable')
    args = p.parse_args()
    try:
        inspect(args.staged, args.role)
    except (ValueError, OSError, subprocess.CalledProcessError) as exc:
        raise SystemExit(f'REVIEW ERROR: {exc}') from exc
