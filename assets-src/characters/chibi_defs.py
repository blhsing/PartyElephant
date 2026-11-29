# Party Elephant - the 72 avatar definitions (2 sexes x 3 styles x 12). Pure data: imported by build_chibi.py (Blender)
# and by the Pillow post-processing scripts. All names and designs are original.
#
# av(id, zh, en, signature colour, skin, (hair, hair tip), top, bottom, accent, accent2, shoe, face, hair, outfit, accessories,
#    top_pat=, bottom_pat=, sock_pat=, sock=, dark=, gold=, extra=)
# Options of F / H / O and the accessory / hair-part / outfit-extra names are documented in README.md next to this file.

SKIN = dict(porcelain='#FFE9DA', peach='#FFDCC4', warm='#F9CDA8', tan='#E3AC7E', brown='#B97C54', deep='#8C5A3E',
            pale='#F1E4EE', ash='#DDD3E6')
AVATARS = []


def av(id, zh, en, color, skin, hair, top, bottom, accent, accent2, shoe, face, hairdef, outfit, acc=(), **kw):
    sex, style, _ = id.split('-')
    colors = dict(skin=SKIN.get(skin, skin), hair=hair if isinstance(hair, str) else hair[0], top=top, bottom=bottom,
                  accent=accent, accent2=accent2, shoe=shoe)
    if not isinstance(hair, str):
        colors['hair2'] = hair[1]
    for k in ('sock', 'dark', 'gold', 'extra'):
        if k in kw:
            colors[k] = kw.pop(k)
    if 'sock' in outfit:
        colors['sock'] = outfit.pop('sock')
    d = dict(id=id, sex=sex, style=style, nameZh=zh, nameEn=en, color=color, colors=colors, face=face, hair=hairdef,
             outfit=outfit, acc=list(acc))
    d.update(kw)
    AVATARS.append(d)


def F(eye='round', iris=('#3A6FD8', '#8FD3FF'), mouth='smile', brow='soft', lash=2, blush=1, **k):
    d = dict(eye=eye, iris=iris, mouth=mouth, brow=brow, lash=lash, blush=blush)
    d.update(k)
    return d


def H(bangs='jagged', side='cover', back='nape', parts=(), **k):
    d = dict(bangs=bangs, side=side, back=back, parts=list(parts))
    d.update(k)
    return d


def O(kind='top_pants', sleeves='long', extras=(), **k):
    d = dict(kind=kind, sleeves=sleeves, extras=list(extras))
    d.update(k)
    return d


# ================================================================================================ f-cute (12)
av('f-cute-01', '莓莓', 'Berry', '#FF6FA3', 'peach', ('#FF8FB8', '#FFC2D9'), '#FFF3F6', '#FF5C8A', '#FF3B6B', '#FFD166', '#FF5C8A',
   F('big', ('#C2185B', '#FF9CC2'), 'open', 'soft', 2, 2, sparkle=True),
   H('jagged', 'lock', 'full', [('twintails', dict(length=.34, spread=.10, tie='bow'))]),
   O('dress', 'puff', [('ribbon', dict(col='accent')), 'collar'], socks='knee'), top_pat='hem')
av('f-cute-02', '雪糰', 'Mochi', '#8FD8FF', 'porcelain', ('#EAF6FF', '#A9DCFF'), '#FFFFFF', '#8FD8FF', '#5BB8F5', '#FFE08A', '#FFFFFF',
   F('tare', ('#3F8FE0', '#B5ECFF'), 'cat', 'soft', 2, 1),
   H('straight', 'bob', 'full', [('curtain', dict(length=.20, shape='bob'))], puff=.12),
   O('coat', 'long', ['fur_collar', 'pom'], fur=True, socks='tights', sock='#FFFFFF', boots='fur', gloves='accent'),
   [('bunny_ears', dict(col='white', inner='extra', flop=True))], extra='#FFA6C9', top_pat='flat')
av('f-cute-03', '可可', 'Coco', '#C98A5A', 'tan', ('#7A4A2B', '#B9783F'), '#FFE7C2', '#C0563A', '#E0453A', '#3FA66B', '#7A4A2B',
   F('round', ('#5D3A1A', '#D9A066'), 'bigsmile', 'soft', 2, 2, extras=['freckles']),
   H('wispy', 'cover', 'full', [('buns', dict(r=.07, el=44, az=60, tie='accent'))]),
   O('top_skirt', 'long', [('scarf', dict(col='accent', end='front'))], socks='knee', sock='#FFFFFF', cuffs='white'),
   [('holly', dict(side=1))], top_pat='fairisle', bottom_pat='plaid', extra='#E0453A')
av('f-cute-04', '星糖', 'Twinkle', '#FFD23F', 'peach', ('#FFE27A', '#FFB84D'), '#FFF6D6', '#7C6CF2', '#7C6CF2', '#FF8FB8', '#7C6CF2',
   F('big', ('#F59E0B', '#FFF1A8'), 'open', 'arch', 2, 1, pupil='star', sparkle=True, extras=['star']),
   H('parted', 'lock', 'full', [('curtain', dict(length=.36, shape='flare', wave=.012)), ('ahoge', dict(kind='curl'))]),
   O('dress', 'puff', [('bowtie', dict(col='accent2', size=.04)), ('wings', dict(kind='angel', col='white', size=.8))],
     socks='thigh', sock='#FFFFFF'),
   [('star_clip', dict(side=-1)), ('halo', {})], top_pat='grad', sock_pat='top')
av('f-cute-05', '小鈴', 'Suzu', '#FF5A4F', 'warm', ('#3B2A2A', '#6B3F3F'), '#E8433A', '#E8433A', '#FFFFFF', '#3FA66B', '#3B2A2A',
   F('round', ('#7A2E1E', '#FF9A7A'), 'tongue', 'soft', 2, 2),
   H('straight', 'lock', 'full', [('twintails', dict(length=.26, low=True, tie='gold', spread=.06))]),
   O('dress', 'long', ['fur_collar', 'bell'], fur=True, pleats=0, socks='knee', sock='#FFFFFF', boots='fur', cuffs='white'),
   [('santa_hat', dict(col='extra'))], top_pat='flat', extra='#E8433A')
av('f-cute-06', '芽芽', 'Mint', '#5FD6A8', 'peach', ('#7FE3BF', '#D6FFE9'), '#FFFFFF', '#3FB98A', '#FF7A9E', '#FFE08A', '#3FB98A',
   F('tare', ('#1F9D74', '#A8FFD9'), 'smile', 'worried', 2, 1),
   H('center', 'cover', 'full', [('braids', dict(length=.28, twin=True, tie='accent', front=True))]),
   O('overalls', 'puff', [], legs='shorts', socks='knee', sock='#FFFFFF'),
   [('flower', dict(petal='white', mid='gold', side=1))], top_pat='dots', sock_pat='top')
