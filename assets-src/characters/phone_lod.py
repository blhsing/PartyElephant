# Blender: the phones' low-poly avatar drivers (web/play/js/models3d.js, docs/PHONE_MODELS.md, Graphics "Low" and far karts).
# For each game/assets/characters/<id>.glb: the skinned chibi posed in the first frame of hold_loop (hands on the wheel, the pose the phone
# bakes on the CPU for the full model), the armature applied, decimated (collapse) to about TARGET triangles, the face atlas scaled to TEX px,
# exported as a static glb (no skin, no animation) to game/assets/characters/lod/<id>.glb. The folder has a .gdignore: the TV never uses it.
#
#   powershell -ExecutionPolicy Bypass -File tools/run_blender.ps1 -b --factory-startup --python assets-src/characters/phone_lod.py -- [ids=a,b] [target=2000] [tex=256]
import bpy, os, sys, glob

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
SRC = os.path.join(ROOT, 'game', 'assets', 'characters')
DST = os.path.join(SRC, 'lod')

argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
opt = dict(a.split('=', 1) for a in argv if '=' in a)
TARGET = int(opt.get('target', 2000))
TEX = int(opt.get('tex', 256))
ids = opt['ids'].split(',') if 'ids' in opt else None


def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def pose_hold(arm):
    act = next((a for a in bpy.data.actions if a.name.startswith('hold_loop') or a.name.split('|')[-1].startswith('hold_loop')), None)
    if act is None:
        act = next((a for a in bpy.data.actions if 'hold' in a.name), None)
    if act is None:
        raise RuntimeError('no hold_loop action: ' + ', '.join(a.name for a in bpy.data.actions))
    ad = arm.animation_data or arm.animation_data_create()
    for tr in list(ad.nla_tracks):
        ad.nla_tracks.remove(tr)
    ad.action = act
    if hasattr(ad, 'action_slot') and getattr(act, 'slots', None) and len(act.slots):
        ad.action_slot = act.slots[0]
    f0 = act.frame_range[0]
    bpy.context.scene.frame_set(int(f0), subframe=f0 - int(f0))
    return act.name, f0


def one(path):
    aid = os.path.splitext(os.path.basename(path))[0]
    clear()
    bpy.ops.import_scene.gltf(filepath=path)
    arm = next((o for o in bpy.data.objects if o.type == 'ARMATURE'), None)
    # the skinned body only (the importer also makes an icosphere bone shape in its hidden "glTF_not_exported" collection)
    meshes = [o for o in bpy.data.objects if o.type == 'MESH' and not any('not_exported' in c.name for c in o.users_collection)]
    if not meshes:
        raise RuntimeError('no mesh in ' + path)
    clip = pose_hold(arm) if arm else ('-', 0)
    dg = bpy.context.evaluated_depsgraph_get()
    tris0 = 0
    baked = []
    for o in meshes:
        ev = o.evaluated_get(dg)
        me = bpy.data.meshes.new_from_object(ev, preserve_all_data_layers=True, depsgraph=dg)
        me.transform(o.matrix_world)          # posed vertices in world space (the armature's own transform included)
        tris0 += sum(len(p.vertices) - 2 for p in me.polygons)
        nob = bpy.data.objects.new(aid, me)
        bpy.context.scene.collection.objects.link(nob)
        baked.append(nob)
    for o in list(bpy.data.objects):
        if o not in baked:
            bpy.data.objects.remove(o, do_unlink=True)
    if len(baked) > 1:
        bpy.ops.object.select_all(action='DESELECT')
        for o in baked:
            o.select_set(True)
        bpy.context.view_layer.objects.active = baked[0]
        bpy.ops.object.join()
    ob = baked[0]
    ob.name = aid
    ob.data.name = aid
    ratio = min(1.0, TARGET / max(1, tris0))
    if ratio < 1.0:
        m = ob.modifiers.new('decimate', 'DECIMATE')
        m.decimate_type = 'COLLAPSE'
        m.ratio = ratio
        m.use_collapse_triangulate = True
        bpy.context.view_layer.objects.active = ob
        ob.select_set(True)
        bpy.ops.object.modifier_apply(modifier=m.name)
    tris1 = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    for img in bpy.data.images:
        if img.size[0] > TEX:
            img.scale(TEX, max(1, round(img.size[1] * TEX / img.size[0])))
    os.makedirs(DST, exist_ok=True)
    out = os.path.join(DST, aid + '.glb')
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.ops.export_scene.gltf(filepath=out, export_format='GLB', use_selection=True, export_animations=False, export_skins=False,
                              export_yup=True, export_apply=True, export_image_format='AUTO', export_materials='EXPORT',
                              export_cameras=False, export_lights=False, export_morph=False, export_tangents=False,
                              export_attributes=False, export_extras=False)
    print('LOD %s clip=%s f0=%s tris %d -> %d  %d -> %d bytes' % (aid, clip[0], clip[1], tris0, tris1, os.path.getsize(path), os.path.getsize(out)))


def main():
    os.makedirs(DST, exist_ok=True)
    ign = os.path.join(DST, '.gdignore')
    if not os.path.exists(ign):
        open(ign, 'w').close()
    files = sorted(glob.glob(os.path.join(SRC, '?-*-??.glb')))
    if ids:
        files = [f for f in files if os.path.splitext(os.path.basename(f))[0] in ids]
    for f in files:
        one(f)
    print('DONE', len(files))


main()
