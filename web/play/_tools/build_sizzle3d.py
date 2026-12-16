# Builds the phone's Sizzle Cube 3D assets (web/play/sizzle3d/) from the game's avatars. Not needed at runtime; run
# it again after the avatars, faces or animation library change:
#
#   uv run --no-project --with pillow python web/play/_tools/build_sizzle3d.py
#
# Inputs:  game/assets/characters/<id>.glb (mesh, skin, atlas), anim_lib.glb (clips), faces/<id>.webp, _shared.webp,
#          faces/faces.json (expression layers, same rules as chibi_toon.gdshader / AvatarActor.ApplyFace).
# Outputs: sizzle3d/av/<id>.bin   skinned mesh + skeleton ("PEM1", below)
#          sizzle3d/av/<id>.webp  1024x1024: the atlas's body strip + the avatar's expressions pre-composed
#          sizzle3d/anims.bin     the clips the phone plays ("PEA1"), resampled at 30 fps
#          sizzle3d/emotes.webp   the emote stickers the expressions pop (128 px each)
#          sizzle3d/index.json    layout of the above (face cells, emotes) for sizzle3d.js
#
# Binary files are zlib streams (the phone inflates them with DecompressionStream('deflate'), or a small JS inflater
# on older browsers) of: "PEM1"/"PEA1" (4 bytes), u32 json length, json (utf-8, space-padded to 4 bytes), then the
# data blob; offsets in the json are bytes into the blob.
import io
import json
import math
import os
import struct
import zlib

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
PLAY = os.path.dirname(HERE)
ROOT = os.path.dirname(os.path.dirname(PLAY))
CHAR = os.path.join(ROOT, 'game', 'assets', 'characters')
FACES = os.path.join(CHAR, 'faces')
OUT = os.path.join(PLAY, 'sizzle3d')
os.makedirs(os.path.join(OUT, 'av'), exist_ok=True)

FPS = 30
# Clips the phone's avatar uses (Sizzle's moods in every avatar style, MgChibi / AvatarActor names)
CLIPS = ['idle', 'effort', 'fidget', 'shock', 'cheer', 'fist_pump', 'slump', 'dance', 'wave', 'cry', 'head_in_hands',
         'clap', 'win', 'point', 'taunt', 'rub_hands', 'pout']
# Expressions (AvatarFaces names) and whether a blink frame is made (eyes that can blink: AvatarFaces.CanBlink).
# smug / laughing / pouty are the cool / evil styles' cheer, victory and sad faces. 18 cells: 11 open + 7 blinks.
EXPRESSIONS = ['neutral', 'effort', 'nervous', 'happy', 'surprised', 'disappointed', 'cheering', 'crying', 'smug',
               'laughing', 'pouty']
BLINKABLE = {'open', 'half', 'wide', 'side', 'sparkle', 'teary', 'narrow'}
NO_BLINK = {'crying', 'pouty'}
EMOTES = ['sparkle', 'exclaim', 'gloom', 'tear', 'anger', 'note', 'steam']
TEX = 1024
CELL_W, CELL_H = 256, 192            # an expression frame: the 512x384 face area at half size
STRIP_Y = 892                        # atlas rows 380..511 (body) at y = row + 512


def read_glb(path):
    with open(path, 'rb') as fh:
        b = fh.read()
    assert b[:4] == b'glTF'
    jl = struct.unpack_from('<I', b, 12)[0]
    j = json.loads(b[20:20 + jl])
    off = 20 + jl
    bl = struct.unpack_from('<I', b, off)[0]
    return j, b[off + 8:off + 8 + bl]


COMP = {5120: ('b', 1), 5121: ('B', 1), 5122: ('h', 2), 5123: ('H', 2), 5125: ('I', 4), 5126: ('f', 4)}
NCOMP = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4, 'MAT4': 16}


def accessor(j, blob, i):
    a = j['accessors'][i]
    bv = j['bufferViews'][a['bufferView']]
    fmt, size = COMP[a['componentType']]
    n = NCOMP[a['type']]
    stride = bv.get('byteStride', size * n)
    base = bv.get('byteOffset', 0) + a.get('byteOffset', 0)
    out = []
    for k in range(a['count']):
        v = struct.unpack_from('<' + fmt * n, blob, base + k * stride)
        out.append(v if n > 1 else v[0])
    return out


def pad4(b, fill=b'\0'):
    return b + fill * ((4 - len(b) % 4) % 4)


def write_bin(path, magic, meta, blob):
    js = pad4(json.dumps(meta, separators=(',', ':')).encode('utf-8'), b' ')
    with open(path, 'wb') as fh:
        fh.write(zlib.compress(magic + struct.pack('<I', len(js)) + js + blob, 9))