av('f-cute-07', '喵菈', 'Nyara', '#FFA24C', 'peach', ('#FFB067', '#FFE3B8'), '#FFF4E3', '#5C6BC0', '#FF7043', '#FFFFFF', '#5C6BC0',
   F('big', ('#E65100', '#FFD08A'), 'cat', 'soft', 2, 1, extras=['whiskers']),
   H('jagged', 'cover', 'nape', [('tuft', dict(items=[(-100, 10, .1, .03, -8, -40), (100, 10, .1, .03, 8, -40)]))], flick=.05),
   O('top_skirt', 'short', [('tail', dict(kind='cat')), 'bell'], socks='thigh', sock='#FFFFFF', gloves='white'),
   [('cat_ears', dict(col='hair', inner='extra'))], sock_pat='stripes', top_pat='chest', extra='#FF8FA8')
av('f-cute-08', '棉花', 'Cotton', '#C9A7FF', 'porcelain', ('#D9C2FF', '#FFC2EC'), '#F3E9FF', '#B48CFF', '#FF9CD6', '#FFFFFF', '#B48CFF',
   F('happy', ('#7E57C2', '#E1C8FF'), 'open', 'soft', 2, 2),
   H('wispy', 'lock', 'full', [('curtain', dict(length=.30, shape='curl')), ('buns', dict(r=.06, el=50, az=55))], puff=.12),
   O('dress', 'puff', [('ribbon', dict(col='accent', size=.045)), ('apron', dict(col='white'))], socks='knee', sock='#FFFFFF'),
   [('bow', dict(col='accent', where='top', size=.06))], top_pat='flat')
av('f-cute-09', '小熊', 'Kuma', '#B9814F', 'warm', ('#A86A3D', '#D9A066'), '#B9814F', '#FFF1DC', '#FF8A65', '#FFF1DC', '#7A4A2B',
   F('round', ('#4E342E', '#C8956B'), 'pout', 'worried', 2, 2),
   H('m', 'cover', 'nape', [], puff=.11),
   O('coat', 'long', ['hood', ('pom', dict(col='accent2')), ('tail', dict(kind='bunny'))], hem=.19, flare=.15, socks='tights',
     sock='#FFF1DC', gloves='accent2', chubby=True),
   [('bear_ears', dict(col='hair', inner='accent2', size=1.1))], top_pat='flat')
av('f-cute-10', '櫻子', 'Sakurako', '#FF9EC4', 'porcelain', ('#4A2F3F', '#8A4A6A'), '#FFD9E8', '#C2416C', '#FF7AAE', '#FFE08A', '#C2416C',
   F('tare', ('#AD1457', '#FFA8CF'), 'smile', 'soft', 2, 1, extras=['mole']),
   H('straight', 'lock', 'full', [('curtain', dict(length=.42, shape='straight')), ('sidelocks', dict(length=.24))]),
   O('robe', 'wide', [('ribbon', dict(col='accent', size=.04))], hem=.10, flare=.13),
   [('flower', dict(petal='accent', mid='gold', side=-1))], top_pat='hem')
av('f-cute-11', '泡芙', 'Puff', '#7FD3F7', 'tan', ('#56C1F0', '#B8F0FF'), '#FFFFFF', '#2F7FD6', '#FFD23F', '#FF6FA3', '#FFD23F',
   F('big', ('#0277BD', '#8DE9FF'), 'laugh', 'arch', 2, 1, pupil='heart'),
   H('side', 'cover', 'full', [('ponytail', dict(length=.30, side=1, tie='bow'))]),
   O('top_shorts', 'short', [('backpack', dict(col='accent2')), ('bowtie', dict(col='accent', size=.03))], socks='low',
     sock='#FFFFFF'),
   [('headband', dict(col='accent2', deco='star'))], top_pat='stripes')
av('f-cute-12', '鹿鹿', 'Lulu', '#D98E5F', 'peach', ('#C7743F', '#F2B27A'), '#8C5A3C', '#FFF4E3', '#E0453A', '#3FA66B', '#5E3A24',
   F('round', ('#5D4037', '#E0A070'), 'smile', 'soft', 2, 2, wink=1),
   H('parted', 'lock', 'full', [('twintails', dict(length=.22, el=20, az=105, spread=.05, r=.06, tie='extra'))]),
   O('dress', 'long', [('scarf', dict(col='accent', end='front')), ('tail', dict(kind='bunny'))], fur=True, socks='tights',
     sock='#5E3A24', cuffs='white'),
   [('antlers', dict(col='gold'))], top_pat='flat', extra='#E0453A', gold='#F2C078')
# ================================================================================================ f-cool (12)
av('f-cool-01', '嵐', 'Arashi', '#38B6FF', 'porcelain', ('#3D4FA8', '#6FD6FF'), '#3A4068', '#2B3050', '#38E1FF', '#FFFFFF', '#F4F6FF',
   F('tsuri', ('#1565C0', '#69E2FF'), 'smirk', 'flat', 2, 0),
   H('sweep', 'cover', 'full', [('ponytail', dict(length=.40, high=True, tie='accent'))]),
   O('top_shorts', 'long', ['hood', 'pocket'], socks='thigh', sock='#2B3050'),
   [('headphones', dict(col='dark', cup='accent'))], top_pat='chest', sock_pat='top')
av('f-cool-02', '緋', 'Akane', '#FF4D4D', 'peach', ('#D7263D', '#FF8A5C'), '#F5F5F7', '#33384D', '#FF4D4D', '#FFC93C', '#33384D',
   F('tsuri', ('#B71C1C', '#FF9A8A'), 'smile', 'flat', 2, 0),
   H('side', 'ear', 'short', [('tuft', dict(items=[(60, 40, .12, .035, 20, -45)]))], flick=.03),
   O('top_pants', 'mid', [('tie', dict(col='accent')), 'collar'], belt=True, cuffs='accent'),
   [], top_pat='flat')
av('f-cool-03', '月', 'Luna', '#B8C4FF', 'pale', ('#C9D2FF', '#7F8CFF'), '#3B3F73', '#2C2F57', '#FFE27A', '#B8C4FF', '#2C2F57',
   F('half', ('#3949AB', '#B8C4FF'), 'flat', 'flat', 2, 0),
   H('straight', 'lock', 'full', [('curtain', dict(length=.46, shape='straight')), ('sidelocks', dict(length=.30))]),
   O('robe', 'wide', [('gem', dict(col='accent'))], hem=.09),
   [('tiara', dict(col='gold', gem='accent2'))], top_pat='hem')
