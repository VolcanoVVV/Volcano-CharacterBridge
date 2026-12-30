"""Safety and behavior tests for the handbook tools. Uses only new temporary fixtures."""
from contextlib import redirect_stdout
from hashlib import sha256
import io
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest

import check_docs
import inspect_options
from new_author_copy import make_copy
import review_boundaries as review

TOOLS = Path(__file__).resolve().parent
ROOT = TOOLS.parents[1]
sys.path.insert(0, str(TOOLS.parent / 'examples'))
import check_private
from make_probe import write_probe
from make_style_lab import once


def put(root, name, data):
    path = root / name
    path.parent.mkdir(parents=True, exist_ok=True)
    if isinstance(data, bytes):
        path.write_bytes(data)
    else:
        path.write_text(json.dumps(data), encoding='utf-8')
    return path


def manifest(files):
    return ''.join(f'{sha256(value).hexdigest()}  {name}\n' for name, value in files.items()).encode()


class Fixture(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix='cb-guide-')
        self.root = Path(self.temp.name).resolve(strict=True)
        if self.root.parent != Path(tempfile.gettempdir()).resolve(strict=True):
            self.fail('Invalid fixture root')
        self.addCleanup(self.temp.cleanup)
        self.out = io.StringIO()
        printing = redirect_stdout(self.out)
        printing.__enter__()
        self.addCleanup(printing.__exit__, None, None, None)


class CopyTests(Fixture):
    def setUp(self):
        super().setUp()
        self.src, self.dest = self.root / 'src', self.root / 'copy'
        self.files = {p: p.encode() for p in ('VERSION', 'Kit.ps1', 'Author/prepare.py',
                                              'Unity/ProjectSettings/ProjectVersion.txt')}
        for name, data in self.files.items():
            put(self.src, name, data)
        self.receipt = put(self.src, 'SHA256SUMS.txt', manifest(self.files))

    def test_only_manifest_and_no_overwrite(self):
        put(self.src, 'Library/extra', b'not an input')
        make_copy(self.src, self.dest)
        for name, data in self.files.items():
            self.assertEqual(data, (self.dest / 'SDK' / name).read_bytes())
        self.assertFalse((self.dest / 'SDK/Library').exists())
        with self.assertRaises(FileExistsError):
            make_copy(self.src, self.dest)

    def test_mismatch_before_destination_created(self):
        put(self.src, 'VERSION', b'unexpected')
        with self.assertRaisesRegex(ValueError, 'Changed SDK input'):
            make_copy(self.src, self.dest)
        self.assertFalse(self.dest.exists())

    def test_path_rejection(self):
        for name in ('version', '../escape', 'A/../escape', '/rooted', 'C:/absolute', 'Kit.ps1:other',
                     'SDK\\VERSION', 'SHA256SUMS.txt', 'bad./path', 'trail /path'):
            with self.subTest(name=name):
                self.receipt.write_bytes(manifest(self.files | {name: b'x'}))
                with self.assertRaises(ValueError):
                    make_copy(self.src, self.dest)
                self.assertFalse(self.dest.exists())

    def test_inside_source_and_relative_destination(self):
        for target in (self.src / 'copy', Path('relative')):
            with self.assertRaises(ValueError):
                make_copy(self.src, target)

    def test_probe_reproducibility_and_no_overwrite(self):
        first = self.root / 'a.pmx'
        second = self.root / 'b.pmx'
        for path in (first, second):
            write_probe(ROOT / 'SDK', path)
        self.assertEqual(first.read_bytes(), second.read_bytes())
        self.assertTrue(first.read_bytes().startswith(b'PMX '))
        self.assertIn('1248 vertices, 624 triangles, 52 joints', self.out.getvalue())
        with self.assertRaises(FileExistsError):
            write_probe(ROOT / 'SDK', first)

    def test_style_lab_anchor_count(self):
        self.assertEqual('xB', once('xA', 'A', 'B'))
        for text in ('xx', 'AA'):
            with self.assertRaisesRegex(ValueError, 'Unsupported editor version'):
                once(text, 'A', 'B')


