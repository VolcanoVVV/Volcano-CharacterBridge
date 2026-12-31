"""Exercise the Windows author tool without a private rig, music or game."""
import hashlib
import json
import os
from pathlib import Path
import shutil
import struct
import subprocess
import sys
import tempfile
import zipfile

HERE = Path(__file__).resolve().parent
TOOL = HERE.parent


def template(path):
    import bpy
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.object.armature_add()
    rig = bpy.context.object
    bone = rig.data.bones[0]
    bone.name = 'pelvis'
    bone['orig_quat'] = (1., 0., 0., 0.)
    bpy.ops.mesh.primitive_cube_add(size=.1)
    mesh = bpy.context.object
    mesh.modifiers.new('Skin', 'ARMATURE').object = rig
    mesh.shape_key_add(name='Basis')
    mesh.shape_key_add(name='Blink_pose')
    bpy.ops.wm.save_as_mainfile(filepath=str(path))


def neutral(name):
    def string(text):
        raw = text.encode()
        return struct.pack('<i', len(raw)) + raw
    metadata = struct.pack('<if', 3, 30.) + string('neutral') + b'\0'
    tracks = struct.pack('<i', 1) + string('pelvis')
    tracks += struct.pack('<ii3fi3fi3f', 3, 0, 0., 0., 0., 1, 0., 0., 2., 2, 0., 0., 0.)
    tracks += struct.pack('<ii4fi', 1, 0, 0., 0., 0., 1., 0)
    face = struct.pack('<i', 1) + string('Blink_pose') + struct.pack('<iififif', 3, 0, 0., 1, .5, 2, 0.)
    blocks = {'METADATA': metadata, 'TRACKS': tracks, 'CURVES': face}
    encoded = b''.join(string(k) + struct.pack('<i', len(b)) + b for k, b in blocks.items())
    return b'UEFORMAT' + string('UEANIM') + bytes([10]) + string(name) + string('probe') + struct.pack('<Bi', 0, 3) + encoded


def test():
    from check import decode
    base = TOOL.parents[1]/'Build'
    if base.resolve() != base:
        raise ValueError('Use a plain SDK test directory')
    base.mkdir(exist_ok=True)
    work = Path(tempfile.mkdtemp(prefix='UEAnim-', dir=base))
    (work/'.cb-fixture').touch()
    print('UEAnim isolated test', work, flush=True)
    for name in ('Builder.zip','pack.py','settings.json','bake_pack.py','cb_ueanim/__init__.py',
                 'cb_ueanim/aliases.json','cb_ueanim/core.py','cb_ueanim/reader.py'):
        target = work/name
        target.parent.mkdir(exist_ok=True)
        shutil.copyfile(TOOL/name,target)
    rig = work/'rig.blend'
    profile = work/'rig.json'
    profile.write_text(json.dumps({'id':'Probe','root':'pelvis','joints':[{'source':'pelvis'}]}), encoding='utf8')
    env = dict(os.environ, CB_PROFILE=str(profile), CB_MODEL=str(rig), CB_GAME='')
    with (work/'template.log').open('wb') as log:
        subprocess.run([env['CB_BLENDER'],'-b','--factory-startup','-noaudio','--disable-autoexec',
                        '--python-exit-code','1','-P',str(Path(__file__).resolve()),'--',str(rig)], check=True,
                       cwd=work, env=env, stdout=log, stderr=subprocess.STDOUT,
                       creationflags=getattr(subprocess,'CREATE_NO_WINDOW',0))
    files = [work/'共享 动作.ueanim',work/'私有待机.ueanim']
    for item,name in zip(files,('Neutral','Neutral_Idle')):
        item.write_bytes(neutral(name))
    def originals():
        return [hashlib.sha256(p.read_bytes()).hexdigest() for p in [rig,profile,*files]]
    before = originals()
    cmd = [sys.executable,'-B','-X','utf8','pack.py','--build','--pack','offline',*map(str,files)]
    subprocess.run(cmd, cwd=work, env=env, check=True)
    result = work/'Output/offline'
    source = result/'Sources'
    meta = json.loads((source/'Emotes.json').read_text(encoding='utf-8-sig'))
    assert meta['profile']=='Probe' and [v.get('characterIdle',False) for v in meta['items']]==[False,True]
    assert originals()==before and len(list(result.glob('*.zip')))==2
    for number in (10,11):
        stem = f'cb_offline_{number}'
        body = decode(source/(stem+'.motion'))
        face = decode(source/(stem+'_Face.motion'))
        assert body[0]==stem and body[2]==3 and 'pelvis' in body[3]
        assert face[4]['Blink_pose']==(0.,50.,0.)
        name = f'dance-offline-{number:03d}'
        key = 'SPT_Runtime/user/mods/CharacterBridge.Server/bundles/characterbridge/actions/'+name+'.bundle'
        with zipfile.ZipFile(result/(name+'.zip')) as archive:
            assert archive.read(key)==(result/key).read_bytes()
            assert [f for f in archive.namelist() if not f.startswith('CharacterBridge-Licenses/')]==[key]
    print('UEANIM PORTABLE PASS Blender, Unity, two isolated modules, face, shared, private, originals')


if __name__=='__main__':
    if '--' in sys.argv and 'bpy' in sys.modules:
        template(Path(sys.argv[-1]))
    else:
        test()