av('f-cool-04', '颯', 'Hayate', '#3DDC97', 'tan', ('#1E3A34', '#3DDC97'), '#F2FFF9', '#1E3A34', '#3DDC97', '#FFD23F', '#F2FFF9',
   F('sharp', ('#00897B', '#7CFFCB'), 'smirk', 'smug', 2, 0, extras=['bandaid']),
   H('jagged', 'ear', 'spiky', [('ponytail', dict(length=.24, high=True, r=.05, tie='accent2'))], flick=.04),
   O('top_shorts', 'short', [('scarf', dict(col='accent', end='back'))], socks='knee', sock='#1E3A34', gloves='dark'),
   [('goggles', dict(col='dark', lens='accent2'))], top_pat='split', sock_pat='top')
av('f-cool-05', '琉璃', 'Ruri', '#4F7CFF', 'porcelain', ('#27336B', '#4F7CFF'), '#E8ECFF', '#27336B', '#4F7CFF', '#FF6FA3', '#27336B',
   F('tsuri', ('#283593', '#8FA8FF'), 'flat', 'flat', 2, 0, extras=['glasses'], mark_col='#27336B'),
   H('center', 'long', 'full', [('curtain', dict(length=.26, shape='straight', jag=.02))]),
   O('top_skirt', 'long', [('tie', dict(col='accent')), 'collar', ('buttons', dict(n=2))], socks='thigh', sock='#27336B',
     pleats=12), [], bottom_pat='plaid')
av('f-cool-06', '燦', 'Blaze', '#FF8A00', 'brown', ('#FFB300', '#FF5722'), '#3A3340', '#3A3340', '#FF8A00', '#FFE08A', '#FF8A00',
   F('tsuri', ('#E65100', '#FFD54F'), 'tooth', 'smug', 2, 0),
   H('up', 'short', 'under', [('spikes', dict(kind='mohawk', size=1.1)), ('ponytail', dict(length=.30, high=True, r=.05, tie=None))],
     puff=.07),
   O('top_pants', 'none', [('scarf', dict(col='accent', end='back'))], belt=True, gloves='dark', boots='plain'),
   [], top_pat='chest')
av('f-cool-07', '霜', 'Frost', '#9FE8FF', 'porcelain', ('#F4FBFF', '#9FE8FF'), '#DFF6FF', '#6FB6E0', '#9FE8FF', '#FFFFFF', '#FFFFFF',
   F('half', ('#4FA3D9', '#D4F6FF'), 'flat', 'flat', 2, 0),
   H('emo', 'lock', 'full', [('curtain', dict(length=.34, shape='straight', jag=.05))]),
   O('coat', 'long', ['fur_collar', ('buttons', dict(col='accent2', n=3))], fur=True, socks='tights', sock='#6FB6E0', boots='fur',
     gloves='white'),
   [('snowflake', dict(col='accent', side=1))], top_pat='hem')
av('f-cool-08', '節拍', 'Beat', '#FF4FD8', 'tan', ('#2B2B3D', '#FF4FD8'), '#FFE600', '#2B2B3D', '#FF4FD8', '#38E1FF', '#FFFFFF',
   F('tsuri', ('#C2185B', '#FF8AE8'), 'bigsmile', 'arch', 2, 0, wink=-1),
   H('sweep', 'cover', 'nape', [('twintails', dict(length=.20, el=38, az=95, spread=.04, r=.045, tie='accent2'))], flip=True),
   O('top_shorts', 'mid', ['hood'], socks='knee', sock='#FFFFFF'),
   [('cap', dict(col='accent', back=True, visor='accent2'))], top_pat='chest', sock_pat='stripes')
av('f-cool-09', '翠', 'Midori', '#2EBD7F', 'warm', ('#1F6F54', '#7BE0B5'), '#F6F1E7', '#1F6F54', '#C9963A', '#F6F1E7', '#3B2A20',
   F('half', ('#1B5E20', '#8FE3A8'), 'smile', 'soft', 2, 0, extras=['roundglasses']),
   H('parted', 'long', 'full', [('braids', dict(length=.34, twin=False, r=.045, tie='accent'))]),
   O('top_skirt', 'long', [('scarf', dict(col='accent', end='front')), ('backpack', dict(col='accent'))], socks='tights',
     sock='#3B2A20', pleats=0, hem=.14, flare=.15), [], top_pat='flat')
av('f-cool-10', '銀', 'Gin', '#C8CDD9', 'pale', ('#DDE2EE', '#8E97B3'), '#4A5070', '#3A3F5C', '#E0453A', '#DDE2EE', '#3A3F5C',
   F('sharp', ('#C62828', '#FF8A80'), 'flat', 'flat', 2, 0, extras=['scar']),
   H('emo', 'cover', 'full', [('ponytail', dict(length=.44, high=False, r=.05, tie='accent'))], flip=True),
   O('top_pants', 'long', [('cape', dict(col='accent', length=.22, collar=False)), ('buttons', dict(n=3))], belt=True,
     boots='plain', gloves='dark'), [], top_pat='flat')
av('f-cool-11', '晴', 'Haru', '#FFC93C', 'peach', ('#F6C453', '#FFF0A8'), '#FFFFFF', '#2F6FE0', '#FF5A4F', '#FFC93C', '#FFFFFF',
   F('tsuri', ('#1976D2', '#8FD0FF'), 'bigsmile', 'arch', 2, 1),
   H('jagged', 'cover', 'full', [('ponytail', dict(length=.34, side=-1, tie='accent', r=.065))]),
   O('top_shorts', 'short', [('bowtie', dict(col='accent', size=.028))], socks='knee', sock='#FFFFFF'),
   [('headband', dict(col='accent'))], top_pat='thin', sock_pat='stripes')
av('f-cool-12', '夜', 'Yoru', '#6C5CE7', 'deep', ('#2D2A55', '#6C5CE7'), '#F1EEFF', '#2D2A55', '#6C5CE7', '#FFD23F', '#2D2A55',
   F('tsuri', ('#4527A0', '#B39DFF'), 'smirk', 'flat', 2, 0),
   H('m', 'lock', 'full', [('buns', dict(n=1, r=.075, tie='accent2')), ('sidelocks', dict(length=.22, r=.03))]),
   O('dress', 'none', [('gem', dict(col='accent'))], pleats=0, hem=.12, flare=.13, socks='thigh', sock='#2D2A55', gloves='accent'),
   [('star_clip', dict(side=1, col='gold'))], top_pat='grad', sock_pat='top')
# ================================================================================================ f-evil (12)
av('f-evil-01', '莉莉絲', 'Lilith', '#B04DFF', 'pale', ('#5B2A86', '#FF4FD8'), '#3A2550', '#3A2550', '#B04DFF', '#FF4FD8', '#2B1B3D',
   F('tsuri', ('#8E24AA', '#FF7AE6'), 'tooth', 'smug', 2, 1, pupil='slit', shadow='#8E3FBF', blush_col='#E57AD6'),
   H('m', 'lock', 'full', [('twintails', dict(length=.36, drill=True, tie='extra'))]),
   O('dress', 'long', [('wings', dict(kind='bat', col='dark')), ('tail', dict(kind='devil')), ('gem', {})], socks='thigh',
     sock='#3A2550', cuffs='accent'),
   [('horns', dict(col='extra', kind='devil'))], top_pat='flame', sock_pat='stripes', extra='#FF3B7F')