# ------------------------------------------------------------------ skeleton helpers

def joints_of(j):
    skin = j['skins'][0]
    nodes = j['nodes']
    parent = {}
    for i, n in enumerate(nodes):
        for c in n.get('children', []):
            parent[c] = i
    joints = skin['joints']
    out = []
    for ji in joints:
        n = nodes[ji]
        p = parent.get(ji)
        out.append({
            'name': n['name'],
            'parent': joints.index(p) if p in joints else -1,
            't': [round(x, 6) for x in n.get('translation', [0, 0, 0])],
            'r': [round(x, 7) for x in n.get('rotation', [0, 0, 0, 1])],
            's': [round(x, 6) for x in n.get('scale', [1, 1, 1])],
        })
    # parents must come first (the phone walks the list once)
    order = sorted(range(len(out)), key=lambda k: depth(out, k))
    return out, joints, order


def depth(js, k):
    d = 0
    while js[k]['parent'] >= 0:
        k = js[k]['parent']
        d += 1
    return d


# ------------------------------------------------------------------ mesh

def build_mesh(av_id):
    j, blob = read_glb(os.path.join(CHAR, av_id + '.glb'))
    prim = j['meshes'][0]['primitives'][0]
    at = prim['attributes']
    pos = accessor(j, blob, at['POSITION'])
    nrm = accessor(j, blob, at['NORMAL'])
    uv = accessor(j, blob, at['TEXCOORD_0'])
    jn = accessor(j, blob, at['JOINTS_0'])
    wt = accessor(j, blob, at['WEIGHTS_0'])
    idx = accessor(j, blob, prim['indices'])
    ibm = accessor(j, blob, j['skins'][0]['inverseBindMatrices'])
    joints, joint_nodes, order = joints_of(j)
    # reorder joints so parents come first; remap vertex joint indices
    remap = {old: new for new, old in enumerate(order)}
    joints = [dict(joints[o], parent=remap[joints[o]['parent']] if joints[o]['parent'] >= 0 else -1) for o in order]
    ibm = [ibm[o] for o in order]
    n = len(pos)
    lo = [min(p[k] for p in pos) for k in range(3)]
    hi = [max(p[k] for p in pos) for k in range(3)]
    sc = [max(1e-6, hi[k] - lo[k]) for k in range(3)]
    # planar arrays, each 4-byte aligned: pos u16x3 (normalized to posMin + posScale), nrm i8x3, uv u16x2 (normalized),
    # skin u8x3 = two joints and the first joint's weight (normalized; the second gets the rest: the chibis use at
    # most two influences per vertex), inverse bind matrices f32x16, indices u16
    b = bytearray()
    off = {}
    off['pos'] = len(b)
    for p in pos:
        b += struct.pack('<3H', *[int(round((p[k] - lo[k]) / sc[k] * 65535)) for k in range(3)])
    b = bytearray(pad4(bytes(b)))
    off['nrm'] = len(b)
    for v in nrm:
        l = math.sqrt(sum(x * x for x in v)) or 1
        b += struct.pack('<3b', *[max(-127, min(127, int(round(x / l * 127)))) for x in v])
    b = bytearray(pad4(bytes(b)))
    off['uv'] = len(b)
    for v in uv:
        b += struct.pack('<2H', *[max(0, min(65535, int(round(x * 65535)))) for x in v])
    off['skin'] = len(b)
    for jv, wv in zip(jn, wt):
        inf = sorted(zip(wv, jv), reverse=True)[:2]
        assert sum(w for w, _ in sorted(zip(wv, jv), reverse=True)[2:]) < 0.01, 'more than two influences'
        s = sum(w for w, _ in inf) or 1
        j0, j1 = remap[inf[0][1]], remap[inf[1][1]] if inf[1][0] > 0 else remap[inf[0][1]]
        b += struct.pack('<3B', j0, j1, int(round(inf[0][0] / s * 255)))
    b = bytearray(pad4(bytes(b)))
    off['ibm'] = len(b)
    for m in ibm:
        b += struct.pack('<16f', *m)
    off['idx'] = len(b)
    for i in idx:
        b += struct.pack('<H', i)
    b = pad4(bytes(b))
    meta = {'verts': n, 'indices': len(idx), 'posMin': lo, 'posScale': sc, 'joints': joints, 'off': off}
    write_bin(os.path.join(OUT, 'av', av_id + '.bin'), b'PEM1', meta, b)
    # the atlas (embedded PNG)
    img = j['images'][0]
    bv = j['bufferViews'][img['bufferView']]
    atlas = Image.open(io.BytesIO(blob[bv.get('byteOffset', 0):bv.get('byteOffset', 0) + bv['byteLength']])).convert('RGB')
    return atlas, [jt['name'] for jt in joints]


