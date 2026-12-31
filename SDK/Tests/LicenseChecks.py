"""Offline smoke tests. All mutation tests use in-memory archives or isolated fixtures."""
import importlib.util
import io
import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch
import zipfile

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "Tools"))
import cb_licenses as nc


def archive(entries):
    blob = io.BytesIO()
    with zipfile.ZipFile(blob, "w") as out:
        for path, data in entries:
            out.writestr(path, data)
    return blob


class NoticeTests(unittest.TestCase):
    def test_raw(self):
        notices = nc.entries()
        for name, src in nc.ORIGINALS.items():
            self.assertEqual(notices[nc.PREFIX + name], nc.source_bytes(ROOT / src))
        self.assertEqual(notices[nc.PREFIX + "LICENSE.md"], nc.source_bytes(ROOT.parent / "LICENSE"))

    def test_legacy_checkout(self):
        with tempfile.TemporaryDirectory() as temp:
            stage = Path(temp) / "SDK"
            for path in [*nc.ORIGINALS.values(), *nc.entries()]:
                target = stage / path
                target.parent.mkdir(exist_ok=True, parents=True)
                data = (ROOT / path).read_bytes()
                if path in nc.ORIGINALS.values():
                    data = nc.source_bytes(ROOT / path).replace(b"\n", b"\r\n", 1)
                target.write_bytes(data)
            (stage.parent / "LICENSE").write_bytes(nc.source_bytes(ROOT.parent / "LICENSE").replace(b"\n", b"\r\n"))
            self.assertEqual(nc.entries(stage), nc.entries())
            # Distribution copies still have to match exactly.
            pinned = stage / nc.PREFIX / "LICENSE.md"
            pinned.write_bytes(pinned.read_bytes().replace(b"\n", b"\r\n"))
            with self.assertRaises(ValueError):
                nc.entries(stage)

    def test_archive(self):
        source = {"data.bundle": b"role"}
        files = nc.include(source)
        self.assertEqual(source, {"data.bundle": b"role"})
        self.assertEqual(nc.include(files), files)
        nc.verify(archive(files.items()))
        for key in nc.entries():
            missing = files.copy()
            missing.pop(key)
            with self.assertRaises(ValueError):
                nc.verify(archive(missing.items()))
            changed = dict(files, **{key: b"modified"})
            with self.assertRaises(ValueError):
                nc.include(changed)
            with self.assertRaises(ValueError):
                nc.verify(archive(changed.items()))
        with self.assertRaises(ValueError):
            nc.verify(archive([*files.items(), (key.lower(), b"collision")]))

    def test_source(self):
        with tempfile.TemporaryDirectory() as temp:
            stage = Path(temp)
            for path in [*nc.ORIGINALS.values(), *nc.entries()]:
                target = stage / path
                target.parent.mkdir(exist_ok=True, parents=True)
                target.write_bytes((ROOT / path).read_bytes())
            self.assertEqual(nc.entries(stage), nc.entries())
            target = stage / nc.ORIGINALS["Original/Endfield-MIT.txt"]
            target.write_bytes(target.read_bytes() + b"bad")
            with self.assertRaises(ValueError):
                nc.entries(stage)
            target.unlink()
            with self.assertRaises(FileNotFoundError):
                nc.entries(stage)

    def test_builder_cache(self):
        spec = importlib.util.spec_from_file_location("test_builder", ROOT / "Tools/UEAnim/pack.py")
        actions = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(actions)
        with tempfile.TemporaryDirectory() as td:
            cache = Path(td).resolve() / "cache"
            cache.mkdir()
            script = "Tools/New-ActionPack.ps1"
            files = [(script, b"example"), ("SHA256SUMS.txt", b"receipt")]
            for _ in range(2):
                actions.stage_builder(archive(files), cache)
            (cache / script).write_bytes(b"changed")
            with self.assertRaises(ValueError):
                actions.stage_builder(archive(files), cache)
            self.assertEqual((cache / script).read_bytes(), b"changed")
            (cache / script).write_bytes(b"example")
            for bad in ("../outside", "Tools/../outside", "/outside", "C:outside", "Tools\\bad", script.lower()):
                with self.assertRaises(ValueError):
                    actions.stage_builder(archive([*files, (bad, b"bad")]), cache)
            self.assertFalse((cache.parent / "outside").exists())

    def test_action_promotion(self):
        spec = importlib.util.spec_from_file_location("test_actions", ROOT / "Tools/UEAnim/pack.py")
        actions = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(actions)
        with tempfile.TemporaryDirectory() as td, patch.object(actions.time, "sleep") as sleep:
            actions.OUT = Path(td).resolve() / "Output"
            actions.OUT.mkdir()
            stage = actions.OUT.parent / "staged"
            stage.mkdir()
            (stage / "proof").write_text("first")
            busy = PermissionError("held open")
            busy.winerror = 5
            move = stage.rename
            def transient(target):
                if rename.call_count < 3:
                    raise busy
                return move(target)
            with patch.object(Path, "rename", side_effect=transient) as rename:
                result = actions.commit_release(stage, "test")
            self.assertEqual(sleep.call_count, 2)
            self.assertEqual((result / "proof").read_text(), "first")
            stage.mkdir()
            (stage / "proof").write_text("next")
            with self.assertRaisesRegex(RuntimeError, "staged"):
                actions.commit_release(stage, "test")
            with patch.object(Path, "rename", side_effect=busy) as rename:
                with self.assertRaisesRegex(RuntimeError, "staged"):
                    actions.commit_release(stage, "held")
                self.assertEqual(rename.call_count, 7)
            self.assertEqual((result / "proof").read_text(), "first")
            self.assertEqual((stage / "proof").read_text(), "next")
            self.assertFalse((actions.OUT / "held").exists())

    def test_actions(self):
        spec = importlib.util.spec_from_file_location("test_actions", ROOT / "Tools/UEAnim/pack.py")
        actions = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(actions)
        with tempfile.TemporaryDirectory() as td:
            actions.HERE = Path(td)
            (actions.HERE / "Builder.zip").write_bytes(archive(nc.entries().items()).getvalue())
            prefix = "SPT_Runtime/user/mods/CharacterBridge.Server/bundles/characterbridge/actions/"
            header = b"UnityFS\0\0\0\0\x085.x.x\x006000.5.7f1\0" + (96).to_bytes(8, 'big')
            data = header.ljust(96, b"\0")
            out = actions.HERE / "Output"
            out.mkdir()
            for number in (2, 101):
                module = f"dance-sample-{number:03d}"
                path = actions.HERE / (module + ".zip")
                key = prefix + module + ".bundle"
                assets = {key: data}
                path.write_bytes(archive(nc.include(assets).items()).getvalue())
                actions.publish(path, out, "sample", number)
                nc.verify(out / path.name)
                self.assertEqual((out / key).read_bytes(), data)
                with zipfile.ZipFile(out / path.name) as z:
                    self.assertEqual({k: z.read(k) for k in z.namelist()}, nc.include(assets))
            for bad in (nc.PREFIX + "LICENSE.md", "unlisted.dll", prefix+"other.bundle", "bundles.json", "../outside"):
                path.write_bytes(archive([*nc.include(assets).items(), (bad, b"bad")]).getvalue())
                with self.assertRaises(ValueError):
                    actions.publish(path, out, "sample", 101)
            for files in (assets, nc.include({key: data[:-1]}), nc.include({key: b"invalid"})):
                path.write_bytes(archive(files.items()).getvalue())
                with self.assertRaises(ValueError):
                    actions.publish(path, out, "sample", 101)


if __name__ == "__main__":
    unittest.main(verbosity=2)
