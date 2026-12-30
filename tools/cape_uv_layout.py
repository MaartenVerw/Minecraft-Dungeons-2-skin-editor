"""
Maintainer tool: check the cape layout in CapeModel.cs against the game's cape meshes.

    mcd2skin iodump Cape <dir>        # copy the cape packages out of your own game
    python tools/cape_uv_layout.py <dir>

Traces every texel the two cape meshes sample to its side of the cape and prints a map of the 32x16
texture (O outside, I inside, L/R left/right edge, T top, B bottom), plus the direction the outside, inside,
top and bottom run in. Requires numpy.

Mesh space: x+ = the hero's right, y- = outside, z+ = down; 6.25 units per
cape pixel. The byte offsets are for game 1.2.2.0 and are checked against the element counts before use.
"""
import os
import struct
import sys
import numpy as np

# index data offset/count, position data offset, vertex count, uv data offset (each after stride + count)
MESHES = {'SK_Cape': (1654, 540, 2750, 123, 5244), 'SK_SliceSlayerCape': (1744, 996, 3752, 351, 10806)}
SIDE = {'x+': 'L', 'x-': 'R', 'y+': 'O', 'y-': 'I', 'z+': 'T', 'z-': 'B'}


def trace(path, io, ni, po, nv, uo):
    b = open(path, 'rb').read()
    if [struct.unpack_from('<II', b, o) for o in (io, po, uo)] != [(2, ni), (12, nv), (4, nv)]:
        sys.exit(f'{path}: layout changed, update MESHES first')
    idx = np.frombuffer(b, '<u2', ni, io + 8).reshape(-1, 3)
    pos = np.frombuffer(b, '<f4', nv * 3, po + 8).reshape(-1, 3)
    uv = np.frombuffer(b, '<f2', nv * 2, uo + 8).reshape(-1, 2).astype(float) * [32, 16]
    r = np.linspace(.01, .98, 60)
    a, c = np.meshgrid(r, r)
    k = a + c < .995
    bary = np.c_[1 - a[k] - c[k], a[k], c[k]]
    hits = {}
    for t in idx:
        n = np.cross(pos[t][1] - pos[t][0], pos[t][2] - pos[t][0])
        if np.linalg.norm(n) < 1e-6:
            continue
        ax = int(np.argmax(np.abs(n)))
        side = SIDE['xyz'[ax] + '+-'[int(n[ax] < 0)]]
        for (x, y), p in zip(np.floor(bary @ uv[t]).astype(int), bary @ pos[t]):
            hits.setdefault((x, y), {}).setdefault(side, []).append(p)
    return hits


def main(folder):
    for name, args in MESHES.items():
        hits = trace(os.path.join(folder, name + '.uasset'), *args)
        rows = [['.'] * 32 for _ in range(16)]
        where = {}
        for (x, y), sides in hits.items():
            if not (0 <= x < 32 and 0 <= y < 16):
                continue
            # a drip's walls reuse the outside's texels: the flat sides win
            s = next((f for f in 'OI' if len(sides.get(f, [])) > sum(map(len, sides.values())) / 4), max(sides, key=lambda f: len(sides[f])))
            rows[y][x] = s
            where.setdefault(s, []).append((x, y, np.mean(sides[s], 0)[0]))
        print(name)
        print('\n'.join('  ' + ''.join(r) for r in rows))
        for s in 'OITB':
            pts = where.get(s, [])
            if len(pts) >= 10:
                along = 0 if s in 'OI' else 1
                slope = np.polyfit([p[along] for p in pts], [p[2] for p in pts], 1)[0]
                print(f'  {s}: mesh x {"rises" if slope > 0 else "falls"} with texture {"xy"[along]}')


if __name__ == '__main__':
    main(sys.argv[1])