# ------------------------------------------------------------------ animations

def sample(times, values, interp, t, is_rot):
    if t <= times[0] or len(times) == 1:
        return values[0]
    if t >= times[-1]:
        return values[-1]
    k = 0
    while k + 1 < len(times) and times[k + 1] < t:
        k += 1
    a, b2 = values[k], values[k + 1]
    if interp == 'STEP':
        return a
    u = (t - times[k]) / max(1e-9, times[k + 1] - times[k])
    if is_rot:
        d = sum(x * y for x, y in zip(a, b2))
        if d < 0:
            b2 = [-x for x in b2]
        v = [x + (y - x) * u for x, y in zip(a, b2)]
        l = math.sqrt(sum(x * x for x in v)) or 1
        return [x / l for x in v]
    return [x + (y - x) * u for x, y in zip(a, b2)]


def build_anims(joint_names):
    j, blob = read_glb(os.path.join(CHAR, 'anim_lib.glb'))
    nodes = j['nodes']
    rest = {n['name']: n for n in nodes}
    clips = []
    b = bytearray()
    kept = dropped_const = 0
    for a in j['animations']:
        name = a['name']
        loop = name.endswith('_loop')
        base = name[:-5] if loop else name
        if base not in CLIPS:
            continue
        end = 0
        chans = []
        for c in a['channels']:
            s = a['samplers'][c['sampler']]
            times = accessor(j, blob, s['input'])
            vals = [list(v) for v in accessor(j, blob, s['output'])]
            end = max(end, times[-1])
            chans.append((nodes[c['target']['node']]['name'], c['target']['path'], times, vals, s.get('interpolation', 'LINEAR')))
        frames = max(1, int(round(end * FPS)) + 1)
        tracks = []
        for jname in joint_names:
            tr = {'j': joint_names.index(jname)}
            for (nname, path, times, vals, interp) in chans:
                if nname != jname or path not in ('rotation', 'translation', 'scale'):
                    continue
                seq = [sample(times, vals, interp, f / FPS, path == 'rotation') for f in range(frames)]
                restv = rest[jname].get(path, [0, 0, 0, 1] if path == 'rotation' else [1, 1, 1] if path == 'scale' else [0, 0, 0])
                const = all(max(abs(x - y) for x, y in zip(v, seq[0])) < 1e-5 for v in seq)
                same_rest = max(abs(x - y) for x, y in zip(seq[0], restv)) < (2e-4 if path != 'rotation' else 2e-4)
                if path == 'rotation' and not same_rest and sum(x * y for x, y in zip(seq[0], restv)) < 0:
                    same_rest = max(abs(-x - y) for x, y in zip(seq[0], restv)) < 2e-4
                # Godot imports with remove_immutable_tracks: a track that never changes is dropped (the avatar's own
                # rest pose stays). Same here, so the phone poses the body exactly as the TV does.
                if const:
                    dropped_const += 1
                    continue
                kept += 1
                key = {'rotation': 'r', 'translation': 't', 'scale': 's'}[path]
                tr[key] = len(b)
                if path == 'rotation':
                    for v in seq:
                        if v[3] < 0:
                            v = [-x for x in v]
                        b += struct.pack('<4h', *[max(-32767, min(32767, int(round(x * 32767)))) for x in v])
                else:
                    for v in seq:
                        b += struct.pack('<3f', *v)
            if len(tr) > 1:
                tracks.append(tr)
        clips.append({'name': base, 'loop': loop, 'frames': frames, 'len': end, 'tracks': tracks})
    missing = set(CLIPS) - {c['name'] for c in clips}
    assert not missing, missing
    write_bin(os.path.join(OUT, 'anims.bin'), b'PEA1', {'fps': FPS, 'joints': joint_names, 'clips': clips}, pad4(bytes(b)))
    print(f'anims.bin: {len(clips)} clips, {kept} tracks kept, {dropped_const} constant tracks dropped, '
          f'{os.path.getsize(os.path.join(OUT, "anims.bin")) / 1024:.1f} KB')


# ------------------------------------------------------------------ expressions (same layering as chibi_toon.gdshader)

def crop(img, x, y, w, h):
    return img.crop((int(x), int(y), int(x) + w, int(y) + h))


