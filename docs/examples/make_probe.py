"""Write one non-artistic PMX test fixture. No artist inputs, textures or external libraries."""
import argparse
import json
from pathlib import Path
import struct


def write_probe(sdk, path):
    def read(name):
        return json.loads((sdk / 'Author' / name).read_text(encoding='utf-8-sig'))

    frames = {b['name']: b['position'] for b in read('upper.json')['bones']}
    joints = {j['source']: frames[j['driver']] for j in read('binding.json')['joints']}
    if len(joints) != 52:
        raise ValueError('Expected 52 canonical joints')
    parents = {}

    def chain(previous, *names):
        for key in names:
            parents[key] = previous
            previous = key

    chain(None, 'pelvis', 'spine_01', 'spine_03', 'spine_05', 'neck_01', 'head')
    for side in ('_l', '_r'):
        chain('pelvis', *[k + side for k in ('thigh', 'calf', 'foot', 'ball')])
        chain('spine_05', *[k + side for k in ('clavicle', 'upperarm', 'lowerarm', 'hand')])
        for digit in ('thumb', 'index', 'middle', 'ring', 'pinky'):
            chain('hand' + side, *[digit + f'_0{i}' + side for i in (1, 2, 3)])
    if parents.keys() != joints.keys():
        raise ValueError('Unexpected SDK joint layout')

    # The SDK importer multiplies x/y/z by -scale/+scale/-scale respectively.
    def position(joint):
        t = joints[joint]
        return (-t['x'] / .08, t['y'] / .08, -t['z'] / .08)

    # Each test marker is a separate rigid box with normals and non-degenerate UVs.
    indices, vertices = [], []
    for bone, key in enumerate(parents):
        center = position(key)
        size = {'head': .12, 'spine': .14, 'pelvis': .12, 'neck': .07,
                'thigh': .095, 'calf': .085, 'foot': .07, 'ball': .04,
                'upperarm': .07, 'lowerarm': .06, 'hand': .048,
                'clavicle': .05}.get(key.split('_')[0], .009) / .08
        for axis in range(3):
            for sign in (-1, 1):
                normal = [0., 0., 0.]
                normal[axis] = sign
                start = len(vertices)
                for u, v in ((0, 0), (1, 0), (1, 1), (0, 1)):
                    offset = normal.copy()
                    offset[(axis + 1) % 3] = (2 * u - 1) * sign
                    offset[(axis + 2) % 3] = 2 * v - 1
                    xyz = [c + d * size for c, d in zip(center, offset)]
                    vertices.append((*xyz, *normal, u, v, 0, bone, 1.))
                indices.extend(start + i for i in (0, 1, 2, 0, 2, 3))

    with path.open('xb') as out:
        def pack(fmt, *fields):
            out.write(struct.pack('<' + fmt, *fields))

        def string(text):
            data = text.encode('utf-8')
            pack('i', len(data))
            out.write(data)

        out.write(b'PMX ')
        pack('f9B', 2., 8, 1, 0, 4, 4, 4, 4, 4, 4)
        for s in ('Probe', 'Probe', 'SDK geometry check', 'SDK geometry check'):
            string(s)
        pack('i', len(vertices))
        for row in vertices:
            pack('8fBif', *row)
        pack('i', len(indices))
        pack(f'{len(indices)}I', *indices)
        pack('ii', 0, 1)  # No textures, one double-sided material.
        string('Marker')
        string('Marker')
        pack('11fB5f', .3, .72, .93, 1., 0., 0., 0., 5., .2, .2, .2, 1, 0., 0., 0., 1., 1.)
        pack('iiBBB', -1, -1, 0, 1, 0)
        string('')
        pack('ii', len(indices), len(parents))
        lookup = {k: i for i, k in enumerate(parents)}
        for name, parent in parents.items():
            string(name)
            string(name)
            pack('3fiiH3f', *position(name), lookup.get(parent, -1), 0, 0x1a, 0., .1, 0.)
        pack('4i', 0, 0, 0, 0)  # No morphs, display frames, rigid bodies or constraints.
    print(f'PROBE {len(vertices)} vertices, {len(indices) // 3} triangles, {len(parents)} joints')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('sdk', type=Path)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    if args.output.suffix.lower() != '.pmx':
        parser.error('Expected an unused .pmx output path')
    write_probe(args.sdk, args.output)