av('f-evil-02', '薇諾', 'Venom', '#7DDB3A', 'ash', ('#2F3B2A', '#9CFF57'), '#3B4A35', '#2F3B2A', '#9CFF57', '#C7FF9E', '#2F3B2A',
   F('sharp', ('#33691E', '#B6FF6B'), 'grin', 'angry', 2, 0, pupil='slit', shadow='#4E7D32'),
   H('emo', 'lock', 'full', [('curtain', dict(length=.40, shape='flare', jag=.07))]),
   O('robe', 'wide', [('gem', dict(col='accent')), ('cape', dict(col='dark', length=.30, jag=True))], hem=.08, cuffs='accent'),
   [('witch_hat', dict(col='dark', band='accent'))], top_pat='flame', dark='#3A3350')
av('f-evil-03', '緋紅女王', 'Scarlet', '#E0264B', 'porcelain', ('#8E1B3A', '#FF5C7A'), '#5E1830', '#5E1830', '#E0264B', '#FFC93C', '#3D1422',
   F('tsuri', ('#B71C1C', '#FF8A9B'), 'smirk', 'smug', 2, 0, shadow='#C2185B', extras=['mole']),
   H('parted', 'lock', 'full', [('curtain', dict(length=.44, shape='curl')),
                                ('twintails', dict(length=.30, drill=True, tie=None, el=10, az=96, r=.045))]),
   O('dress', 'puff', [('gem', dict(col='gold')), ('cape', dict(col='accent', length=.34))], flare=.20, pleats=8, socks='tights',
     sock='#3D1422', gloves='white', fur=True),
   [('crown', dict(col='gold', small=True, tilt=1))], top_pat='hem')
av('f-evil-04', '小惡', 'Imp', '#FF6B3D', 'tan', ('#FF6B3D', '#FFD23F'), '#3B2B45', '#3B2B45', '#FF6B3D', '#FFD23F', '#3B2B45',
   F('big', ('#E64A19', '#FFE082'), 'fang', 'angry', 2, 1, pupil='slit'),
   H('jagged', 'short', 'spiky', [('twintails', dict(length=.16, el=45, az=80, spread=.06, r=.06, tie=None)),
                                  ('ahoge', dict(kind='bolt'))], flick=.07),
   O('top_shorts', 'none', [('tail', dict(kind='devil', col='accent')), ('wings', dict(kind='bat', col='accent', size=.6))],
     socks='knee', sock='#3B2B45', gloves='dark', boots='plain'),
   [('horns', dict(col='accent2', kind='oni', size=.9))], top_pat='flame', sock_pat='stripes')
av('f-evil-05', '幽幽', 'Yuyu', '#9AA7FF', 'ash', ('#E6E9FF', '#9AA7FF'), '#EEF0FF', '#C9CEFF', '#9AA7FF', '#5C6BC0', '#C9CEFF',
   F('half', ('#5C6BC0', '#D4DAFF'), 'wavy', 'worried', 2, 0, shadow='#7986CB', extras=['tear'], mark_col='#5C6BC0'),
   H('emo', 'lock', 'full', [('curtain', dict(length=.48, shape='straight', jag=.08)), ('sidelocks', dict(length=.32))]),
   O('robe', 'wide', [], hem=.05, flare=.17), [('halo', dict(col='accent'))], top_pat='grad')
av('f-evil-06', '狐火', 'Kitsune', '#FF9D2E', 'porcelain', ('#F2F2F7', '#FF9D2E'), '#B3202E', '#F7F2E8', '#FF9D2E', '#FFD23F', '#3A2A2A',
   F('sharp', ('#FF6F00', '#FFE082'), 'smirk', 'smug', 2, 0, shadow='#E53935', extras=['stripes'], mark_col='#E53935'),
   H('center', 'lock', 'full', [('ponytail', dict(length=.42, high=False, r=.055, tie='extra')), ('sidelocks', dict(length=.26))]),
   O('robe', 'wide', [('tail', dict(kind='fox')), ('ribbon', dict(col='accent', size=.035))], hem=.11, flare=.13),
   [('cat_ears', dict(col='hair', inner='accent', fox=True)), ('mask', dict(col='white'))], top_pat='hem', extra='#E53935')
av('f-evil-07', '蝙蝠糖', 'Batty', '#E05CFF', 'peach', ('#3A2A5E', '#E05CFF'), '#4A3570', '#3A2A5E', '#E05CFF', '#FFE600', '#3A2A5E',
   F('big', ('#AA00FF', '#F3A8FF'), 'fang', 'arch', 2, 1, pupil='slit', sparkle=True),
   H('wispy', 'cover', 'nape', [('twintails', dict(length=.24, spread=.08, r=.05, tie='bow'))]),
   O('dress', 'short', [('wings', dict(kind='bat', col='accent', size=.75)), ('bowtie', dict(col='accent2'))], socks='thigh',
     sock='#FFFFFF', gloves='dark'),
   [('bow', dict(col='dark', where='top', size=.075))], top_pat='hem', sock_pat='stripes')
av('f-evil-08', '荊棘', 'Thorn', '#C2185B', 'brown', ('#3B1F2B', '#C2185B'), '#3F6B3A', '#4A2535', '#C2185B', '#9CCC65', '#3B1F2B',
   F('tsuri', ('#AD1457', '#FF80AB'), 'smirk', 'angry', 2, 0, shadow='#880E4F', extras=['heart']),
   H('side', 'long', 'full', [('curtain', dict(length=.30, shape='flare', jag=.06)),
                              ('braids', dict(length=.30, twin=False, r=.04, tie='accent'))]),
   O('top_skirt', 'long', [('cape', dict(col='accent', length=.20, collar=True))], pleats=6, socks='tights', sock='#3B1F2B',
     boots='plain', cuffs='accent2'),
   [('flower', dict(petal='accent', mid='dark', side=1))], top_pat='flat', bottom_pat='flame')
av('f-evil-09', '墨', 'Ink', '#4A5A7A', 'pale', ('#39405E', '#7FA6FF'), '#F2F2F7', '#39405E', '#7FA6FF', '#FF4F6D', '#39405E',
   F('half', ('#37474F', '#90A4C8'), 'flat', 'flat', 2, 0, shadow='#546E7A', extras=['eyepatch']),
   H('straight', 'bob', 'full', [('curtain', dict(length=.22, shape='bob'))]),
   O('top_skirt', 'long', [('tie', dict(col='accent2')), ('collar', dict(col='dark', big=True))], pleats=12, socks='thigh',
     sock='#39405E', gloves='dark'),
   [('tophat', dict(col='dark', band='accent2', tilt=-1))], bottom_pat='hem', dark='#39405E')
