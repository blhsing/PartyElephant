# One-off editor (2026-11-29): adds the shared gesture library to build_chibi.py. Idempotent, kept for the record.
import os
p = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'build_chibi.py')
s = open(p, encoding='utf-8').read()
if 'ALL_ANIMS' in s:
    print('already patched')
    raise SystemExit


def rep(a, b):
    global s
    assert a in s, a
    s = s.replace(a, b, 1)


rep("defs = _load('chibi_defs')", "defs = _load('chibi_defs')\ngest = _load('gestures')")
rep("""def make_animations(arm):
    rest = _rest(arm)
    arm.animation_data_create()
    ad = arm.animation_data
    for name, (length, loop, keys) in ANIMS.items():""", """ALL_ANIMS = dict(ANIMS)
ALL_ANIMS.update(gest.GESTURES)       # base clips + shared gestures = anim_lib.glb


def make_animations(arm, anims=None):
    rest = _rest(arm)
    arm.animation_data_create()
    ad = arm.animation_data
    for name, (length, loop, keys) in (anims or ANIMS).items():""")
rep("    rest = make_animations(arm)", "    rest = make_animations(arm, ALL_ANIMS if opts.get('gest') else ANIMS)")
rep("""            for name, (length, loop, keys) in ANIMS.items():
                arm.animation_data.action = bpy.data.actions[name]""", """            for name, (length, loop, keys) in (gest.GESTURES if opts.get('gest') else ANIMS).items():
                arm.animation_data.action = bpy.data.actions[name]""")
rep("""def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []""", """def build_lib(opts):
    \"\"\"game/assets/characters/anim_lib.glb: the skeleton, a one-triangle skinned mesh (so Godot imports a Skeleton3D
    with the same node path as the avatars: Chibi/Skeleton3D) and every clip of ALL_ANIMS.\"\"\"
    clear_scene()
    bpy.context.scene.render.fps = 30
    me = bpy.data.meshes.new('lib')
    me.from_pydata([(0, 0, 0), (0.001, 0, 0), (0, 0, 0.001)], [], [(0, 1, 2)])
    ob = bpy.data.objects.new('body', me)
    bpy.context.scene.collection.objects.link(ob)
    ob.vertex_groups.new(name='root').add([0, 1, 2], 1.0, 'REPLACE')
    arm = make_armature()
    ob.parent = arm
    ob.modifiers.new('Armature', 'ARMATURE').object = arm
    make_animations(arm, ALL_ANIMS)
    out = os.path.join(opts['glbdir'], 'anim_lib.glb')
    for o in bpy.context.scene.objects:
        o.select_set(o in (ob, arm))
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.gltf(filepath=out, export_format='GLB', use_selection=True, export_animations=True,
                              export_animation_mode='NLA_TRACKS', export_yup=True, export_apply=False, export_skins=True,
                              export_materials='NONE', export_optimize_animation_size=True, export_force_sampling=True,
                              export_frame_step=2, export_cameras=False, export_lights=False, export_morph=False,
                              export_tangents=False, export_attributes=False, export_extras=False)
    print('LIB', out, os.path.getsize(out), len(ALL_ANIMS))


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []""")
rep("    avs = [a for a in defs.AVATARS if ids is None or a['id'] in ids]",
    """    opts['gest'] = '--gest' in argv
    if '--lib' in argv:
        os.makedirs(opts['glbdir'], exist_ok=True)
        build_lib(opts)
        return
    avs = [a for a in defs.AVATARS if ids is None or a['id'] in ids]""")
open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('patched')
