"""Jingle Rally item boxes: a wrapped present that sits on the road (rally_itembox_0..6, rally_itembox_risky).

A 0.88 m carton with rolled (bevelled) edges, a 0.92 m lid that overlaps it (the seam shows as a shadow line), two satin ribbons with real
thickness crossing over the lid and running down every side to the road, a full looped bow (twisted six-sided loops, a cinched knot) and two
flared tails that drape over the front edge. Origin at the centre of the footprint on the ground (z = 0); the game seats that point on the
road and tilts the box to the road normal, so the base must stay flat at z = 0.

Materials (wired here, so the pipeline's texture pass is off):
  ItemWrap<n>   textures/itembox/itembox_<style>_d.jpg (full-colour print, script-drawn) + the CC0 paper normal / ORM (textures/1024/paper_*)
  ItemSatin<n>  the CC0 silk set (textures/real/silk_*) x the ribbon colour; low roughness, a sheen layer (KHR_materials_sheen)
  ItemBow<n>    the same silk x the bow colour
The UVs are box-projected (one 0.9 m tile per face for the paper, so each face shows one full print repeat).
Built by assets-src/rally/build.ps1 (Blender only through tools/run_blender.ps1); installed with assets-src/rally/install_itemboxes.ps1.
"""
import os
from math import cos, sin, pi, hypot, sqrt

import bpy
import rally_common as c
import rally_deco_kit as d
import rally_texture as rt
import wkkit_gifts as g
from rally_props_kit import Mesh

HERE = os.path.dirname(os.path.abspath(__file__))
TEX = os.path.join(HERE, "textures")

# style: (print name, ribbon hex, bow hex)  -- same order and colours as RallyTrackScene.BoxStyles; 7 = the risky shortcut box
STYLES = [
    ("red_gold", "E8B23A", "F4C44C"),
    ("green_holly", "D8262C", "E8352F"),
    ("blue_snow", "E4EAF4", "FFFFFF"),
    ("purple_dots", "FF9EC8", "FFB3D6"),
    ("candy", "C9202B", "D8362F"),
    ("orange_dots", "2B6CC4", "3A83E0"),
    ("teal_stripes", "E8B23A", "F4C44C"),
    ("risky", "FFFFFF", "FFFFFF"),
]

BODY = .88          # carton width
LID = .92           # lid width (overlaps the carton by 2 cm a side)
LID_LOW, TOP = .705, .895
THICK, WIDTH = .009, .115     # ribbon section


def band(m, mat, lift):
    """One ribbon around the box in the XZ plane (crossing the lid along X), from the road up one side, over the lid, down the other."""
    o = THICK / 2 + .002 + lift
    hb, hl, r = BODY / 2, LID / 2, .03
    half = [(-hb - o, .004), (-hb - o, .45), (-hb - o, .672), (-(hb + hl) / 2 - o, LID_LOW + .004), (-hl - o, LID_LOW + .03), (-hl - o, TOP - r)]
    for k in range(1, 6):
        a = pi - k * (pi / 2) / 6
        half.append((-hl + r + (r + o) * cos(a), TOP - r + (r + o) * sin(a)))
    half.append((-hl + r, TOP + o))
    half.append((-.2, TOP + o + .002))
    path = half + [(-x, z) for x, z in reversed(half)]
    m.sweep([(x, 0, z) for x, z in path], c.rounded(THICK, WIDTH, THICK * .45, 2), mat)


def tail(m, mat, s):
    """A flared satin tail from the knot across the lid and over the front edge; s = -1 / +1 for the two sides."""
    hl = LID / 2
    pts = [(.02, -.03, TOP + .03), (.07, -.12, TOP + .016), (.12, -.22, TOP + .012), (.165, -.33, TOP + .011), (.19, -.41, TOP + .009),
           (.2, -hl - .004, TOP - .025), (.205, -hl - .008, TOP - .085), (.215, -hl - .008, TOP - .15)]
    rows = []
    n = len(pts)
    for i, (x, y, z) in enumerate(pts):
        a, b = pts[max(0, i - 1)], pts[min(n - 1, i + 1)]
        tx, ty, tz = b[0] - a[0], b[1] - a[1], b[2] - a[2]
        L = sqrt(tx * tx + ty * ty + tz * tz); tx, ty, tz = tx / L, ty / L, tz / L
        # surface normal: up on the lid, forward (-Y) once over the edge
        f = min(1, max(0, (TOP - .005 - z) / .03))
        nx, ny, nz = 0, -f, 1 - f
        nl = sqrt(ny * ny + nz * nz); ny, nz = ny / nl, nz / nl
        wx, wy, wz = ny * tz - nz * ty, nz * tx - nx * tz, nx * ty - ny * tx      # width direction = N x T
        wl = sqrt(wx * wx + wy * wy + wz * wz); wx, wy, wz = wx / wl, wy / wl, wz / wl
        t = i / (n - 1)
        w = .036 + .026 * t                         # flares toward the cut end
        lift = .003 + .002 * sin(t * pi * 2)       # a gentle ripple
        row = []
        for u, v in ((-1, 0), (1, 0), (1, 1), (-1, 1)):
            hh = v * THICK * .8 + lift
            row.append((s * (x + wx * u * w + nx * hh), y + wy * u * w + ny * hh, z + wz * u * w + nz * hh))
        rows.append(row)
    m.stack(rows, mat)


