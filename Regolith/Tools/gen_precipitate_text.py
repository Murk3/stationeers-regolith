"""Writes the name and description records of the generated precipitate items (Wet X, X Filter Cake, Crude X) into the four language files.

One pass per precipitate in Data/Chemistry/precipitates.json, so a new precipitate is one data entry plus a run of this script. The product's own
name is read from its record in each language file and put into a pattern. The records sit between two marker comments and are rewritten on every run.
Run from the Regolith project folder:  python Tools/gen_precipitate_text.py
"""
import json, re, xml.sax.saxutils as su

# Crude X exists only where the mother liquor leaves something besides the product when it dries (Precipitate.HasCrude in Mining/Precipitates.cs).
LANGS = {
    'english': dict(wet='Wet {0}', cake='{0} Filter Cake', crude='Crude {0}',
        wet_d='{0} straight from a Precipitation Tank, still carrying its mother liquor. Wash it in a Belt Filter. Dried unwashed, in warm air (above 323 K) or a kiln, it becomes crude and its water is lost.',
        cake_d='{0} washed in a Belt Filter. It keeps a little water and dries in warm air (above 323 K) or in a kiln.',
        crude_d='{0} dried without washing, with the salts of its mother liquor dried into it: not usable as it is. Give it water in a Leach Tank to make it wet again, then wash it in a Belt Filter.'),
    'german': dict(wet='{0} (feucht)', cake='{0}-Filterkuchen', crude='{0} (roh)',
        wet_d='{0} direkt aus einem Fällungstank, noch mit Mutterlauge. Wasche es in einem Bandfilter. Ungewaschen getrocknet, in warmer Luft (über 323 K) oder im Ofen, wird es roh und sein Wasser geht verloren.',
        cake_d='{0}, im Bandfilter gewaschen. Es behält etwas Wasser und trocknet in warmer Luft (über 323 K) oder im Ofen.',
        crude_d='{0}, ungewaschen getrocknet, mit den eingetrockneten Salzen der Mutterlauge: so nicht verwendbar. Befeuchte es mit Wasser in einem Laugungsbehälter und wasche es dann in einem Bandfilter.'),
    'french': dict(wet='{0} humide', cake='Gâteau de filtration de {0}', crude='{0} brut',
        wet_d='{0} tel qu\'il sort d\'une cuve de précipitation, encore imprégné de liqueur mère. Lavez-le dans un filtre à bande. Séché sans lavage, à l\'air chaud (au-dessus de 323 K) ou au four, il devient brut et son eau est perdue.',
        cake_d='{0} lavé dans un filtre à bande. Il garde un peu d\'eau et sèche à l\'air chaud (au-dessus de 323 K) ou au four.',
        crude_d='{0} séché sans lavage, avec les sels de la liqueur mère pris dans la masse : inutilisable tel quel. Remouillez-le avec de l\'eau dans une cuve de lixiviation, puis lavez-le dans un filtre à bande.'),
    'spanish': dict(wet='{0} húmedo', cake='Torta de filtración de {0}', crude='{0} crudo',
        wet_d='{0} recién salido de un tanque de precipitación, aún con su licor madre. Lávalo en un filtro de banda. Si se seca sin lavar, con aire cálido (por encima de 323 K) o en un horno, queda crudo y pierde su agua.',
        cake_d='{0} lavado en un filtro de banda. Conserva algo de agua y se seca con aire cálido (por encima de 323 K) o en un horno.',
        crude_d='{0} secado sin lavar, con las sales del licor madre secadas dentro: no sirve así. Vuelve a mojarlo con agua en un tanque de lixiviación y lávalo después en un filtro de banda.'),
}
# A dryOnly entry (nothing to wash out) has one wet item, with its own name and description.
DRY_ONLY = {'calcium_carbonate': {
    'english': ('Wet Chalk Mud', 'Chalk (calcium carbonate) straight from the Gas Absorber, about a fifth water. There is nothing in it to wash out: dry it in warm air (above 323 K) or in a kiln to get Limestone.'),
    'german': ('Feuchter Kreideschlamm', 'Kreide (Calciumcarbonat) direkt aus dem Gasabsorber, etwa ein Fünftel Wasser. Es ist nichts auszuwaschen: trockne sie in warmer Luft (über 323 K) oder im Ofen zu Kalkstein.'),
    'french': ('Boue de craie humide', "Craie (carbonate de calcium) telle qu'elle sort de l'absorbeur de gaz, environ un cinquième d'eau. Il n'y a rien à laver : séchez-la à l'air chaud (au-dessus de 323 K) ou au four pour obtenir du calcaire."),
    'spanish': ('Lodo de creta húmedo', 'Creta (carbonato de calcio) recién salida del absorbedor de gas, con una quinta parte de agua. No hay nada que lavar: sécala con aire cálido (por encima de 323 K) o en un horno para obtener caliza.'),
}, 'gypsum': {
    'english': ('Wet Gypsum', 'Gypsum straight from the Gas Absorber, about a quarter water. There is nothing in it worth washing out: dry it in warm air (above 323 K) or in a kiln to get Gypsum.'),
    'german': ('Feuchter Gips', 'Gips direkt aus dem Gasabsorber, etwa ein Viertel Wasser. Es lohnt sich nichts auszuwaschen: trockne ihn in warmer Luft (über 323 K) oder im Ofen zu Gips.'),
    'french': ('Gypse humide', "Gypse tel qu'il sort de l'absorbeur de gaz, environ un quart d'eau. Il n'y a rien qui vaille d'être lavé : séchez-le à l'air chaud (au-dessus de 323 K) ou au four pour obtenir du gypse."),
    'spanish': ('Yeso húmedo', 'Yeso recién salido del absorbedor de gas, con una cuarta parte de agua. No hay nada que merezca lavarse: sécalo con aire cálido (por encima de 323 K) o en un horno para obtener yeso.'),
}}
BEGIN, END = '\t\t<!-- GENERATED precipitate items (Tools/gen_precipitate_text.py): begin -->', '\t\t<!-- GENERATED precipitate items: end -->'
PREFIX = 'ItemRegolith'
# Told apart from another entry of the same product: put after the Wet and Crude names.
SUFFIX = {'aluminium_hydroxide_caustic': {'english': ' (caustic)', 'german': ' (alkalisch)', 'french': ' (caustique)', 'spanish': ' (cáustico)'},
          'lithium_carbonate_chloride': {'english': ' (chloride)', 'german': ' (Chlorid)', 'french': ' (chlorure)', 'spanish': ' (cloruro)'}}
