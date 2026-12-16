"""Redraws the chemical icons contact sheet, chemical_icons.png (a reference picture, not part of the mod).
Run it whenever a chemical is added or a badge changes, from the Regolith project folder:  python -I Tools/make_icon_sheet.py

Regolith's rows come from the gas definitions, the English names and Content/GasIconArt.cs. The base game's and the GasCore packs' rows are listed in
Tools/icon_sheet_fixed.tsv (a new pack chemical is a line added there). The base game's badge pictures and its lettering font are read out of the
installed game into a temporary folder each run and deleted afterwards: they are the game's own and are never kept in the repository.
Tools/icon_sheet.ps1 does the drawing (Windows PowerShell). Set STATIONEERS_DIR if the game is not in the default place.
"""
import glob, json, mmap, os, re, shutil, struct, subprocess, sys, tempfile, zlib

TOOLS = os.path.dirname(os.path.abspath(__file__))
MOD = os.path.dirname(TOOLS)
GAME = os.environ.get('STATIONEERS_DIR', r'D:\SteamLibrary\steamapps\common\Stationeers')
DATA = os.path.join(GAME, 'rocketstation_Data')
# The sheet is a working picture, so it goes outside the repository: to the private work folder beside it when there is one, else to obj/.
_WORK = os.path.join(os.path.dirname(os.path.dirname(MOD)), 'Regolith-work', 'art', 'review')
OUT = os.path.join(_WORK if os.path.isdir(_WORK) else os.path.join(MOD, 'obj'), 'chemical_icons.png')
FONT = 'RBNo3.1-Book'


def mapped(name):
    f = open(os.path.join(DATA, name), 'rb')
    return mmap.mmap(f.fileno(), 0, access=mmap.ACCESS_READ)


def write_png(path, w, h, rgba):
    rows = b''.join(b'\x00' + rgba[(h - 1 - y) * w * 4:(h - y) * w * 4] for y in range(h))   # Unity stores textures bottom row first
    def chunk(t, d):
        return struct.pack('>I', len(d)) + t + d + struct.pack('>I', zlib.crc32(t + d) & 0xffffffff)
    with open(path, 'wb') as f:
        f.write(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 6, 0, 0, 0)) + chunk(b'IDAT', zlib.compress(rows, 6)) + chunk(b'IEND', b''))


