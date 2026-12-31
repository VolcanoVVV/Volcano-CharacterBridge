"""Build an offline Unity 6 action authoring tool from the SDK receipt only."""
from pathlib import Path, PurePosixPath
import hashlib
import sys
import zipfile

root = Path(__file__).resolve().parents[2]
dest = Path(__file__).resolve().parent / 'Builder.zip'
sys.path.insert(0, str(root / 'Tools'))
import cb_licenses

tools = {'Tools/' + name for name in
         ('CBLicenses.ps1', 'New-ActionPack.ps1', 'SptCompatibility.ps1', 'Unity6Checks.ps1', 'WorkspaceCleanup.ps1')}
inputs = {}
for row in (root / 'SHA256SUMS.txt').read_text(encoding='utf-8-sig').splitlines():
    name = row[66:]
    if name not in tools and not name.startswith(('Unity/Assets/', 'Unity/Packages/',
                                                  'Unity/ProjectSettings/', 'Unity/ShaderSources/')):
        continue
    path = root / PurePosixPath(name)
    if ('\\' in name or ':' in name or '..' in PurePosixPath(name).parts or
            path.resolve() != path.absolute() or not path.resolve().is_relative_to(root) or
            name in inputs or any(s in ('Output', 'Recipes', 'Sources') for s in PurePosixPath(name).parts)):
        raise ValueError('Unsafe or duplicate builder input ' + name)
    data = path.read_bytes()
    if hashlib.sha256(data).hexdigest() != row[:64] and b'\0' not in data:
        data = data.replace(b'\r\n', b'\n')
    if hashlib.sha256(data).hexdigest() != row[:64]:
        raise ValueError('Changed SDK input ' + name)
    inputs[name] = data

if not tools.issubset(inputs) or 'Unity/Assets/Editor/ActionBookBuilder.cs' not in inputs:
    raise ValueError('Missing standalone builder inputs')
receipt = ''.join(f'{hashlib.sha256(data).hexdigest()}  {name}\n' for name, data in sorted(inputs.items()))
temp = dest.with_suffix('.zip.partial')
# The desktop tool locates its cache by the archive digest. Stable metadata
# keeps a rebuild of unchanged sources from creating a second Unity cache.
payload = {**cb_licenses.entries(), **inputs, 'SHA256SUMS.txt': receipt.encode('utf-8')}
with zipfile.ZipFile(temp, 'x') as z:
    for name, data in sorted(payload.items()):
        entry = zipfile.ZipInfo(name)
        entry.create_system = 0
        z.writestr(entry, data, compress_type=zipfile.ZIP_DEFLATED)
cb_licenses.verify(temp)
with zipfile.ZipFile(temp) as z:
    if z.testzip():
        raise ValueError('Builder archive is damaged')
temp.replace(dest)
print(dest, dest.stat().st_size)
