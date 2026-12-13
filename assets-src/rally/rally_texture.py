"""Texture pass for the rally assets (runs inside the pipeline between build() and export; no asset script has to change).

What it does to every mesh in the scene
  1. UVs: per-face box projection in object space (the dominant axis of the face normal picks the plane), 1 UV unit = one tile of the material's
     class, so texel density is the same everywhere (about 1 m per tile for fine classes). Faces are not welded in UV space (the exporter splits
     them anyway). Curved smooth surfaces can show a faint seam where the dominant axis changes.
  2. Materials: every opaque, non-emissive material is given a texture class (rally_texture.classify) from the CC0 library in textures/<res>/:
        Base Color = detail albedo (greyscale) x material colour   (Mix node MULTIPLY named 'TintMix': the colour is the palette colour or the player tint)
        Metallic/Roughness = <class>_orm.jpg (G roughness remapped to the class range, B metallic) through a Separate Color node
        Normal = <class>_n.jpg through a Normal Map node
     Everything stays glTF-exportable (image texture -> BSDF inputs only; the Mix multiply becomes baseColorFactor). Emissive and alpha materials
     (bulbs, lamps, glass, ice sheets, flames) stay flat on purpose.
  3. Resolution: asset module may set TEX_RES = 1024 (cars, landmarks); default 512. TEXTURES = False opts an asset out.
Tint rule for the game: SLOT_BODY keeps its colour in baseColorFactor; texture is neutral grey detail, so set the material albedo colour as before.
"""
import os, re
import bpy

HERE = os.path.dirname(os.path.abspath(__file__))
TEXDIR = os.path.join(HERE, "textures")

# class -> metres per texture tile (before the size multiplier)
TILE = {"needles": 1.0, "snow": 1.4, "brick": 1.6, "wood": 1.6, "fabric": .7, "felt": .6, "knit": .6, "leather": .6, "metal": 1.0, "rust": 1.4, "paint": 1.2,
        "rubber": .5, "paper": 1.0, "cardboard": 1.0, "ice": 2.2, "plaster": 1.8, "ginger": 1.2, "bark": 1.6, "stone": 2.2, "plate": 1.2, "wicker": .8}

WRAP_RE = re.compile(r"wrap(plaid|stripe|snow|kraft|foil|dots)(red|green|blue|navy|gold|silver)?")
WRAP_DEFAULT = {"plaid": "red", "stripe": "red", "snow": "navy", "kraft": "", "foil": "gold", "dots": "red"}

RULES = [  # (regex on material name without the TRIM_ prefix, class), first match wins
    (r"brick|kiln|ashlar|nickbrick|hearth$", "brick"),
    (r"snow|powder|rime|hoar|frost|floe|windcrust|windsnow|windhollow|sugar|icing|snowshade|snowprint", "snow"),
    (r"bark|trunk|cinder|larch|cedar", "bark"),
    (r"wood|oak|ash$|teak|walnut|beech|maple|cherrywood|heartwood|chestnut|espresso|cocoa|grain|timber|plank|dock|shutter|stick|beam|cane$", "wood"),
    (r"leather|hide|bridle|welt|patent|strap|belt|boot|sole", "leather"),
    (r"rubber|tread|tyre|tire", "rubber"),
    (r"knit|cable|fleece|wool|oat|linen|nickwool|fur|pom", "knit"),
    (r"fabric|silk|velvet|satin|mitten|pennant|felt|burlap|hessian|cloth|coat|ribbon|bunting", "fabric"),
    (r"kraft|tag|vellum|paper|wine", "paper"),
    (r"cardboard", "cardboard"),
    (r"stone|rock|granite|limestone|slate|fieldstone|clay|mortar|concrete|soot|coal", "stone"),
    (r"rust|iron|gunmetal|jet|black|steel|castgold|patina|heatshield", "rust"),
    (r"ginger|cookie|biscuit|toast|honey|caramel", "ginger"),
    (r"ice|glacier|crust", "ice"),
    (r"plate|diamond|deck", "plate"),
]


def luminance_sat(rgba):
    r, g, b = rgba[:3]
    mx, mn = max(r, g, b), min(r, g, b)
    return .2126 * r + .7152 * g + .0722 * b, (mx - mn) / (mx + 1e-6)