# A wet item that does not come out of the Precipitation Tank: the words in its description that name the machine are swapped (the tank's phrase, then the real one).
ABSORBER = {'english': ('a Precipitation Tank', 'a Gas Absorber'), 'german': ('einem Fällungstank', 'einem Gasabsorber'),
            'french': ("d'une cuve de précipitation", "d'un absorbeur de gaz"), 'spanish': ('un tanque de precipitación', 'un absorbedor de gas')}
MADE_IN = {'sodium_bicarbonate': ABSORBER}

data = json.load(open('Data/Chemistry/precipitates.json', encoding='utf-8'))
for lang, pat in LANGS.items():
    path = 'GameData/Language/%s.xml' % lang
    s = open(path, encoding='utf-8', newline='').read()
    nl = '\r\n' if '\r\n' in s else '\n'
    out = [BEGIN]
    for p in data:
        m = re.search(r'<Key>%s</Key>\s*<Value>(.*?)</Value>' % re.escape(p['product']), s, re.S)
        if not m: raise SystemExit('%s: no record for %s' % (lang, p['product']))
        name = m.group(1)   # already escaped XML
        product_base = p['product'][len(PREFIX):]
        base = p.get('name') or product_base
        if p.get('dryOnly'):
            vn, vd = DRY_ONLY[p['id']][lang]
            out += ['\t\t<RecordThing>', '\t\t\t<Key>%sWet%s</Key>' % (PREFIX, base), '\t\t\t<Value>%s</Value>' % su.escape(vn), '\t\t\t<Description>%s</Description>' % su.escape(vd), '\t\t</RecordThing>']
            continue
        sfx = SUFFIX.get(p['id'], {}).get(lang, '')
        items = [('%sWet%s' % (PREFIX, base), pat['wet'] + sfx, pat['wet_d'])]
        if not p.get('sharedCake'):
            items.append(('%s%sFilterCake' % (PREFIX, product_base), pat['cake'], pat['cake_d']))
        if any(e.get('saltItem') and e.get('saltItem') != p['product'] and e.get('saltItemPerMol', 0) > 0 for e in p.get('entrained', [])):
            items.append(('%sCrude%s' % (PREFIX, base), pat['crude'] + sfx, pat['crude_d']))
        if p['id'] in MADE_IN:
            old, new = MADE_IN[p['id']][lang]
            assert old in items[0][2], (lang, old)
            items[0] = (items[0][0], items[0][1], items[0][2].replace(old, new))
        if lang == 'french' and name[:1].lower() in 'aeiouhé':   # elision: "de Hydroxyde" is "d'Hydroxyde"
            items = [(k, vn.replace('de {0}', "d'{0}"), vd) for k, vn, vd in items]
        for key, vn, vd in items:
            out += ['\t\t<RecordThing>', '\t\t\t<Key>%s</Key>' % key, '\t\t\t<Value>%s</Value>' % vn.format(name), '\t\t\t<Description>%s</Description>' % su.escape(vd).replace('{0}', name), '\t\t</RecordThing>']
    out.append(END)
    block = nl.join(out) + nl
    if BEGIN in s:
        s = re.sub(re.escape(BEGIN) + r'.*?' + re.escape(END) + r'\r?\n', lambda _: block, s, flags=re.S)
    else:
        anchor = '\t\t<RecordThing>' + nl + '\t\t\t<Key>ItemRegolithSoilCan</Key>'
        assert anchor in s, lang
        s = s.replace(anchor, block + anchor, 1)
    open(path, 'w', encoding='utf-8', newline='').write(s)
    import xml.dom.minidom; xml.dom.minidom.parse(path)
    print(lang, 'ok')