def build_box(asset, style):
    name, rib, bowc = STYLES[style]
    root = c.new_root(asset)
    wrap, satin, bowm = "ItemWrap%d" % style, "ItemSatin%d" % style, "ItemBow%d" % style
    c.define(wrap, "FFFFFF", .62, coat=0)
    c.define(satin, rib, .3, coat=0)
    c.define(bowm, bowc, .3, coat=0)
    m = Mesh()
    # carton and lid: rounded corners and rolled top / bottom edges
    m.box((0, 0, (LID_LOW + .02) / 2), (BODY, BODY, LID_LOW + .02), wrap, bevel=.022, corner=.03, steps=3)
    m.box((0, 0, (LID_LOW + TOP) / 2), (LID, LID, TOP - LID_LOW), wrap, bevel=.024, corner=.034, steps=3)
    # the two ribbons (the second one rides on the first where they cross)
    band(m, satin, 0)
    start = len(m.verts)
    band(m, satin, THICK * .95)
    d.turned(m, start, (0, 0, 0), pi / 2)
    # the bow: two twisted loops and the cinched knot (wkkit_gifts.bow), then thick tails
    start = len(m.verts)
    g.bow(m, (0, .02, TOP + 2 * THICK), .38, bowm, angle=0, fine=False, tails=False, segments=22)
    for s in (-1, 1):
        tail(m, bowm, s)
    obj = m.emit("Box", root)
    finish(obj, style)
    return root


def _img(path, name, srgb):
    img = bpy.data.images.load(path, check_existing=True)
    img.name = name
    img.colorspace_settings.name = 'sRGB' if srgb else 'Non-Color'
    return img


def wire(mat, d_img, n_img, orm_img, colour=None, sheen=0.0, normal_strength=1.0):
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    uv = nt.nodes.new('ShaderNodeUVMap'); uv.uv_map = "UVMap"
    td = nt.nodes.new('ShaderNodeTexImage'); td.image = d_img
    to = nt.nodes.new('ShaderNodeTexImage'); to.image = orm_img
    tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = n_img
    for t in (td, to, tn):
        nt.links.new(uv.outputs['UV'], t.inputs['Vector'])
    if colour is None:
        nt.links.new(td.outputs['Color'], bsdf.inputs['Base Color'])
    else:
        mix = nt.nodes.new('ShaderNodeMix'); mix.name = mix.label = "TintMix"
        mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'; mix.inputs[0].default_value = 1.0
        mix.inputs[7].default_value = colour
        nt.links.new(td.outputs['Color'], mix.inputs[6])
        nt.links.new(mix.outputs[2], bsdf.inputs['Base Color'])
    sep = nt.nodes.new('ShaderNodeSeparateColor')
    nt.links.new(to.outputs['Color'], sep.inputs['Color'])
    nt.links.new(sep.outputs['Green'], bsdf.inputs['Roughness'])
    nt.links.new(sep.outputs['Blue'], bsdf.inputs['Metallic'])
    nm = nt.nodes.new('ShaderNodeNormalMap'); nm.uv_map = "UVMap"; nm.inputs['Strength'].default_value = normal_strength
    nt.links.new(tn.outputs['Color'], nm.inputs['Color'])
    nt.links.new(nm.outputs['Normal'], bsdf.inputs['Normal'])
    if sheen and 'Sheen Weight' in bsdf.inputs:
        bsdf.inputs['Sheen Weight'].default_value = sheen
        bsdf.inputs['Sheen Roughness'].default_value = .35
        bsdf.inputs['Sheen Tint'].default_value = (1, 1, 1, 1)
    for k in ('Coat Weight',):
        if k in bsdf.inputs:
            bsdf.inputs[k].default_value = 0


def finish(obj, style):
    name = STYLES[style][0]
    # UVs: box projection, one 0.9 m tile per face for the print, 0.35 m for the satin weave
    classes = {}
    for ms in obj.material_slots:
        mn = ms.material.name
        classes[mn] = "wrap_item" if "Wrap" in mn else "felt"
    rt.TILE["felt"] = .35
    rt.project_uvs(obj, classes, 1.0)
    # the paper again, unmirrored: seen from outside every side face reads left to right, upright (the shared box projection mirrors
    # two of the four sides, which shows on the question marks of the risky box)
    me = obj.data
    layer = me.uv_layers["UVMap"]
    for poly in me.polygons:
        if "Wrap" not in me.materials[poly.material_index].name:
            continue
        for li in poly.loop_indices:
            p = me.vertices[me.loops[li].vertex_index].co
            nrm = me.vertices[me.loops[li].vertex_index].normal if poly.use_smooth else poly.normal
            ax = max(range(3), key=lambda i: abs(nrm[i]))
            sg = 1 if nrm[ax] >= 0 else -1
            if ax == 0:
                u, v = p.y * sg, p.z
            elif ax == 1:
                u, v = -p.x * sg, p.z
            else:
                u, v = p.x, p.y * sg
            layer.data[li].uv = (u / .9 + .5, v / .9)
    paper_n = _img(os.path.join(TEX, "1024", "paper_n.jpg"), "paper_n", False)
    paper_orm = _img(os.path.join(TEX, "1024", "paper_orm.jpg"), "paper_orm", False)
    silk_d = _img(os.path.join(TEX, "real", "silk_d.jpg"), "silk_d", True)
    silk_n = _img(os.path.join(TEX, "real", "silk_n.jpg"), "silk_n", False)
    silk_orm = _img(os.path.join(TEX, "real", "silk_orm.jpg"), "silk_orm", False)
    wrap_d = _img(os.path.join(TEX, "itembox", "itembox_%s_d.jpg" % name), "itembox_%s_d" % name, True)
    for ms in obj.material_slots:
        mat = ms.material
        bsdf = next(n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        col = tuple(bsdf.inputs['Base Color'].default_value)
        if "Wrap" in mat.name:
            wire(mat, wrap_d, paper_n, paper_orm, None, 0, .6)
        else:
            wire(mat, silk_d, silk_n, silk_orm, col, .5, .8)