def compose_face(face, shared, F, info, look, blink):
    out = crop(face, 0, 0, 512, 384).convert('RGBA')
    eyes = look['eyes']
    if blink and eyes in BLINKABLE:
        eyes = 'closed'
    dy = F['eyeDstY']
    if eyes in F['eyes']:
        x, y = F['eyes'][eyes]
        out.alpha_composite(crop(face, x, y, 512, 216), (0, dy))
    elif eyes in F['sharedEyes']:
        x, y = F['sharedEyes'][eyes]
        out.alpha_composite(crop(shared, x, y, 512, 216), (0, dy))
    if info.get('over'):
        x, y = F['eyes']['over']
        out.alpha_composite(crop(face, x, y, 512, 216), (0, dy))
    bx, by = F['brows'][look['brows'] or info.get('brow', 'soft')]
    top = int(round(info.get('browTop', 30) - look['browDy'] * F['pxPerDegree']))
    brow = crop(shared, bx, by, 512, 80)
    if top < 0:
        brow = brow.crop((0, -top, 512, 80))
        top = 0
    out.alpha_composite(brow, (0, top))
    mx, my = F['mouths'][look['mouth'] or info.get('mouth', 'smile')]
    out.alpha_composite(crop(shared, mx, my, 256, 128), tuple(F['mouthDst']))
    if look['fx']:
        fx, fy = F['fx'][look['fx']]
        out.alpha_composite(crop(shared, fx, fy, 512, 384), (0, 0))
    return out.convert('RGB')


def cells():
    # 4 x 4 grid of 256 x 192 above y = 768, then two cells on the right of the next row (the body strip is bottom-left)
    out = [(c * CELL_W, r * CELL_H) for r in range(4) for c in range(4)]
    out += [(512, 768), (768, 768)]
    return out


def main():
    with open(os.path.join(FACES, 'faces.json'), encoding='utf-8') as fh:
        F = json.load(fh)
    with open(os.path.join(ROOT, 'data', 'avatars.json'), encoding='utf-8') as fh:
        ids = [a['id'] for a in json.load(fh)]
    shared = Image.open(os.path.join(FACES, '_shared.webp')).convert('RGBA')
    frames = []
    for e in EXPRESSIONS:
        frames.append((e, False))
    for e in EXPRESSIONS:
        if e not in NO_BLINK and F['expressions'][e]['eyes'] in BLINKABLE:
            frames.append((e, True))
    slots = cells()
    assert len(frames) <= len(slots)
    layout = {}
    for k, (e, blink) in enumerate(frames):
        layout.setdefault(e, {})['blink' if blink else 'open'] = list(slots[k])
    joint_names = None
    total = 0
    for av in ids:
        if not os.path.exists(os.path.join(CHAR, av + '.glb')):
            print('skip (no model):', av)
            continue
        atlas, names = build_mesh(av)
        joint_names = joint_names or names
        assert names == joint_names, 'every avatar must share the skeleton'
        face = Image.open(os.path.join(FACES, av + '.webp')).convert('RGBA')
        info = F['avatars'].get(av, {})
        tex = Image.new('RGB', (TEX, TEX), (40, 30, 50))
        for k, (e, blink) in enumerate(frames):
            img = compose_face(face, shared, F, info, F['expressions'][e], blink).resize((CELL_W, CELL_H), Image.LANCZOS)
            tex.paste(img, slots[k])
        tex.paste(atlas.crop((0, 380, 512, 512)), (0, STRIP_Y))
        p = os.path.join(OUT, 'av', av + '.webp')
        tex.save(p, 'WEBP', quality=82, method=6)
        total += os.path.getsize(p) + os.path.getsize(os.path.join(OUT, 'av', av + '.bin'))
    build_anims(joint_names)
    em = Image.new('RGBA', (128 * len(EMOTES), 128), (0, 0, 0, 0))
    cell = int(F['emoteCell'])
    for k, name in enumerate(EMOTES):
        x, y = F['emotes'][name]
        em.paste(crop(shared, x, y, cell, cell).resize((128, 128), Image.LANCZOS), (k * 128, 0))
    em.save(os.path.join(OUT, 'emotes.webp'), 'WEBP', quality=88, method=6)
    emote_of = {e: F['expressions'][e]['emote'] for e in EXPRESSIONS if F['expressions'][e]['emote'] in EMOTES}
    index = {
        'tex': TEX, 'cell': [CELL_W, CELL_H], 'stripY': STRIP_Y, 'faces': layout,
        'emotes': EMOTES, 'emoteOf': emote_of, 'clips': CLIPS,
    }
    with open(os.path.join(OUT, 'index.json'), 'w', encoding='utf-8', newline='\n') as fh:
        json.dump(index, fh, separators=(',', ':'))
    print(f'{len(ids)} avatars: {total / 1024:.0f} KB in sizzle3d/av (mesh + texture), '
          f'{total / 1024 / max(1, len(ids)):.0f} KB each on average')


if __name__ == '__main__':
    main()
