"""Check missing private includes after a stock PMX export. Opt in only on a fresh working copy."""
from hashlib import sha256
from pathlib import Path
import argparse
import json
import re


def inspect(sdk, role, apply):
    if not re.fullmatch('[A-Za-z][A-Za-z0-9]{1,29}', role):
        raise ValueError('Bad role ID')
    if sdk.is_symlink() or sdk.absolute() != sdk.resolve(strict=True):
        raise ValueError('Use the direct project path without links')
    sdk = sdk.resolve(strict=True)
    if apply and sdk == Path(__file__).resolve().parents[2] / 'SDK':
        raise ValueError('Do not edit the source SDK. Use a fresh authoring copy.')
    if json.loads((sdk / 'Mapping.json').read_text('utf-8-sig'))['id'] != role:
        raise ValueError('Mapping ID mismatch')
    assets = sdk / 'Unity/Assets'
    local = assets / 'Recipes' / role / 'Private'
    if local.resolve(strict=True) != local:
        raise ValueError('Linked project input')
    expected = {n: h.lower() for h, n in
                (line.split('  ', 1) for line in (sdk / 'SHA256SUMS.txt').read_text('utf-8-sig').splitlines())}

    def read_original(name):
        path = assets / name
        if path.resolve(strict=True) != path:
            raise ValueError(f'Linked SDK source {path}')
        data = path.read_bytes()
        if sha256(data).hexdigest() != expected['Unity/Assets/' + name]:
            raise ValueError(f'Changed SDK template {name}')
        return data

    # prepare.py copies root cginc files but not these three relative dependencies.
    references = {'ActorShadows.cginc': ('CBStyles/TerminatorV1.cginc',),
                  'WaterFilm.cginc': ('RainSurfaceModel.hlsl', 'CBStyles/Gen2/EF43Rain.cginc')}
    changes = []
    for name, includes in references.items():
        dst = local / name
        if dst.resolve(strict=True) != dst or dst.stat().st_nlink != 1:
            raise ValueError(f'Linked private file {dst}')
        before = dst.read_bytes()
        # prepare.py uses UTF-8 text mode, with the host platform's line endings.
        original = read_original(name).decode('utf-8-sig').replace('\r\n', '\n').encode()
        if b'\r\n' in before:
            original = original.replace(b'\n', b'\r\n')
        after = original
        for include in includes:
            old = f'#include "{include}"'.encode()
            if old not in original or (local / include).exists():
                continue
            read_original(include)
            after = after.replace(old, f'#include "Assets/{include}"'.encode())
        if before == after:
            continue
        if before != original:
            raise ValueError(f'Review customized {dst} manually. No automatic replacement.')
        print('Missing relative include in', name)
        changes.append((dst, before, after))
    if changes and not apply:
        raise SystemExit('Review before using --apply-fresh on a new SDK copy')
    for dst, before, after in changes:
        if dst.read_bytes() != before:
            raise ValueError(f'Concurrent edit {dst}')
        dst.write_bytes(after)
    print(f'PRIVATE INCLUDES PASS {role}, adjusted {len(changes)} generated files')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('sdk', type=Path)
    parser.add_argument('role')
    parser.add_argument('--apply-fresh', action='store_true', help='only adjust pristine generated copies')
    options = parser.parse_args()
    inspect(options.sdk, options.role, options.apply_fresh)