def dxt5(data, w, h):
    """Unpack a DXT5 (BC3) texture to RGBA."""
    px = bytearray(w * h * 4)
    o = 0

    def rgb(c):
        return ((c >> 11) * 255 // 31, ((c >> 5) & 63) * 255 // 63, (c & 31) * 255 // 31)

    for by in range(0, h, 4):
        for bx in range(0, w, 4):
            a0, a1 = data[o], data[o + 1]
            abits = int.from_bytes(data[o + 2:o + 8], 'little')
            if a0 > a1:
                alpha = [a0, a1] + [((7 - i) * a0 + i * a1) // 7 for i in range(1, 7)]
            else:
                alpha = [a0, a1] + [((5 - i) * a0 + i * a1) // 5 for i in range(1, 5)] + [0, 255]
            c0, c1, cbits = struct.unpack_from('<HHI', data, o + 8)
            r0, r1 = rgb(c0), rgb(c1)
            colours = [r0, r1, tuple((2 * a + b) // 3 for a, b in zip(r0, r1)), tuple((a + 2 * b) // 3 for a, b in zip(r0, r1))]
            for i in range(16):
                x, y = bx + (i & 3), by + (i >> 2)
                if x < w and y < h:
                    k = (y * w + x) * 4
                    px[k:k + 3] = bytes(colours[(cbits >> (2 * i)) & 3])
                    px[k + 3] = alpha[(abits >> (3 * i)) & 7]
            o += 16
    return bytes(px)


def extract_icons(wanted, folder):
    """The game's own badge textures, by name, from its asset files (RGBA or DXT5 textures streamed from a .resS file)."""
    done = {}
    for name in ('sharedassets1.assets', 'resources.assets', 'sharedassets0.assets', 'sharedassets2.assets'):
        m = mapped(name)
        for x in re.finditer(rb'(?i)icon[-_][A-Za-z0-9_\-]+', m):
            s, n = x.start(), x.group(0)
            icon = n.decode() + '.png'
            if icon not in wanted or s < 4 or struct.unpack_from('<i', m, s - 4)[0] != len(n):
                continue
            p = (s + len(n) + 3) & ~3
            _, _, w, h, _ = struct.unpack_from('<iiiii', m, p)
            if not (16 <= w <= 512 and 16 <= h <= 512):
                continue
            blob = bytes(m[p:p + 300])
            i = blob.find(b'sharedassets')
            if i < 0:
                i = blob.find(b'resources.assets.resS')
            if i < 0:
                continue
            stream = blob[i:i + struct.unpack_from('<i', blob, i - 4)[0]].decode()
            offset, size = struct.unpack_from('<QI', blob, i - 16)
            texture = struct.unpack_from('<i', m, p + 24)[0]
            if not ((texture == 4 and size == w * h * 4) or (texture == 12 and size >= w * h)):   # 4: RGBA32, 12: DXT5
                continue
            with open(os.path.join(DATA, stream), 'rb') as r:
                r.seek(offset)
                data = r.read(size)
            write_png(os.path.join(folder, icon), w, h, dxt5(data, w, h) if texture == 12 else data)
            done[icon] = name
    missing = sorted(set(wanted) - set(done))
    if missing:
        raise SystemExit('game icons not found (has the game changed?): ' + ', '.join(missing))


def postscript_name(font):
    for i in range(struct.unpack_from('>H', font, 4)[0]):
        tag, _, off, _ = struct.unpack_from('>4sIII', font, 12 + 16 * i)
        if tag == b'name':
            count, strings = struct.unpack_from('>HH', font, off + 2)
            for j in range(count):
                platform, _, _, nid, length, at = struct.unpack_from('>HHHHHH', font, off + 6 + 12 * j)
                if nid == 6:
                    return font[off + strings + at: off + strings + at + length].decode('utf-16-be' if platform != 1 else 'latin1', 'replace')
    return None


def extract_font(path):
    m = mapped('resources.assets')
    for x in re.finditer(rb'OTTO\x00|\x00\x01\x00\x00\x00', m):   # an OpenType or TrueType file stored whole, its length just before it
        p = x.start()
        n = struct.unpack_from('<i', m, p - 4)[0] if p > 4 else 0
        if not (10000 < n < 3000000) or p + n > len(m):
            continue
        font = bytes(m[p:p + n])
        try:
            if postscript_name(font) != FONT:
                continue
        except struct.error:
            continue
        with open(path, 'wb') as f:
            f.write(font)
        return
    raise SystemExit('the game font %s was not found (has the game changed?)' % FONT)


MIXED = ('Alcohol', 'Sodium Chloride')   # the game's own liquids: shown as a pair with our vapour, the liquid being the game's picture


def rows_for(icons):
    defs = {}
    for f in sorted(glob.glob(os.path.join(MOD, 'Data', 'GasCore', 'definitions', '*.json'))):
        for x in json.load(open(f, encoding='utf-8-sig')):
            defs[x['key']] = x
    names = json.load(open(os.path.join(MOD, 'Data', 'GasCore', 'localization', 'EN.json'), encoding='utf-8-sig'))['gases']
    art = open(os.path.join(MOD, 'Content', 'GasIconArt.cs'), encoding='utf-8-sig').read()
    const = dict(re.findall(r'(\w+) = "(#[0-9A-Fa-f]{6}|)"', art))
    found = re.findall(r'\{ "([\w-]+:\w+)", new Halves\((\w+), "(\w+)"(?:, (?:"(\w+)"|null))?(?:, (\w+))?\) \}', art)
    splits = {k: (const[r], top, bottom or '') for k, r, top, bottom, _ in found}
    lefts = {k: const[left] for k, _, _, _, left in found if left}
    fixed = [l.split('\t') for l in open(os.path.join(TOOLS, 'icon_sheet_fixed.tsv'), encoding='utf-8').read().splitlines() if l]
    used = set()

    def colour(k):
        return defs[k]['display']['color']

    def pair(rows, section, name, gas, liquid):
        used.update((gas, liquid))
        if gas in splits:
            right, top, bottom = splits[gas]
            rows.append([section, name, 'split', top + ';' + bottom, lefts.get(gas, colour(gas)) + ';' + (right or colour(gas)), lefts.get(liquid, colour(liquid)) + ';' + (right or colour(liquid))])
        else:
            rows.append([section, name, 'reg', defs[gas]['display']['symbol'], colour(gas), colour(liquid)])

    rows = []
    for r in fixed:
        if r[0] == 'P|The base game' and r[1] not in MIXED:   # these two are drawn beside our vapour below
            rows.append(r[:4] + [os.path.join(icons, p) if p else '' for p in r[4:6]])
    def mixed(section, name, vapour, picture):
        right, top, bottom = splits[vapour]
        used.add(vapour)
        rows.append([section, name, 'split', top + ';' + bottom, lefts.get(vapour, colour(vapour)) + ';' + (right or colour(vapour)), os.path.join(icons, picture)])

    for name, k in (('Ammonia', 'ammonia'), ('Sulphur Dioxide', 'sulphur_dioxide'), ('Hydrogen Sulphide', 'hydrogen_sulphide'), ('Sulphur', 'sulphur'),
                    ('Sulphuric Acid', 'sulphuric_acid'), ('Nitric Oxide', 'nitric_oxide'), ('Nitrogen Dioxide', 'nitrogen_dioxide'), ('Nitric Acid', 'nitric_acid'), ('Titanium Tetrachloride', 'titanium_tetrachloride'),
                    ('Hydrogen Peroxide', 'hydrogen_peroxide'), ('Hydroiodic Acid', 'hydroiodic_acid')):
        gas = 'regolith:sulphur_vapour' if k == 'sulphur' else 'regolith:' + k
        liquid = 'regolith:hydroiodic_acid_solution' if k == 'hydroiodic_acid' else 'regolith:liquid_' + k
        pair(rows, 'P|Regolith: gases and their liquids', name, gas, liquid)
    mixed('P|Regolith: gases and their liquids', 'Alcohol', 'regolith:alcohol_vapour', 'icon-LiquidAlcohol.png')
    mixed('P|Regolith: molten salts and their vapours', 'Sodium Chloride', 'regolith:sodium_chloride_vapour', 'icon-LiquidSodiumChloride.png')
    used.add('regolith:liquid_sodium_chloride')    # Regolith's replacement for the game's molten salt looks the same as the game's, so only the game's picture is drawn
    for k in ('potassium_chloride', 'lithium_chloride', 'sodium_bromide', 'sodium_iodide', 'magnesium_chloride', 'calcium_chloride', 'calcium_fluoride',
              'sodium_hydroxide', 'lead_sulphide'):    # molten salts that boil: a liquid and its vapour
        pair(rows, 'P|Regolith: molten salts and their vapours', names['regolith:liquid_' + k]['name'].replace('Molten ', ''), 'regolith:%s_vapour' % k, 'regolith:liquid_' + k)
    for k in ('regolith:sodium_vapour', 'regolith:sodium_tetrafluoroaluminate_vapour'):   # vapours with no liquid of their own
        right, top, bottom = splits[k]
        used.add(k)
        rows.append(['P|Regolith: gases and their liquids', names[k]['name'], 'split', top + ';' + bottom, lefts.get(k, colour(k)) + ';' + (right or colour(k)), ''])
    for r in fixed:
        if r[0] != 'P|GasCore pack chemicals':
            continue
        if r[1].startswith('Hydrogen Fluoride'):   # Regolith redraws this one in two halves
            right, top, bottom = splits['halogens:hydrogen_fluoride']
            r = [r[0], r[1], 'split', top + ';' + bottom, r[4] + ';' + right, r[5] + ';' + right]
        rows.append(r)
    used.update(k for k in defs if not defs[k]['gameplay']['stationpedia'])   # kept only for older saves
    for k in defs:
        if k.endswith('_solution') and k not in used:
            right, top, bottom = splits[k]
            used.add(k)
            rows.append(['S|Regolith: solutions (liquid only)', names[k]['name'], 'split', top + ';' + bottom, '', colour(k) + ';' + right])
    for k in defs:   # anything left is a liquid with no gas of its own: GasCore letters it with the symbol less its leading L
        if k in used:
            continue
        if defs[k]['identity']['matterState'] != 'Liquid':
            raise SystemExit('%s is a gas with no row on the sheet: add its pair to rows_for in Tools/make_icon_sheet.py' % k)
        section = 'S|Regolith: other liquids (no gas)'
        if k in splits:
            right, top, bottom = splits[k]
            rows.append([section, names[k]['name'], 'split', top + ';' + bottom, '', lefts.get(k, colour(k)) + ';' + (right or colour(k))])
        else:
            symbol = defs[k]['display']['symbol']
            rows.append([section, names[k]['name'], 'reg', symbol[1:] if symbol.startswith('L') else symbol, '', colour(k)])
        used.add(k)
    if used != set(defs):
        raise SystemExit('rows and definitions differ: %s' % (set(defs) ^ used))
    return rows, len(defs)


def main():
    work = tempfile.mkdtemp(prefix='regolith-icons-')
    try:
        icons = os.path.join(work, 'icons')
        os.mkdir(icons)
        fixed = [l.split('\t') for l in open(os.path.join(TOOLS, 'icon_sheet_fixed.tsv'), encoding='utf-8').read().splitlines() if l]
        extract_icons({p for r in fixed if r[0] == 'P|The base game' for p in r[4:6] if p}, icons)
        font = os.path.join(work, 'game-font.ttf')
        extract_font(font)
        rows, count = rows_for(icons)
        tsv = os.path.join(work, 'rows.tsv')
        with open(tsv, 'w', encoding='utf-8', newline='\n') as f:
            f.write(''.join('\t'.join(r) + '\n' for r in rows))
        done = subprocess.run(['powershell', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', os.path.join(TOOLS, 'icon_sheet.ps1'),
                               '-Tsv', tsv, '-Out', OUT, '-FontFile', font])
        if done.returncode != 0:
            raise SystemExit('drawing failed')
        print('%d definitions, %d entries on the sheet' % (count, len(rows)))
    finally:
        shutil.rmtree(work, ignore_errors=True)   # the game's own pictures and font go with it


if __name__ == '__main__':
    main()