av('f-evil-10', '毒莓', 'Belladonna', '#8E44AD', 'peach', ('#6A1B9A', '#F06292'), '#4A2A66', '#F06292', '#F06292', '#FFE082', '#4A2A66',
   F('tare', ('#6A1B9A', '#F8A5C8'), 'tongue', 'smug', 2, 1, shadow='#AB47BC', pupil='heart', wink=1),
   H('m', 'cover', 'full', [('buns', dict(r=.065, el=40, az=64, tie='accent')),
                            ('twintails', dict(length=.30, el=40, az=64, spread=.07, r=.04, tie=None))]),
   O('top_skirt', 'puff', [('ribbon', dict(col='accent', size=.045)), ('tail', dict(kind='devil', col='accent'))], socks='knee',
     sock='#FFFFFF', pleats=10),
   [('horns', dict(col='accent2', kind='oni', size=.7))], sock_pat='stripes', bottom_pat='hem')
av('f-evil-11', '雷姬', 'Volta', '#FFE600', 'tan', ('#FFE600', '#FF8A00'), '#3A3550', '#3A3550', '#FFE600', '#38E1FF', '#3A3550',
   F('sharp', ('#F9A825', '#FFF59D'), 'laugh', 'angry', 2, 0, pupil='slit'),
   H('up', 'short', 'spiky', [('spikes', dict(kind='side', size=1.1)), ('spikes', dict(kind='back', size=.9)),
                              ('ahoge', dict(kind='bolt', size=1.3))], flick=.08, puff=.08),
   O('top_pants', 'short', [('scarf', dict(col='accent', end='back'))], belt=True, gloves='accent', boots='plain'),
   [('goggles', dict(col='dark', lens='accent2'))], top_pat='chest')
av('f-evil-12', '夢魘', 'Nightmare', '#5E60CE', 'ash', ('#2B2D6E', '#5E60CE'), '#35377A', '#2B2D6E', '#64DFDF', '#FFD23F', '#2B2D6E',
   F('half', ('#3F37C9', '#80FFDB'), 'smirk', 'smug', 2, 0, shadow='#5E60CE', pupil='star', extras=['star'], mark_col='#64DFDF'),
   H('sweep', 'lock', 'full', [('curtain', dict(length=.38, shape='flare', wave=.02)), ('ahoge', dict(kind='double'))]),
   O('dress', 'wide', [('wings', dict(kind='angel', col='accent', size=.7)), ('gem', dict(col='gold'))], pleats=0, flare=.17,
     socks='tights', sock='#2B2D6E'),
   [('horns', dict(col='gold', kind='ram'))], top_pat='grad')
# ================================================================================================ m-cute (12)
av('m-cute-01', '小麥', 'Mugi', '#FFB02E', 'warm', ('#C9813A', '#F2C078'), '#FFD166', '#4E8FE0', '#FF7043', '#FFFFFF', '#8B5A2B',
   F('round', ('#6D4C1B', '#F2B544'), 'bigsmile', 'soft', 1, 2),
   H('short', 'ear', 'short', [('ahoge', dict(kind='curl')), ('spikes', dict(kind='messy', size=.8))]),
   O('overalls', 'short', [], legs='shorts', socks='low', sock='#FFFFFF'),
   [('bear_ears', dict(col='hair', inner='accent'))], top_pat='stripes')
av('m-cute-02', '阿栗', 'Chestnut', '#3FA66B', 'peach', ('#8A5A3C', '#C98A5A'), '#3FA66B', '#8A5A3C', '#E0453A', '#FFE08A', '#5E3A24',
   F('round', ('#2E7D32', '#A5E6A8'), 'open', 'soft', 1, 2, extras=['freckles']),
   H('jagged', 'ear', 'short', [], puff=.11),
   O('top_shorts', 'long', [('collar', dict(col='accent', big=True)), ('buttons', dict(n=2)), 'bell'], socks='thigh', sock='#FFFFFF',
     belt=True),
   [('elf_hat', dict(col='accent2', trim='accent'))], sock_pat='stripes', top_pat='hem', extra='#E0453A')
av('m-cute-03', '波波', 'Bobo', '#5BB8F5', 'porcelain', ('#5BB8F5', '#C6ECFF'), '#FFFFFF', '#2F6FE0', '#FFD23F', '#FF6FA3', '#FFD23F',
   F('big', ('#0D47A1', '#7FD4FF'), 'cat', 'arch', 1, 2),
   H('wispy', 'ear', 'nape', [('ahoge', dict(kind='double'))], puff=.12),
   O('top_shorts', 'short', [('bowtie', dict(col='accent', size=.034)), ('backpack', dict(col='accent'))], socks='knee',
     sock='#FFFFFF'),
   [], top_pat='thin', sock_pat='top')
av('m-cute-04', '小雪人', 'Snowby', '#DFF3FF', 'porcelain', ('#F7FBFF', '#BFE3FF'), '#FFFFFF', '#FFFFFF', '#FF8A3D', '#3A86C8', '#3A86C8',
   F('round', ('#37474F', '#90A4AE'), 'smile', 'soft', 1, 2),
   H('short', 'ear', 'short', [], puff=.12),
   O('coat', 'long', [('scarf', dict(col='accent', end='front')), ('buttons', dict(col='dark', n=3))], hem=.19, flare=.15,
     socks='tights', sock='#FFFFFF', gloves='accent2', chubby=True),
   [('tophat', dict(col='dark', band='accent', tilt=1, size=1.1))], top_pat='flat')
av('m-cute-05', '汪太', 'Wanta', '#E8B87A', 'warm', ('#E8B87A', '#FFF1DC'), '#FF7043', '#5D7FBF', '#FFFFFF', '#FFD23F', '#FFFFFF',
   F('tare', ('#4E342E', '#BC8A5F'), 'tongue', 'worried', 1, 2),
   H('m', 'cover', 'nape', [('tuft', dict(items=[(-95, 30, .16, .05, -6, -70), (95, 30, .16, .05, 6, -70)]))], puff=.11),
   O('top_shorts', 'short', ['hood', 'pocket', ('tail', dict(kind='bunny'))], socks='low', sock='#FFFFFF'),
   [], top_pat='chest')
av('m-cute-06', '星太', 'Sora', '#7C6CF2', 'tan', ('#3F3A8C', '#7C6CF2'), '#7C6CF2', '#2E2A6B', '#FFD23F', '#FFFFFF', '#FFD23F',
   F('big', ('#4527A0', '#B9A8FF'), 'laugh', 'arch', 1, 1, pupil='star'),
   H('jagged', 'short', 'spiky', [('spikes', dict(kind='crown', size=.7))], flick=.04),
   O('top_pants', 'long', [('cape', dict(col='accent', length=.20, collar=False))], cuffs='accent', boots='plain'),
   [('star_clip', dict(side=1, size=.05))], top_pat='dots')
