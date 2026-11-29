import sys, json, struct
for p in sys.argv[1:]:
    b = open(p, 'rb').read()
    n = struct.unpack('<I', b[12:16])[0]
    j = json.loads(b[20:20 + n])
    acc, bv = j['accessors'], j['bufferViews']
    used = {}
    def add(k, a):
        v = acc[a].get('bufferView')
        if v is not None: used.setdefault(k, set()).add(v)
    for m in j['meshes']:
        for pr in m['primitives']:
            for a in pr['attributes'].values(): add('mesh', a)
            add('mesh', pr['indices'])
    for an in j.get('animations', []):
        for s in an['samplers']: add('anim', s['input']); add('anim', s['output'])
    for im in j.get('images', []): used.setdefault('image', set()).add(im['bufferView'])
    print(p, len(b), {k: sum(bv[i]['byteLength'] for i in v) for k, v in used.items()})
    print('  anims:', [(a['name'], len(a['channels'])) for a in j.get('animations', [])])
    print('  nodes:', len(j['nodes']), 'joints:', len(j['skins'][0]['joints']) if j.get('skins') else 0, 'mats:', [m['name'] for m in j['materials']])
