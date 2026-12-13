"""Realism pass 3 crowd: chibi spectators in the style of the game's avatars (round heads, rosy cheeks, animal-ear knit hats) wearing a
quilted nylon parka, knit hat, scarf and mittens, in a cheer pose. Six variants (crowd_person, crowd_person_b..f) and a light LOD of each
(crowd_person_lod, crowd_person_b_lod..). Origin on the ground between the feet, facing -Y (glTF +Z, toward the road). About 1.6 m tall."""
import math, random
from mathutils import Vector, Matrix
import rally_real as rr
from rally_real import Geo, lathe, sweep, blob, icos, sphere_prof, flat, tex

VARIANTS = {
    # parka, hat, hat accent, scarf, mitten, skin, ears, pose
    "a": ("C8202B", "EFE6D6", "8A5A3C", "2E7D4F", "C8202B", "F6CFAE", "bear", "cheer"),
    "b": ("1E9AA0", "F3A6C0", "FFFFFF", "F4F1EA", "F3A6C0", "E9B993", "cat", "cheer"),
    "c": ("F2B71E", "3C6FD0", "FFFFFF", "C8202B", "3C6FD0", "D9A27A", "bunny", "cheer"),
    "d": ("7A44C8", "D8262F", "FFFFFF", "F2C330", "D8262F", "8D5A3C", "pom", "wave"),
    "e": ("2F8F4E", "7A4B2E", "D9C08A", "C8202B", "EFE6D6", "F6CFAE", "reindeer", "cheer"),
    "f": ("F07A1A", "C41E2A", "FFFFFF", "2F6FC8", "2F6FC8", "E9B993", "santa", "wave"),
}


def lin(h):
    return rr.srgb(h)