av('m-cute-07', '小蘑', 'Shroom', '#E0453A', 'peach', ('#F6E7D0', '#E8C9A0'), '#FFF4E3', '#8C5A3C', '#E0453A', '#FFFFFF', '#8C5A3C',
   F('happy', ('#5D4037', '#BC8A5F'), 'bigsmile', 'soft', 1, 2),
   H('straight', 'bob', 'full', [('curtain', dict(length=.14, shape='bob'))], puff=.12),
   O('overalls', 'long', [], cuffs='accent'),
   [('beanie', dict(col='accent', pom=False, band='white'))], top_pat='flat')
av('m-cute-08', '企企', 'Pengu', '#2F4B7C', 'porcelain', ('#2F4B7C', '#6FA8DC'), '#2F4B7C', '#FFFFFF', '#FF9D2E', '#FFFFFF', '#FF9D2E',
   F('round', ('#1A237E', '#7FA8FF'), 'pout', 'soft', 1, 2),
   H('m', 'ear', 'nape', [('ahoge', dict(kind='curl', size=.8))], puff=.11),
   O('coat', 'long', [('bowtie', dict(col='accent', size=.034)), ('apron', dict(col='white'))], hem=.18, flare=.15, socks='tights',
     sock='#FFFFFF', chubby=True, gloves='accent'),
   [('headphones', dict(col='accent2', cup='accent', muffs=True))], top_pat='flat')
av('m-cute-09', '阿薑', 'Ginger', '#C97B3A', 'tan', ('#C0562A', '#F2A65A'), '#C97B3A', '#C97B3A', '#FFFFFF', '#E0453A', '#8C4A22',
   F('round', ('#4E342E', '#D7A97A'), 'smile', 'arch', 1, 2, wink=-1),
   H('wispy', 'short', 'short', [('spikes', dict(kind='messy', size=.9))]),
   O('top_pants', 'long', [('buttons', dict(col='accent2', n=3)), ('bowtie', dict(col='accent2', size=.03))], cuffs='white'),
   [], top_pat='thin', bottom_pat='hem')
av('m-cute-10', '太陽', 'Sunny', '#FFD23F', 'brown', ('#FFD23F', '#FF9D2E'), '#FFFFFF', '#FF7043', '#38B6FF', '#FFD23F', '#38B6FF',
   F('big', ('#E65100', '#FFCC80'), 'laugh', 'arch', 1, 1),
   H('up', 'short', 'short', [('spikes', dict(kind='crown', size=.9))], flick_bangs=.05, puff=.09),
   O('top_shorts', 'none', [('scarf', dict(col='accent', end='back'))], socks='low', sock='#FFFFFF'),
   [('bandana', dict(col='accent'))], top_pat='stripes')
av('m-cute-11', '小狼', 'Fang', '#8E97B3', 'peach', ('#8E97B3', '#E3E7F2'), '#5C6BC0', '#3A3F5C', '#FF5A4F', '#FFFFFF', '#3A3F5C',
   F('tare', ('#455A64', '#B0C4D8'), 'tooth', 'soft', 1, 2),
   H('jagged', 'cover', 'spiky', [], flick=.06),
   O('top_pants', 'mid', ['hood', ('tail', dict(kind='fox'))], cuffs='white'),
   [('cat_ears', dict(col='hair', inner='white', size=.95))], top_pat='chest')
av('m-cute-12', '可頌', 'Crois', '#F2C078', 'warm', ('#F2C078', '#FFE9B8'), '#FFFFFF', '#6D4C41', '#E0453A', '#FFFFFF', '#6D4C41',
   F('round', ('#6D4C41', '#D7B899'), 'o', 'worried', 1, 2),
   H('parted', 'ear', 'nape', [], puff=.12),
   O('top_pants', 'short', [('apron', dict(col='white')), ('scarf', dict(col='accent', end='front'))]),
   [('beanie', dict(col='white', pom=False, band='white'))], top_pat='flat')
# ================================================================================================ m-cool (12)
av('m-cool-01', '凜', 'Rin', '#00C2A8', 'peach', ('#1D2B3A', '#00E5C3'), '#F2F5F7', '#27323F', '#00E5C3', '#FFC93C', '#F2F5F7',
   F('sharp', ('#00796B', '#5CFFE0'), 'flat', 'flat', 0, 0),
   H('emo', 'ear', 'spiky', [('spikes', dict(kind='back', size=.8))], flick=.05),
   O('top_pants', 'long', [('scarf', dict(col='accent', end='back'))], cuffs='dark'), [], top_pat='split')
av('m-cool-02', '焰', 'Homura', '#FF5A2E', 'tan', ('#E53935', '#FFB300'), '#3A3340', '#3A3340', '#FF5A2E', '#FFD23F', '#FF5A2E',
   F('tsuri', ('#D84315', '#FFC046'), 'tooth', 'angry', 0, 0, extras=['bandaid']),
   H('jagged', 'short', 'spiky', [('spikes', dict(kind='crown', size=1.1)), ('spikes', dict(kind='back', size=.9))], flick=.07),
   O('top_pants', 'short', [], belt=True, gloves='dark', boots='plain'),
   [('bandana', dict(col='accent2'))], top_pat='flame')
av('m-cool-03', '蒼', 'Sou', '#2F6FE0', 'porcelain', ('#22396B', '#5B9BFF'), '#FFFFFF', '#22396B', '#2F6FE0', '#FFC93C', '#22396B',
   F('half', ('#1A3F9A', '#7FB2FF'), 'smile', 'flat', 0, 0, extras=['glasses'], mark_col='#22396B'),
   H('side', 'ear', 'short', []),
   O('top_pants', 'long', [('tie', dict(col='accent')), 'collar', ('buttons', dict(n=2))], belt=True), [], top_pat='flat')
av('m-cool-04', '疾風', 'Gale', '#9CE5FF', 'warm', ('#DCEBFA', '#7FC8FF'), '#2F4B7C', '#F2F5F7', '#FF4D4D', '#FFFFFF', '#FF4D4D',
   F('tsuri', ('#0277BD', '#8FE1FF'), 'smirk', 'smug', 0, 0),
   H('sweep', 'short', 'spiky', [('spikes', dict(kind='side', size=.9))], flick=.06),
   O('top_pants', 'mid', ['hood', 'pocket'], cuffs='accent'),
   [('goggles', dict(col='accent', lens='accent2'))], top_pat='chest')
av('m-cool-05', '弦', 'Gen', '#B04DFF', 'pale', ('#2B2540', '#B04DFF'), '#3B3355', '#2B2540', '#B04DFF', '#38E1FF', '#F2F5F7',
   F('half', ('#6A1B9A', '#D59BFF'), 'flat', 'flat', 0, 0),
   H('emo', 'cover', 'nape', [], flip=True),
   O('top_pants', 'long', ['hood', 'pocket']),
   [('headphones', dict(col='white', cup='accent'))], top_pat='chest')