def classify(mat, bsdf):
    """Return a texture class name for a material, or None to keep it flat."""
    name = mat.name
    if name.endswith("_Outline") or name in ("OUTLINE",):
        return None
    glow = bsdf.inputs["Emission Strength"].default_value if "Emission Strength" in bsdf.inputs else 0
    em = bsdf.inputs["Emission Color"].default_value
    if glow > .25 and (em[0] + em[1] + em[2]) > .05:
        return None
    if bsdf.inputs["Alpha"].default_value < .999:
        return None
    key = re.sub(r"^TRIM_", "", name).lower()
    col = tuple(bsdf.inputs["Base Color"].default_value)
    lum, sat = luminance_sat(col)
    rough = bsdf.inputs["Roughness"].default_value
    metal = bsdf.inputs["Metallic"].default_value
    coat = bsdf.inputs["Coat Weight"].default_value if "Coat Weight" in bsdf.inputs else 0
    if name == "SLOT_BODY":
        return "paint"
    if re.search(r"needle|firCard|fircard|branchcard", key, re.I):
        return "needles"
    mw = WRAP_RE.search(key)
    if mw:
        kind, colr = mw.group(1), mw.group(2) or WRAP_DEFAULT[mw.group(1)]
        cand = "wrap_%s_%s" % (kind, colr) if kind != "kraft" else "wrap_kraft"
        if os.path.exists(os.path.join(TEXDIR, "512", cand + "_d.jpg")):
            return cand
        return "wrap_%s_%s" % (kind, WRAP_DEFAULT[kind]) if kind != "kraft" else "wrap_kraft"
    if metal > .5:
        return "metal" if rough < .6 else "rust"
    for pat, cls in RULES:
        if re.search(pat, key):
            return cls
    # property fallbacks
    if lum > .6 and sat < .2 and rough > .5:
        return "snow"
    if coat > .3:
        return "paint"
    if rough > .8:
        return "fabric" if sat > .25 else "plaster"
    return "plaster"


def size_multiplier():
    mn = [1e9] * 3; mx = [-1e9] * 3
    for o in bpy.context.scene.objects:
        if o.type == 'MESH':
            for c in o.bound_box:
                w = o.matrix_world @ __import__('mathutils').Vector(c)
                for i in range(3):
                    mn[i] = min(mn[i], w[i]); mx[i] = max(mx[i], w[i])
    ext = max(mx[i] - mn[i] for i in range(3)) if mn[0] < 1e8 else 1
    return 3.0 if ext > 30 else (2.0 if ext > 12 else 1.0)


_images = {}


def image(cls, kind, res, srgb):
    key = (cls, kind, res)
    img = _images.get(key)
    if img is None or img.name not in bpy.data.images:
        path = os.path.join(TEXDIR, str(res), "%s_%s.jpg" % (cls, kind))
        img = bpy.data.images.load(path, check_existing=True)
        img.colorspace_settings.name = 'sRGB' if srgb else 'Non-Color'
        img.name = "%s_%s" % (cls, kind)
        _images[key] = img
    return img


def needle_material(mat, res):
    """Alpha-clipped needle card (procedural fir sprig, textures/<res>/fir_card.png): colour x material tint, alpha MASK, rough, two-sided."""
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    colour = tuple(bsdf.inputs["Base Color"].default_value)
    for n in list(nt.nodes):
        if n.type in ('TEX_IMAGE', 'MIX', 'UVMAP'):
            nt.nodes.remove(n)
    key = ("needles", "card", res)
    img = _images.get(key)
    if img is None or img.name not in bpy.data.images:
        img = bpy.data.images.load(os.path.join(TEXDIR, str(res), "fir_card.png"), check_existing=True)
        img.alpha_mode = 'STRAIGHT'
        img.name = "fir_card"
        _images[key] = img
    uv = nt.nodes.new('ShaderNodeUVMap'); uv.uv_map = "UVMap"
    t = nt.nodes.new('ShaderNodeTexImage'); t.image = img
    nt.links.new(uv.outputs['UV'], t.inputs['Vector'])
    mix = nt.nodes.new('ShaderNodeMix'); mix.name = mix.label = "TintMix"
    mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'; mix.inputs[0].default_value = 1.0; mix.inputs[7].default_value = colour
    nt.links.new(t.outputs['Color'], mix.inputs[6])
    nt.links.new(mix.outputs[2], bsdf.inputs['Base Color'])
    nt.links.new(t.outputs['Alpha'], bsdf.inputs['Alpha'])
    bsdf.inputs['Roughness'].default_value = .85
    for attr, val in (('blend_method', 'CLIP'), ('surface_render_method', 'DITHERED'), ('alpha_threshold', .45)):
        try:
            setattr(mat, attr, val)
        except Exception:
            pass
    mat.use_backface_culling = False
    mat["alpha_mode"] = "MASK"
    mat["tex_class"] = "needles"