class PrivateIncludes(Fixture):
    def setUp(self):
        super().setUp()
        self.sdk = self.root / 'SDK'
        self.private = self.sdk / 'Unity/Assets/Recipes/X1/Private'
        self.inputs = {
            'ActorShadows.cginc': b'#include "CBStyles/TerminatorV1.cginc"\n',
            'WaterFilm.cginc': b'#include "RainSurfaceModel.hlsl"\n#include "CBStyles/Gen2/EF43Rain.cginc"\n',
            'CBStyles/TerminatorV1.cginc': b'example', 'RainSurfaceModel.hlsl': b'example',
            'CBStyles/Gen2/EF43Rain.cginc': b'example',
        }
        all_files = {'Unity/Assets/' + name: data for name, data in self.inputs.items()}
        for name, data in all_files.items():
            put(self.sdk, name, data)
        for name in ('ActorShadows.cginc', 'WaterFilm.cginc'):
            put(self.private, name, self.inputs[name].replace(b'\n', b'\r\n'))
        put(self.sdk, 'Mapping.json', {'id': 'X1'})
        put(self.sdk, 'SHA256SUMS.txt', manifest(all_files))

    def test_read_only_repair_and_repeat(self):
        path = self.private / 'WaterFilm.cginc'
        before = path.read_bytes()
        with self.assertRaisesRegex(SystemExit, 'Review'):
            check_private.inspect(self.sdk, 'X1', False)
        self.assertEqual(path.read_bytes(), before)
        check_private.inspect(self.sdk, 'X1', True)
        after = path.read_bytes()
        self.assertEqual(after.count(b'Assets/'), 2)
        self.assertEqual(after.count(b'\r\n'), 2)
        check_private.inspect(self.sdk, 'X1', True)
        check_private.inspect(self.sdk, 'X1', False)
        self.assertEqual(path.read_bytes(), after)
        self.assertEqual((self.sdk / 'Unity/Assets/WaterFilm.cginc').read_bytes(), self.inputs['WaterFilm.cginc'])

    def test_custom_content_stops_both_writes(self):
        first = self.private / 'ActorShadows.cginc'
        untouched = first.read_bytes()
        other = put(self.private, 'WaterFilm.cginc', b'custom shader')
        with self.assertRaisesRegex(ValueError, 'customized'):
            check_private.inspect(self.sdk, 'X1', True)
        self.assertEqual(first.read_bytes(), untouched)
        self.assertEqual(other.read_bytes(), b'custom shader')

    def test_existing_local_dependency_wins(self):
        put(self.private, 'RainSurfaceModel.hlsl', b'owned by the author')
        check_private.inspect(self.sdk, 'X1', True)
        data = (self.private / 'WaterFilm.cginc').read_bytes()
        self.assertIn(b'"RainSurfaceModel.hlsl"', data)
        self.assertIn(b'"Assets/CBStyles/Gen2/EF43Rain.cginc"', data)

    def test_wrong_id_and_template_drift(self):
        for role in ('Y1', '../X1'):
            with self.assertRaises(ValueError):
                check_private.inspect(self.sdk, role, True)
        put(self.sdk, 'Unity/Assets/RainSurfaceModel.hlsl', b'changed SDK')
        with self.assertRaisesRegex(ValueError, 'Changed SDK'):
            check_private.inspect(self.sdk, 'X1', True)

    def test_reject_source_repo(self):
        with self.assertRaisesRegex(ValueError, 'source SDK'):
            check_private.inspect(ROOT / 'SDK', 'X1', True)


class EvidenceTests(Fixture):
    def test_old_scan_and_shared_shape(self):
        put(self.root, 'Mapping.json', {
            'id': 'X1', 'bones': {'spine_01': 0, 'spine_03': None, 'spine_05': 1},
            'morphs': {'L_blink_pose': 'lid', 'R_blink_pose': 'lid'}})
        put(self.root, 'Inspection.json', {'vertexMorphs': ['lid']})
        text = '\n'.join(inspect_options.authoring(self.root))
        for signal in ('旧快照', 'spine_03', '同一个输入名', 'L_blink_pose、R_blink_pose'):
            self.assertIn(signal, text)

    def test_review_even_if_passed(self):
        put(self.root, 'profile.json', {'id': 'X1', 'blinkKeys': []})
        put(self.root, 'render.json', {'id': 'X1', 'tags': ['CBRainModule=Actor']})
        put(self.root, 'validation.json', {'role': 'X1', 'passed': True, 'unavailable': ['closeR']})
        text = '\n'.join(inspect_options.evidence(self.root))
        for signal in ('通过标记 是', 'CBRainModule=Actor', 'closeR', '先复核闭眼'):
            self.assertIn(signal, text)
        put(self.root, 'render.json', {'id': 'Y1'})
        with self.assertRaises(ValueError):
            inspect_options.evidence(self.root)

    def test_markdown_links_and_code_blocks(self):
        text = '[有效](AI.md)\n```powershell\n# 注释\n[a](missing.md)\n```\n`[b](ignored.md)`'
        self.assertEqual(list(check_docs.markdown_links(text)), ['AI.md'])
        self.assertNotIn('# 注释', list(check_docs.prose(text)))
        for bad in ('../..', 'https://example.org', 'ai.md', 'definitely-missing.md'):
            with self.assertRaises(ValueError):
                check_docs.local_path(TOOLS.parent, bad)


class BoundaryTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.roles = review.catalog(False, ['Nova01'])

    def codes(self, path, line):
        return {key for key, _ in review.findings(review.owner(path), line, self.roles, path)}

    def test_role_signals(self):
        client = 'SDK/Client/IL2CPP/Test.cs'
        for line in ('if (id == "Perlica")', 'DaniyaHands.Apply()', 'var path = "volcano_nova01/";'):
            self.assertIn('ROLE', self.codes(client, line))
        for line in ('using Trader=EFT.Profile.ETraderType;', 'var seeded = 0;', '// Perlica sample'):
            self.assertFalse(self.codes(client, line))
        self.assertFalse(self.codes('RolePacks/Daniya/Module.cs', 'DaniyaHands.Apply()'))
        self.assertIn('ROLE', self.codes('RolePacks/Perlica/Module.cs', 'DaniyaHands.Apply()'))
        self.assertIn('ROLE', self.codes('SDK/Unity/Assets/Editor/BuildBridge.cs', 'if (id == "Perlica")'))
        self.assertFalse(self.codes('SDK/Author/prepare.py', '# Perlica is a test name'))
        self.assertFalse(self.codes('SDK/Tests/Motion.cs', 'DaniyaHands.Apply()'))

    def test_adapters_assembly_and_server(self):
        external = 'var guid = "com.terkoiz.freecam";'
        self.assertIn('ADAPTER', self.codes('SDK/Client/Panel.cs', external))
        self.assertFalse(self.codes('SDK/Client/Compatibility/Adapter.cs', external))
        self.assertIn('HOST', self.codes('SDK/SharedServer/Server.cs', 'using HarmonyLib;'))
        self.assertIn('DEPENDENCY', self.codes('SDK/Client/Module.cs', 'var id = "LocalRole.Nova01";'))

    def test_shader_isolation(self):
        game = 'SDK/Unity/ShaderSources/Games/StyleA/File.hlsl'
        self.assertIn('GAME', self.codes(game, '#include "Games/StyleB/Theme.cginc"'))
        self.assertFalse(self.codes(game, '#include "Games/StyleA/Theme.cginc"'))
        self.assertIn('PRIVATE', self.codes('SDK/Unity/Assets/Toon.shader', '#include "Recipes/X1/Private/A.hlsl"'))
        self.assertEqual(review.owner('SDK/Unity/ShaderSources/Host1/lock.txt'), 'locked-host')
        self.assertIsNone(review.owner('SDK/Tests/Motion.cs'))

    def test_shader_indirect_includes(self):
        game = 'SDK/Unity/ShaderSources/Games/StyleA/File.hlsl'
        shared = 'SDK/Unity/ShaderSources/Shared/Tone.cginc'
        self.assertEqual(self.codes(game, '#include "../StyleB/Theme.cginc"'), {'INCLUDE', 'GAME'})
        self.assertIn('PRIVATE', self.codes(shared, r'#include_with_pragmas "recipes\Nova01\private\Tint.hlsl"'))
        self.assertIn('GAME', self.codes(shared, '# include<games/Other/File.hlsl>'))
        self.assertEqual(self.codes(shared, '#include MY_INCLUDE_PATH'), {'INCLUDE'})
        self.assertFalse(self.codes(shared, '#include "UnityCG.cginc" // Games/Other/Skipped.hlsl'))

    def test_single_game_switches(self):
        game = 'SDK/Unity/ShaderSources/Games/Endfield/File.hlsl'
        shared = 'SDK/Unity/ShaderSources/Shared/Tone.cginc'
        self.assertEqual(self.codes(shared, '#if defined(CB_GAME_Endfield)'), {'GAME'})
        self.assertEqual(self.codes(game, '#elif CB_GAME_Zenless'), {'GAME'})
        self.assertFalse(self.codes(game, '#if CB_GAME_Endfield'))
        self.assertFalse(self.codes(shared, '#if CB_GENERATION_TWO // CB_GAME_Endfield'))

    def test_changed_lines(self):
        diff = '--- a/file\n+++ b/file\n@@ -1 +3,2 @@\n-old\n+added\n+second\n@@ -5,0 +8 @@\n+again'
        self.assertEqual(list(review.added_lines(diff)), [(3, 'added'), (4, 'second'), (8, 'again')])


@unittest.skipUnless(shutil.which('pwsh'), 'PowerShell 7 required for installer tests')
class InstallTests(Fixture):
    def install(self, apply=False, success=True):
        cmd = ['pwsh', '-NoProfile', '-File', str(TOOLS / 'Install-Skills.ps1'),
               '-Destination', str(self.root / 'skills')]
        result = subprocess.run(cmd + (['-Install'] if apply else []), capture_output=True, timeout=60)
        self.assertEqual(result.returncode == 0, success, result.stderr.decode('utf-8', 'replace'))
        return result.stdout

    def test_install_and_repeat(self):
        self.assertIn(b'Missing', self.install())
        self.assertFalse((self.root / 'skills').exists())
        self.assertIn(b'Installed', self.install(True))
        self.assertIn(b'Match', self.install(True))
        for name in check_docs.SKILLS:
            for rel in ('SKILL.md', 'agents/openai.yaml'):
                self.assertEqual((self.root / 'skills' / name / rel).read_bytes(),
                                 (TOOLS.parent / 'skills' / name / rel).read_bytes())

    def test_reject_conflict_before_first_copy(self):
        changed = put(self.root, 'skills/characterbridge-release-audit/SKILL.md', b'local content')
        self.install(True, False)
        self.assertEqual(changed.read_bytes(), b'local content')
        self.assertFalse((self.root / 'skills/characterbridge-maintainer').exists())


if __name__ == '__main__':
    unittest.main(verbosity=2)
