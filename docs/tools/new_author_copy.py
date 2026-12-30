"""Create a new, manifest-verified authoring copy with no game, profiles or caches."""
import argparse
import hashlib
from pathlib import Path, PureWindowsPath
import re
import shutil


def make_copy(source, destination):
    source = source.resolve(strict=True)
    manifest = source / 'SHA256SUMS.txt'
    lines = manifest.read_bytes()
    entries = []
    seen = set()
    for line in lines.decode('utf-8-sig').splitlines():
        match = re.fullmatch(r'([0-9a-fA-F]{64})  (.+)', line)
        if not match:
            raise ValueError(f'Bad SDK manifest line {line!r}')
        digest, name = match.groups()
        path = PureWindowsPath(name)
        if (path.anchor or path.as_posix() != name or ':' in name or
                any(p == '..' or p.endswith((' ', '.')) for p in path.parts)
                or name.casefold() in seen or name.casefold() == 'sha256sums.txt'):
            raise ValueError(f'Unsafe or duplicate entry {name}')
        seen.add(name.casefold())
        src = source / name
        if src.resolve(strict=True) != src or not src.is_file():
            raise ValueError(f'Unexpected SDK path {src}')
        if hashlib.sha256(src.read_bytes()).hexdigest() != digest.lower():
            raise ValueError(f'Changed SDK input {name}')
        entries.append((src, name, digest.lower()))
    for required in ('kit.ps1', 'version', 'author/prepare.py', 'unity/projectsettings/projectversion.txt'):
        if required not in seen:
            raise ValueError(f'SDK manifest missing {required}')
    if not destination.is_absolute() or destination.resolve() != destination:
        raise ValueError('Use an absolute path without links or parent traversal')
    if destination.is_relative_to(source):
        raise ValueError('Use a separate authoring directory outside the source SDK')
    destination.mkdir(parents=True, exist_ok=False)
    target = destination / 'SDK'
    target.mkdir()
    (target / 'SHA256SUMS.txt').write_bytes(lines)
    for src, name, digest in entries:
        out = target / name
        out.parent.mkdir(parents=True, exist_ok=True)
        with src.open('rb') as inp, out.open('xb') as dst:
            shutil.copyfileobj(inp, dst)
        if hashlib.sha256(out.read_bytes()).hexdigest() != digest:
            raise ValueError(f'Copy mismatch {name}')
    print(f'SDK COPY PASS {len(entries)} inputs in {target}')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('destination', type=Path, help='a new project directory with a short absolute path')
    parser.add_argument('--source', type=Path, default=Path(__file__).resolve().parents[2] / 'SDK')
    args = parser.parse_args()
    make_copy(args.source, args.destination)