av('m-cool-06', '武藏丸', 'Musashi', '#5E7FA6', 'tan', ('#2A2A35', '#5E7FA6'), '#34507A', '#D9DEE8', '#E0453A', '#D9DEE8', '#3A2A2A',
   F('sharp', ('#263238', '#8FA4B8'), 'flat', 'angry', 0, 0, extras=['scar']),
   H('parted', 'short', 'under', [('ponytail', dict(length=.22, high=True, r=.045, tie='accent'))]),
   O('robe', 'wide', [('scarf', dict(col='accent', end='back'))], hem=.14, flare=.13), [], top_pat='hem')
av('m-cool-07', '極光', 'Aurora', '#64DFDF', 'porcelain', ('#64DFDF', '#B388FF'), '#F2FFFE', '#3F5A8A', '#B388FF', '#64DFDF', '#3F5A8A',
   F('tare', ('#00838F', '#A7FFEB'), 'smile', 'soft', 0, 0),
   H('center', 'long', 'full', [('curtain', dict(length=.24, shape='straight', jag=.04))]),
   O('coat', 'long', [('scarf', dict(col='accent', end='front')), ('buttons', dict(col='accent2', n=3))], hem=.14, flare=.13,
     legs='pants', boots='plain'),
   [('snowflake', dict(col='white', side=-1))], top_pat='grad')
av('m-cool-08', '零', 'Zero', '#A0A8B8', 'pale', ('#F2F2F7', '#A0A8B8'), '#3A3F52', '#3A3F52', '#FF3B5C', '#A0A8B8', '#3A3F52',
   F('half', ('#B71C1C', '#FF8A80'), 'flat', 'flat', 0, 0, extras=['tear'], mark_col='#FF3B5C'),
   H('m', 'cover', 'nape', [('ahoge', dict(kind='bolt', size=.8))]),
   O('top_pants', 'long', [('cape', dict(col='dark', length=.26, collar=True)), ('gem', dict(col='accent'))], gloves='dark',
     boots='plain'), [], top_pat='flat', dark='#4A5068')
av('m-cool-09', '陽翔', 'Haruto', '#FF8A00', 'brown', ('#3A2A20', '#FF8A00'), '#FFFFFF', '#2F4B7C', '#FF8A00', '#FFFFFF', '#FFFFFF',
   F('tsuri', ('#BF360C', '#FFB74D'), 'bigsmile', 'arch', 0, 0),
   H('short', 'short', 'under', [], puff=.08),
   O('top_shorts', 'short', [], socks='knee', sock='#FFFFFF'),
   [('cap', dict(col='accent', back=False, visor='dark'))], top_pat='chest', sock_pat='stripes')
av('m-cool-10', '司', 'Tsukasa', '#C9963A', 'peach', ('#C9963A', '#FFE08A'), '#F6F1E7', '#4A3A5E', '#8E44AD', '#C9963A', '#3A2A20',
   F('half', ('#6A1B9A', '#CE93D8'), 'smirk', 'smug', 0, 0, extras=['mole']),
   H('side', 'cover', 'nape', [('tuft', dict(items=[(-70, 30, .1, .03, -10, -40)]))], flip=True),
   O('top_pants', 'long', [('bowtie', dict(col='accent', size=.03)), ('buttons', dict(n=3)),
                           ('cape', dict(col='accent', length=.16, collar=False))], gloves='white'),
   [('tophat', dict(col='dark', band='accent', tilt=1))], top_pat='flat', dark='#4A3A5E')
av('m-cool-11', '海', 'Kai', '#1FA2C4', 'deep', ('#F2F5F7', '#9BE7FF'), '#1FA2C4', '#F2F5F7', '#FFD23F', '#FFFFFF', '#FFD23F',
   F('tsuri', ('#006064', '#80DEEA'), 'bigsmile', 'flat', 0, 0),
   H('up', 'short', 'short', [('spikes', dict(kind='messy', size=1.0))], flick_bangs=.04, puff=.09),
   O('top_shorts', 'none', ['hood'], socks='low', sock='#FFFFFF'), [], top_pat='stripes')
av('m-cool-12', '雪斗', 'Yukito', '#7FA6FF', 'porcelain', ('#3A4A7A', '#7FA6FF'), '#E8ECFF', '#3A4A7A', '#7FA6FF', '#FFFFFF', '#3A4A7A',
   F('sharp', ('#283593', '#9FA8DA'), 'flat', 'flat', 0, 0),
   H('wispy', 'cover', 'nape', [('ponytail', dict(length=.30, high=False, r=.04, tie='accent'))]),
   O('coat', 'long', ['fur_collar', ('buttons', dict(col='accent', n=3))], hem=.13, flare=.13, legs='pants', boots='fur',
     gloves='accent'), [('headphones', dict(col='accent', cup='white', muffs=True))], top_pat='hem')
# ================================================================================================ m-evil (12)
av('m-evil-01', '夜鴉', 'Crow', '#FF3B5C', 'ash', ('#34313F', '#FF3B5C'), '#3A3646', '#44404F', '#FF3B5C', '#FFC93C', '#2B2833',
   F('sharp', ('#B71C1C', '#FF6B6B'), 'grin', 'angry', 0, 0, pupil='slit', extras=['scar']),
   H('jagged', 'short', 'spiky', [('spikes', dict(kind='crown', size=1.0))], flick=.06),
   O('top_pants', 'long', [('cape', dict(col='dark', jag=True))], boots='plain', gloves='dark', belt=True),
   [('horns', dict(col='accent', kind='oni'))], top_pat='flat', dark='#4A4458')
av('m-evil-02', '骨骨', 'Bones', '#E8E8F0', 'pale', ('#E8E8F0', '#9AA0B5'), '#3A3F52', '#3A3F52', '#E8E8F0', '#9CFF57', '#E8E8F0',
   F('round', ('#33691E', '#B6FF6B'), 'grin', 'arch', 0, 0, shadow='#5A6078'),
   H('short', 'short', 'short', [('spikes', dict(kind='messy', size=.8))]),
   O('top_pants', 'long', ['hood'], gloves='white'), [], top_pat='thin', bottom_pat='thin')
av('m-evil-03', '魔王仔', 'Maou', '#8E24AA', 'tan', ('#4A1D6B', '#B04DFF'), '#4A1D6B', '#3A2550', '#FFC93C', '#B04DFF', '#3A2550',
   F('tsuri', ('#FF6F00', '#FFE082'), 'fang', 'angry', 0, 0, pupil='slit'),
   H('m', 'short', 'spiky', [('spikes', dict(kind='back', size=1.0))], flick=.05),
   O('robe', 'wide', [('cape', dict(col='accent2', length=.34)), ('gem', dict(col='extra'))], hem=.12, cuffs='accent'),
   [('horns', dict(col='accent', kind='ram', size=1.1)), ('crown', dict(col='gold', small=True, tilt=0))], top_pat='hem')