def texture_material(mat, cls, res):
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    colour = tuple(bsdf.inputs["Base Color"].default_value)
    for n in list(nt.nodes):
        if n.type in ('TEX_IMAGE', 'MIX', 'NORMAL_MAP', 'SEPARATE_COLOR', 'MAPPING', 'TEX_COORD'):
            nt.nodes.remove(n)
    uv = nt.nodes.new('ShaderNodeUVMap'); uv.uv_map = "UVMap"; uv.location = (-1000, 0)
    d = nt.nodes.new('ShaderNodeTexImage'); d.image = image(cls, 'd', res, True); d.location = (-780, 220); d.interpolation = 'Linear'
    o = nt.nodes.new('ShaderNodeTexImage'); o.image = image(cls, 'orm', res, False); o.location = (-780, -60)
    n = nt.nodes.new('ShaderNodeTexImage'); n.image = image(cls, 'n', res, False); n.location = (-780, -340)
    for t in (d, o, n):
        nt.links.new(uv.outputs['UV'], t.inputs['Vector'])
    mix = nt.nodes.new('ShaderNodeMix'); mix.name = mix.label = "TintMix"
    mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'; mix.location = (-480, 220)
    mix.inputs[0].default_value = 1.0
    mix.inputs[7].default_value = colour
    nt.links.new(d.outputs['Color'], mix.inputs[6])
    nt.links.new(mix.outputs[2], bsdf.inputs['Base Color'])
    sep = nt.nodes.new('ShaderNodeSeparateColor'); sep.location = (-480, -60)
    nt.links.new(o.outputs['Color'], sep.inputs['Color'])
    nt.links.new(sep.outputs['Green'], bsdf.inputs['Roughness'])
    nt.links.new(sep.outputs['Blue'], bsdf.inputs['Metallic'])
    nm = nt.nodes.new('ShaderNodeNormalMap'); nm.location = (-480, -340)
    nm.uv_map = "UVMap"
    nt.links.new(n.outputs['Color'], nm.inputs['Color'])
    nt.links.new(nm.outputs['Normal'], bsdf.inputs['Normal'])
    mat["tex_class"] = cls


def project_uvs(obj, classes, mult):
    me = obj.data
    if not me.polygons:
        return
    layer = me.uv_layers.get("UVMap") or me.uv_layers.new(name="UVMap")
    verts = me.vertices
    for poly in me.polygons:
        mat = me.materials[poly.material_index] if poly.material_index < len(me.materials) else None
        cls = classes.get(mat.name) if mat else None
        if cls == "needles" and poly.loop_total == 4:  # needle cards: quad corners root-left, root-right, tip-right, tip-left
            for li, uv in zip(poly.loop_indices, ((0, 0), (1, 0), (1, 1), (0, 1))):
                layer.data[li].uv = uv
            continue
        tile = TILE.get(cls, 1.0 if not (cls or "").startswith("wrap_") else .9) * (1.0 if cls == "needles" else mult)
        fn = poly.normal
        for li in poly.loop_indices:
            vi = me.loops[li].vertex_index
            p = verts[vi].co
            n = verts[vi].normal if poly.use_smooth else fn
            ax = max(range(3), key=lambda i: abs(n[i]))
            sign = 1 if n[ax] >= 0 else -1
            if ax == 0:
                u, v = p.y * -sign, p.z
            elif ax == 1:
                u, v = p.x * sign, p.z
            else:
                u, v = p.x, p.y * sign
            layer.data[li].uv = (u / tile, v / tile)


def texturize(res=512):
    _images.clear()
    mult = size_multiplier()
    classes = {}
    for mat in bpy.data.materials:
        if not (mat.use_nodes and mat.node_tree):
            continue
        bsdf = next((n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None)
        if bsdf is None:
            continue
        cls = classify(mat, bsdf)
        if cls:
            classes[mat.name] = cls
    for obj in bpy.context.scene.objects:
        if obj.type == 'MESH':
            project_uvs(obj, classes, mult)
    for mat in bpy.data.materials:
        if mat.name in classes:
            if classes[mat.name] == "needles":
                needle_material(mat, res)
            else:
                texture_material(mat, classes[mat.name], res)
    return classes