def spectator(parent, key, lod=False):
    rr.reset_cache()
    parka_c, hat_c, acc_c, scarf_c, mit_c, skin_c, ears, pose = VARIANTS[key]
    g = Geo()
    q = .5 if lod else 1.0
    N = 8 if lod else 12
    parka = tex("Parka_" + key, "nylon", tint=lin(parka_c), tile=.45, nstr=.8)
    hat = tex("HatKnit_" + key, "knit", tint=lin(hat_c), tile=.16, nstr=1.3)
    acc = tex("HatAcc_" + key, "knit" if ears != "santa" else "fleece", tint=lin(acc_c), tile=.16)
    scarf = tex("ScarfKnit_" + key, "knit", tint=lin(scarf_c), tile=.14, nstr=1.3)
    mitt = tex("Mitten_" + key, "knit", tint=lin(mit_c), tile=.12, nstr=1.3)
    fleece = tex("Fleece", "fleece", tint=lin("F4EFE6"), tile=.2)
    boot = tex("Boot", "leather", tint=lin("5A3A26"), tile=.3)
    pants = tex("Pants", "fabric", tint=lin("2E3446"), tile=.4)
    skin = flat("Skin_" + key, skin_c, rough=.55)
    # boots with fleece cuffs, short legs
    for sx in (-1, 1):
        c = (sx * .11, -.03, 0)
        lathe(g, [(.0, 0), (.085, 0), (.095, .05), (.085, .12), (.07, .16)], boot, n=N, c=c, scale=(1, 1.3))
        if not lod:
            lathe(g, [(.075, .14), (.09, .16), (.09, .2), (.07, .22)], fleece, n=N, c=(sx * .11, -.02, 0))
        sweep(g, [Vector((sx * .11, -.01, .18)), Vector((sx * .12, 0, .36))], [.075, .08], pants, sides=N // 2 + 2)
    # quilted parka: horizontal channels puff out
    prof = []
    rows = 12 if not lod else 7
    for i in range(rows + 1):
        t = i / rows
        z = .3 + .66 * t
        base = .2 + .13 * math.sin(math.pi * min(1, t * 1.15)) ** .7 - .1 * max(0, t - .82) / .18
        ch = (z - .3) / .132
        puff = 0 if lod else .022 * abs(math.sin(math.pi * ch)) ** .6
        prof.append((max(.08, base + puff), z))
    prof.append((.1, .97))
    lathe(g, prof, parka, n=N)
    # hood bundled behind the neck
    blob(g, (0, .17, .98), (.2, .12, .1), parka, subdiv=1 if lod else 2, amp=.08, seed=3)
    if not lod:
        # zip and pocket flaps
        sweep(g, [Vector((0, -.33, .4)), Vector((0, -.332, .62)), Vector((0, -.315, .8)), Vector((0, -.26, .92))], [.009] * 4, flat("Zip", "C8CCD2", rough=.3, metal=1.0), sides=4)
    # arms: puffy sleeves to mittens
    for sx in (-1, 1):
        up = pose == "cheer" or sx > 0
        sh = Vector((sx * .27, 0, .84))
        if up:
            el = Vector((sx * .44, -.06, 1.06)); wr = Vector((sx * .5, -.08, 1.32))
        else:
            el = Vector((sx * .4, -.02, .66)); wr = Vector((sx * .38, -.12, .5))
        mid1 = sh.lerp(el, .5) + Vector((0, 0, .02)); mid2 = el.lerp(wr, .5)
        pts = [sh, mid1, el, mid2, wr] if not lod else [sh, el, wr]
        rad = [.095, .1, .09, .088, .075] if not lod else [.095, .09, .075]
        sweep(g, pts, rad, parka, sides=8 if not lod else 5)
        d = (wr - el).normalized()
        cuff = wr + d * .02
        if not lod:
            sweep(g, [wr - d * .01, wr + d * .03], [.08, .078], mitt, sides=8)
        mc = wr + d * .08
        blob(g, mc, (.07, .06, .085), mitt, subdiv=1 if lod else 2, amp=.05, seed=sx + 7)
        if not lod:
            th = mc + Vector((-sx * .055, -.04, -.01))
            blob(g, th, (.03, .028, .04), mitt, subdiv=1, amp=.05, seed=sx + 9)
        if not up and not lod:
            # a little pennant on a stick in the lowered mitten
            stick = flat("Stick", "C9A27A", rough=.6)
            top = mc + Vector((0, -.02, .5)); bot = mc + Vector((0, -.02, -.12))
            sweep(g, [bot, top], [.012, .012], stick, sides=4)
            pen = flat("Pennant_" + key, acc_c if acc_c != "FFFFFF" else scarf_c, rough=.7)
            a = g.vert(top - Vector((0, 0, .02))); b = g.vert(top - Vector((0, 0, .2))); c = g.vert(top + Vector((sx * .32, -.04, -.11)))
            g.face((a, b, c), pen, [(0, 1), (0, 0), (1, .5)], smooth=False)
            g.face((a, c, b), pen, [(0, 1), (1, .5), (0, 0)], smooth=False)
    # scarf: a thick knit wrap and a tail over the chest
    ring = []
    for i in range(13 if not lod else 7):
        a = 2 * math.pi * i / (12 if not lod else 6)
        ring.append((math.cos(a) * .17, math.sin(a) * .16, .985 + .015 * math.sin(a * 2)))
    sweep(g, ring, [.065] * len(ring), scarf, sides=8 if not lod else 4, cap=False, flat_y=.75)
    if not lod:
        tail = [Vector((.08, -.17, .97)), Vector((.13, -.3, .88)), Vector((.15, -.35, .74)), Vector((.16, -.36, .62))]
        sweep(g, tail, [.06, .06, .06, .062], scarf, sides=8, flat_y=.28)
        for f in range(4):
            x = .11 + f * .03
            sweep(g, [Vector((x, -.37, .6)), Vector((x + .005, -.37, .54))], [.01, .007], scarf, sides=3)
    # head, face
    hc = Vector((0, -.02, 1.29)); hr = .33
    lathe(g, sphere_prof(hr, 10 if not lod else 6), skin, n=N, c=hc, scale=(1.04, 1.0))

    def face_pt(az, el, out=1.0):
        d = Vector((math.sin(az) * math.cos(el) * 1.04, -math.cos(az) * math.cos(el), math.sin(el)))
        return hc + d * hr * out
    eye = flat("Eye", "1B1420", rough=.12, coat=1.0)
    for sx in (-1, 1):
        blob(g, face_pt(sx * .33, -.02, .985), (.045, .02, .062), eye, subdiv=1, amp=0, seed=1)
        if not lod:
            icos(g, face_pt(sx * .33 - .05, .06, 1.035), .013, flat("EyeHi", "FFFFFF", rough=.2, emit=.4))
            blob(g, face_pt(sx * .58, -.2, .99), (.055, .012, .035), flat("Blush", "F08C8C", rough=.7), subdiv=1, amp=0, seed=2)
    if not lod:
        m = [face_pt(t * .14, -.3 - .05 * (1 - (t * t)), 1.005) for t in (-1, -.5, 0, .5, 1)]
        sweep(g, m, [.009] * 5, flat("Mouth", "7A2630", rough=.5), sides=4)
        if ears == "reindeer":
            icos(g, face_pt(0, -.14, 1.05), .045, flat("RedNose", "D41E24", rough=.2, coat=.8, emit=.5), 1)
        else:
            blob(g, face_pt(0, -.14, 1.0), (.03, .02, .022), skin, subdiv=1, amp=0, seed=4)
        # hair fringe peeking under the hat
        hair = flat("Hair_" + key, ("5A3A26", "2B2026", "E0B060", "1E1A1E", "8A4A2A", "3A2A20")["abcdef".index(key)], rough=.6)
        lathe(g, [(hr * 1.02 * math.sqrt(1 - s * s), hr * 1.02 * s) for s in (.0, .12, .24, .34)], hair, n=N, c=hc + Vector((0, .005, 0)), scale=(1.04, 1.0))
        for sx in (-1, 1):
            blob(g, face_pt(sx * 1.25, .05, 1.0), (.05, .05, .1), hair, subdiv=1, amp=.1, seed=sx + 30)
    # knit hat with a ribbed cuff
    hat_r = hr * 1.07
    s = len(g.v)
    lathe(g, sphere_prof(hat_r, 10 if not lod else 5, bottom=.2), hat, n=N, c=hc + Vector((0, .01, .0)), scale=(1.04, 1.0))
    cuff = []
    for i in range((N if not lod else 8) + 1):
        a = 2 * math.pi * i / (N if not lod else 8)
        cuff.append((math.cos(a) * hat_r * .97 * 1.04, math.sin(a) * hat_r * .97 + .01, hc.z + hat_r * .2))
    sweep(g, cuff, [.05] * len(cuff), acc if ears in ("santa",) else hat, sides=6 if not lod else 4, cap=False, flat_y=.7)
    top = hc + Vector((0, .01, hat_r))
    if ears == "bear":
        for sx in (-1, 1):
            c = hc + Vector((sx * .24, .02, .22))
            lathe(g, sphere_prof(.085, 6 if not lod else 4), hat, n=10 if not lod else 6, c=c, scale=(1, .55))
            if not lod:
                lathe(g, sphere_prof(.05, 5), acc, n=8, c=c + Vector((0, -.03, 0)), scale=(1, .4))
    elif ears == "cat":
        for sx in (-1, 1):
            b = hc + Vector((sx * .17, .02, .25))
            pts = [b, b + Vector((sx * .05, 0, .1)), b + Vector((sx * .08, 0, .17))]
            sweep(g, pts, [.08, .045, .005], hat, sides=6 if not lod else 4, flat_y=.45)
            if not lod:
                sweep(g, [p + Vector((0, -.025, 0)) for p in pts[:2]] + [pts[2] + Vector((0, -.02, -.03))], [.05, .028, .004], acc, sides=5, flat_y=.3)
    elif ears == "bunny":
        for sx in (-1, 1):
            b = hc + Vector((sx * .1, .03, .26))
            pts = [b, b + Vector((sx * .04, 0, .16)), b + Vector((sx * .09, .02, .3)), b + Vector((sx * .13, .04, .37))]
            sweep(g, pts, [.05, .065, .055, .01], hat, sides=7 if not lod else 4, flat_y=.45)
            if not lod:
                sweep(g, [p + Vector((0, -.02, 0)) for p in pts], [.03, .042, .035, .006], acc, sides=5, flat_y=.25)
    elif ears == "pom":
        lathe(g, sphere_prof(.1, 6 if not lod else 4), acc if ears != "pom" else tex("Pom", "fleece", tint=lin(acc_c), tile=.15), n=10 if not lod else 6, c=top + Vector((0, 0, .06)))
    elif ears == "reindeer":
        ant = tex("Antler", "felt", tint=lin("8A5A36"), tile=.15)
        for sx in (-1, 1):
            b = hc + Vector((sx * .15, .03, .24))
            main = [b, b + Vector((sx * .06, 0, .12)), b + Vector((sx * .1, -.01, .24)), b + Vector((sx * .17, 0, .32))]
            sweep(g, main, [.035, .03, .025, .015], ant, sides=6 if not lod else 4)
            if not lod:
                for a, off in ((1, Vector((-sx * .05, 0, .1))), (2, Vector((sx * .1, 0, .06)))):
                    sweep(g, [main[a], main[a] + off], [.022, .01], ant, sides=5)
    elif ears == "santa":
        tip = hc + Vector((.22, .18, .45))
        pts = [top + Vector((0, 0, -.03)), top + Vector((.06, .05, .12)), top + Vector((.16, .13, .2)), tip]
        sweep(g, pts, [.24, .14, .07, .02], hat, sides=10 if not lod else 5)
        lathe(g, sphere_prof(.075, 6 if not lod else 4), fleece, n=10 if not lod else 6, c=tip + Vector((.03, .02, -.05)))
    g.emit("Spectator", parent)


def build_variant(name):
    key = "a" if name in ("crowd_person", "crowd_person_lod") else name.split("_")[2]
    lod = name.endswith("_lod")
    spectator(rr.root(name), key, lod)