av('m-evil-04', '毒牙', 'Viper', '#7DDB3A', 'brown', ('#2F3B2A', '#7DDB3A'), '#3B4A35', '#2F3B2A', '#7DDB3A', '#FFE600', '#2F3B2A',
   F('sharp', ('#827717', '#E6FF6B'), 'smirk', 'smug', 0, 0, pupil='slit', extras=['stripes'], mark_col='#7DDB3A'),
   H('up', 'short', 'under', [('spikes', dict(kind='mohawk', size=1.2))], puff=.07),
   O('top_pants', 'none', [('scarf', dict(col='accent', end='back'))], belt=True, gloves='dark', boots='plain'), [],
   top_pat='chest')
av('m-evil-05', '影丸', 'Kage', '#4A5A7A', 'peach', ('#2E3550', '#5C7CFA'), '#2E3550', '#2E3550', '#5C7CFA', '#FF3B5C', '#2E3550',
   F('sharp', ('#1A237E', '#8C9EFF'), 'flat', 'angry', 0, 0),
   H('emo', 'short', 'spiky', [('ponytail', dict(length=.20, high=True, r=.04, tie='accent2'))], flick=.04),
   O('top_pants', 'mid', [('scarf', dict(col='accent2', end='back'))], belt=True, gloves='dark', boots='plain'),
   [('bandana', dict(col='accent'))], top_pat='flat', dark='#3D4666')
av('m-evil-06', '南瓜王', 'Jack', '#FF8A00', 'warm', ('#FF8A00', '#FFD23F'), '#4A2F5E', '#3A2550', '#FF8A00', '#9CFF57', '#3A2550',
   F('round', ('#E65100', '#FFD54F'), 'grin', 'smug', 0, 1, pupil='star'),
   H('wispy', 'short', 'short', [('ahoge', dict(kind='curl', size=1.2))]),
   O('coat', 'long', [('bowtie', dict(col='accent2', size=.04)), ('buttons', dict(col='accent', n=3))], hem=.15, flare=.15,
     legs='pants', cuffs='accent'),
   [('witch_hat', dict(col='dark', band='accent', tilt=-1))], top_pat='flame', bottom_pat='stripes', dark='#4A2F5E')
av('m-evil-07', '冰牙', 'Fenrir', '#9FB4FF', 'ash', ('#C9D2FF', '#5C6BC0'), '#3A4068', '#2B3050', '#9FB4FF', '#FFFFFF', '#2B3050',
   F('tsuri', ('#283593', '#B3C0FF'), 'tooth', 'angry', 0, 0, extras=['stripes'], mark_col='#5C6BC0'),
   H('jagged', 'cover', 'spiky', [('spikes', dict(kind='side', size=1.0))], flick=.07),
   O('top_pants', 'short', ['fur_collar', ('tail', dict(kind='fox'))], gloves='dark', boots='fur', belt=True),
   [('cat_ears', dict(col='hair', inner='accent', fox=True, size=.9))], top_pat='flat')
av('m-evil-08', '小丑', 'Joker', '#E0264B', 'pale', ('#3FA66B', '#B6FF6B'), '#6A1B9A', '#E0264B', '#FFD23F', '#FFFFFF', '#3A2550',
   F('half', ('#AD1457', '#FF80AB'), 'grin', 'arch', 0, 0, extras=['tear', 'heart'], mark_col='#E0264B', shadow='#6A1B9A'),
   H('parted', 'cover', 'nape', [('spikes', dict(kind='side', size=.9))], flick=.06),
   O('top_pants', 'long', [('collar', dict(col='white', big=True)), ('pom', dict(col='accent')), ('bowtie', dict(col='accent'))],
     gloves='white'),
   [('tophat', dict(col='dark', band='accent', tilt=-1, size=.9))], top_pat='split', bottom_pat='stripes', dark='#6A1B9A')
av('m-evil-09', '鐵心', 'Tetsu', '#8D99AE', 'deep', ('#3A3F52', '#8D99AE'), '#5A6078', '#3A3F52', '#FF8A00', '#8D99AE', '#3A3F52',
   F('sharp', ('#E65100', '#FFB74D'), 'flat', 'angry', 0, 0, extras=['eyepatch']),
   H('short', 'short', 'under', [], puff=.08),
   O('top_pants', 'none', [('cape', dict(col='accent', length=.24, collar=False, jag=True))], belt=True, gloves='dark',
     boots='plain', chubby=True),
   [('horns', dict(col='accent2', kind='oni', size=1.0))], top_pat='chest')
av('m-evil-10', '伯爵', 'Count', '#B71C1C', 'pale', ('#2B2540', '#6C5CE7'), '#F2F2F7', '#3A3350', '#B71C1C', '#FFC93C', '#2B2540',
   F('half', ('#B71C1C', '#FF8A80'), 'tooth', 'smug', 0, 0, shadow='#5E3A7A'),
   H('up', 'cover', 'nape', [('tuft', dict(items=[(0, 60, .1, .03, 0, -45)]))], puff=.09),
   O('top_pants', 'long', [('cape', dict(col='dark', length=.36)), ('bowtie', dict(col='accent', size=.034)),
                           ('buttons', dict(n=2))], gloves='white', belt=True),
   [], top_pat='flat', dark='#3A3350')
av('m-evil-11', '闇月', 'Eclipse', '#5E60CE', 'porcelain', ('#F2F2F7', '#5E60CE'), '#35377A', '#2B2D6E', '#FFD23F', '#5E60CE', '#2B2D6E',
   F('tsuri', ('#F9A825', '#FFF59D'), 'smirk', 'smug', 0, 0, pupil='slit', extras=['star'], mark_col='#FFD23F'),
   H('emo', 'long', 'full', [('curtain', dict(length=.28, shape='flare', jag=.06))]),
   O('robe', 'wide', [('gem', dict(col='gold')), ('wings', dict(kind='bat', col='accent2', size=.8))], hem=.10, cuffs='accent'),
   [('halo', dict(col='accent2'))], top_pat='grad')
av('m-evil-12', '搗蛋鬼', 'Gremlin', '#3FB98A', 'tan', ('#3FB98A', '#FFE600'), '#FFE600', '#3A3550', '#FF4FD8', '#3FB98A', '#FF4FD8',
   F('big', ('#00695C', '#64FFDA'), 'laugh', 'angry', 0, 1, wink=1),
   H('short', 'short', 'spiky', [('spikes', dict(kind='horn', size=1.0)), ('spikes', dict(kind='messy', size=.9))], flick=.07),
   O('top_shorts', 'short', [('tail', dict(kind='devil', col='accent')), ('backpack', dict(col='accent'))], socks='knee',
     sock='#FFFFFF', gloves='accent2'),
   [('goggles', dict(col='accent', lens='accent2'))], top_pat='stripes', sock_pat='stripes')
