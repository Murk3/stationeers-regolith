#!/usr/bin/env python3
"""
Regolith Stationpedia generator (run from anywhere; paths are relative to this file).

For each language (English, French, German, Spanish) it writes into GameData/Language/<language>.xml:
  1. a "Found on:" sentence at the end of each mineral item's description (replaced on every run)
  2. a <HelpPage> block of Guides pages: the hand-written Pedia/<lang>/*.txt pages (Pedia/*.txt for English) plus a generated
     "minerals by world" page.

Reads   Data/Profiles/*.json              what each world's ground holds (draft profiles)
        Data/Chemistry/associations.json  which ores enrich which minerals, and the environment gates
        Mining/Minerals.cs, Content/ContentRegistry.cs   species name -> item name
It follows RegionChemistry.cs: a mineral is on a world if its default soil or rock has it, or a seed puts it there where its environment gate passes.
Run it again after any change to a world profile or to a page.
"""
import glob, json, os, re, sys
from xml.sax.saxutils import escape

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
P = lambda *a: os.path.join(ROOT, *a)

ROCK_SEED_SCALE = 0.25            # RegionChemistry.RockSeedScale
ROCK_ONLY = 'nativeSulphur'
BULK = ('silicate', 'ironOxide', 'waterIce', 'carbonDioxideIce', 'sulphurDioxideIce', 'methaneIce', 'nitrogenIce', 'silica', 'oxygenIce', 'hydrogenPeroxideIce', 'sulphuricAcidIce')
WORLD_ORDER = ['Mars2', 'Lunar', 'Venus', 'Vulcan', 'Europa', 'Mimas', 'Titan', 'Antarctica']
ORE_KEYS = ['Iron', 'Silicon', 'Copper', 'Gold', 'Silver', 'Lead', 'Nickel', 'Cobalt', 'Hydrocarbon', 'Uranium', 'Ice']
TRACE_KEYS = ['copperOre', 'leadOre', 'nickelOre', 'silverOre', 'goldOre', 'cobaltOre']
NBSP = ' '

# ---------------------------------------------------------------- language tables
LANGS = {
    'en': dict(
        file='english.xml', pedia='Pedia', dec='.', nbsp=' ', sep_or='or',
        worlds={'Mars2': 'Mars', 'Lunar': 'the Moon', 'Antarctica': 'Antarctica', 'Europa': 'Europa', 'Mimas': 'Mimas', 'Titan': 'Titan', 'Venus': 'Venus', 'Vulcan': 'Vulcan'},
        found='Found on:', soil='soil', rock='rock', trace='trace', under='under 0.1%',
        vein=' Also as veins in the ground on {0}: yellow sulphur crystals in rock.',
        richer=' Richer in deep-mining regions with {0}.',
        ores={'Iron': 'iron ore', 'Silicon': 'silicon ore', 'Copper': 'copper ore', 'Gold': 'gold ore', 'Silver': 'silver ore', 'Lead': 'lead ore', 'Nickel': 'nickel ore', 'Cobalt': 'cobalt ore', 'Hydrocarbon': 'coal', 'Uranium': 'uranium ore', 'Ice': 'ice'},
        trace_ores={'copperOre': 'copper ore', 'leadOre': 'lead ore', 'nickelOre': 'nickel ore', 'silverOre': 'silver ore', 'goldOre': 'gold ore', 'cobaltOre': 'cobalt ore'},
        coal='coal (carbon)', iron_nickel='iron-nickel metal, as {THING:ItemDirtyOre} (split it in the Centrifuge)',
        page_key='Key', title='Regolith: minerals by world',
        intro="What each world's ground holds. Soil is screened in a {THING:StructureRegolithTrommel}; rock (Stone) is crushed in a {THING:StructureRegolithRockCrusher}. Figures are the share of the soil or rock composition as set in the world profile. They are first drafts and may change. A mineral marked trace is only seeded in small amounts. Deep-mining regions of some ores are richer in some minerals: each mineral's own page says which. Every page starts at {LINK:RegolithGuidePage;the guide}.",
        absent="Not found on any world yet (the items and their recipes exist, but no world's ground carries them so far): {0}.",
        setting='Setting: {0}.', bulk='Bulk: {0}.', none='none',
        flags={'water': 'water', 'redox': 'redox', 'hydrothermal': 'hydrothermal', 'climate': 'climate'},
        vals={'liquid': 'liquid', 'frozen': 'frozen', 'none': 'none', 'oxidised': 'oxidised', 'reduced': 'reduced', 'mixed': 'mixed', 'yes': 'yes', 'no': 'no', 'cold': 'cold', 'mild': 'mild', 'hot': 'hot'},
        bulk_labels={'silica': 'silica (quartz)', 'silicate': 'silicate rock', 'ironOxide': 'iron oxide', 'waterIce': 'water ice', 'carbonDioxideIce': 'carbon dioxide ice', 'sulphurDioxideIce': 'sulphur dioxide ice', 'methaneIce': 'methane ice', 'nitrogenIce': 'nitrogen ice', 'oxygenIce': 'oxygen ice', 'hydrogenPeroxideIce': 'hydrogen peroxide ice', 'sulphuricAcidIce': 'sulphuric acid ice'},
        vein_line='Native sulphur also forms veins in the ground, yellow crystals in rock; mine them like ice veins.', vein_hot=' It is hotter here than sulphur melts: a mined pile starts melting at once, so get it into a pack.'),
    'fr': dict(
        file='french.xml', pedia='Pedia/fr', dec=',', nbsp=NBSP, sep_or='ou',
        worlds={'Mars2': 'Mars', 'Lunar': 'la Lune', 'Antarctica': "l'Antarctique", 'Europa': 'Europe', 'Mimas': 'Mimas', 'Titan': 'Titan', 'Venus': 'Vénus', 'Vulcan': 'Vulcain'},
        found='Présent sur :', soil='sol', rock='roche', trace='traces', under='moins de 0,1 %',
        vein=' Existe aussi en veines dans le sol ({0}) : des cristaux de soufre jaunes dans la roche.',
        richer=" Plus riche dans les régions d'extraction profonde contenant {0}.",
        ores={'Iron': 'du minerai de fer', 'Silicon': 'du minerai de silicium', 'Copper': 'du minerai de cuivre', 'Gold': "du minerai d'or", 'Silver': "du minerai d'argent", 'Lead': 'du minerai de plomb', 'Nickel': 'du minerai de nickel', 'Cobalt': 'du minerai de cobalt', 'Hydrocarbon': 'du charbon', 'Uranium': "du minerai d'uranium", 'Ice': 'de la glace'},
        trace_ores={'copperOre': 'minerai de cuivre', 'leadOre': 'minerai de plomb', 'nickelOre': 'minerai de nickel', 'silverOre': "minerai d'argent", 'goldOre': "minerai d'or", 'cobaltOre': 'minerai de cobalt'},
        coal='charbon (carbone)', iron_nickel='métal fer-nickel, sous forme de {THING:ItemDirtyOre} (à séparer dans la centrifugeuse)',
        title='Regolith : minéraux par monde',
        intro="Ce que contient le sol de chaque monde. La terre est criblée dans un {THING:StructureRegolithTrommel} ; la roche (Pierre) est concassée dans un {THING:StructureRegolithRockCrusher}. Les chiffres donnent la part de chaque minéral dans la composition du sol ou de la roche, telle que définie dans le profil du monde. Ce sont des premières versions, susceptibles de changer. Un minéral marqué « traces » n'est présent qu'en petites quantités. Les régions d'extraction profonde de certains minerais sont plus riches en certains minéraux : la page de chaque minéral l'indique. Chaque page part du {LINK:RegolithGuidePage;guide}.",
        absent="Pas encore présents sur un monde (les objets et leurs recettes existent, mais le sol d'aucun monde ne les contient pour l'instant) : {0}.",
        setting='Cadre : {0}.', bulk='Gros constituants : {0}.', none='aucun',
        flags={'water': 'eau', 'redox': 'oxydoréduction', 'hydrothermal': 'hydrothermalisme', 'climate': 'climat'},
        vals={'liquid': 'liquide', 'frozen': 'gelée', 'none': 'aucune', 'oxidised': 'oxydé', 'reduced': 'réduit', 'mixed': 'mixte', 'yes': 'oui', 'no': 'non', 'cold': 'froid', 'mild': 'tempéré', 'hot': 'chaud'},
        bulk_labels={'silica': 'silice (quartz)', 'silicate': 'roche silicatée', 'ironOxide': 'oxyde de fer', 'waterIce': "glace d'eau", 'carbonDioxideIce': 'glace de dioxyde de carbone', 'sulphurDioxideIce': 'glace de dioxyde de soufre', 'methaneIce': 'glace de méthane', 'nitrogenIce': "glace d'azote", 'oxygenIce': "glace d'oxygène", 'hydrogenPeroxideIce': "glace de peroxyde d'hydrogène", 'sulphuricAcidIce': "glace d'acide sulfurique"},
        vein_line='Le soufre natif forme aussi des veines dans le sol, des cristaux jaunes dans la roche ; minez-les comme des veines de glace.', vein_hot=' Il fait ici plus chaud que le point de fusion du soufre : un tas miné commence à fondre aussitôt, mettez-le dans un sac.'),
    'de': dict(
        file='german.xml', pedia='Pedia/de', dec=',', nbsp=NBSP, sep_or='oder',
        worlds={'Mars2': 'Mars', 'Lunar': 'Mond', 'Antarctica': 'Antarktis', 'Europa': 'Europa', 'Mimas': 'Mimas', 'Titan': 'Titan', 'Venus': 'Venus', 'Vulcan': 'Vulkan'},
        found='Vorkommen:', soil='Boden', rock='Gestein', trace='Spuren', under='unter 0,1 %',
        vein=' Auch als Adern im Boden ({0}): gelbe Schwefelkristalle im Gestein.',
        richer=' Reicher in Tiefbau-Regionen mit {0}.',
        ores={'Iron': 'Eisenerz', 'Silicon': 'Siliziumerz', 'Copper': 'Kupfererz', 'Gold': 'Golderz', 'Silver': 'Silbererz', 'Lead': 'Bleierz', 'Nickel': 'Nickelerz', 'Cobalt': 'Kobalterz', 'Hydrocarbon': 'Kohle', 'Uranium': 'Uranerz', 'Ice': 'Eis'},
        trace_ores={'copperOre': 'Kupfererz', 'leadOre': 'Bleierz', 'nickelOre': 'Nickelerz', 'silverOre': 'Silbererz', 'goldOre': 'Golderz', 'cobaltOre': 'Kobalterz'},
        coal='Kohle (Kohlenstoff)', iron_nickel='Eisen-Nickel-Metall, als {THING:ItemDirtyOre} (in der Zentrifuge trennen)',
        title='Regolith: Minerale nach Welt',
        intro='Was der Boden jeder Welt enthält. Erdboden wird in einer {THING:StructureRegolithTrommel} gesiebt; Gestein (Stein) wird in einem {THING:StructureRegolithRockCrusher} gebrochen. Die Zahlen geben den Anteil an der Zusammensetzung von Boden oder Gestein an, wie im Weltprofil festgelegt. Es sind erste Entwürfe, die sich noch ändern können. Ein Mineral mit „Spuren“ kommt nur in kleinen Mengen vor. Tiefbau-Regionen bestimmter Erze sind reicher an manchen Mineralen: Die Seite des jeweiligen Minerals nennt sie. Jede Seite beginnt beim {LINK:RegolithGuidePage;Leitfaden}.',
        absent='Noch auf keiner Welt zu finden (die Gegenstände und ihre Rezepte gibt es, aber bisher enthält der Boden keiner Welt sie): {0}.',
        setting='Umgebung: {0}.', bulk='Hauptbestandteile: {0}.', none='keine',
        flags={'water': 'Wasser', 'redox': 'Redox', 'hydrothermal': 'Hydrothermalismus', 'climate': 'Klima'},
        vals={'liquid': 'flüssig', 'frozen': 'gefroren', 'none': 'keines', 'oxidised': 'oxidiert', 'reduced': 'reduziert', 'mixed': 'gemischt', 'yes': 'ja', 'no': 'nein', 'cold': 'kalt', 'mild': 'gemäßigt', 'hot': 'heiß'},
        bulk_labels={'silica': 'Kieselsäure (Quarz)', 'silicate': 'Silikatgestein', 'ironOxide': 'Eisenoxid', 'waterIce': 'Wassereis', 'carbonDioxideIce': 'Kohlendioxideis', 'sulphurDioxideIce': 'Schwefeldioxideis', 'methaneIce': 'Methaneis', 'nitrogenIce': 'Stickstoffeis', 'oxygenIce': 'Sauerstoffeis', 'hydrogenPeroxideIce': 'Wasserstoffperoxideis', 'sulphuricAcidIce': 'Schwefelsäureeis'},
        vein_line='Gediegener Schwefel bildet im Boden auch Adern, gelbe Kristalle im Gestein; baue sie ab wie Eisadern.', vein_hot=' Hier ist es heißer als der Schmelzpunkt von Schwefel: ein abgebauter Haufen beginnt sofort zu schmelzen, also ab damit in einen Beutel.'),
    'es': dict(
        file='spanish.xml', pedia='Pedia/es', dec=',', nbsp=NBSP, sep_or='o',
        worlds={'Mars2': 'Marte', 'Lunar': 'la Luna', 'Antarctica': 'la Antártida', 'Europa': 'Europa', 'Mimas': 'Mimas', 'Titan': 'Titán', 'Venus': 'Venus', 'Vulcan': 'Vulcan'},
        found='Se encuentra en:', soil='suelo', rock='roca', trace='trazas', under='menos del 0,1 %',
        vein=' También como vetas en el terreno ({0}): cristales amarillos de azufre en la roca.',
        richer=' Más abundante en regiones de minería profunda con {0}.',
        ores={'Iron': 'mineral de hierro', 'Silicon': 'mineral de silicio', 'Copper': 'mineral de cobre', 'Gold': 'mineral de oro', 'Silver': 'mineral de plata', 'Lead': 'mineral de plomo', 'Nickel': 'mineral de níquel', 'Cobalt': 'mineral de cobalto', 'Hydrocarbon': 'carbón', 'Uranium': 'mineral de uranio', 'Ice': 'hielo'},
        trace_ores={'copperOre': 'mineral de cobre', 'leadOre': 'mineral de plomo', 'nickelOre': 'mineral de níquel', 'silverOre': 'mineral de plata', 'goldOre': 'mineral de oro', 'cobaltOre': 'mineral de cobalto'},
        coal='carbón (carbono)', iron_nickel='metal de hierro y níquel, como {THING:ItemDirtyOre} (sepárelo en la centrifugadora)',
        title='Regolith: minerales por mundo',
        intro='Lo que contiene el suelo de cada mundo. La tierra se criba en una {THING:StructureRegolithTrommel}; la roca (Piedra) se tritura en una {THING:StructureRegolithRockCrusher}. Las cifras son la parte de cada mineral en la composición del suelo o de la roca, tal como se define en el perfil del mundo. Son primeros borradores y pueden cambiar. Un mineral marcado como «trazas» solo aparece en pequeñas cantidades. Las regiones de minería profunda de algunos minerales son más ricas en ciertos minerales: la página de cada mineral lo indica. Cada página parte de la {LINK:RegolithGuidePage;guía}.',
        absent='Aún no se encuentran en ningún mundo (los objetos y sus recetas existen, pero por ahora el suelo de ningún mundo los contiene): {0}.',
        setting='Entorno: {0}.', bulk='Componentes principales: {0}.', none='ninguno',
        flags={'water': 'agua', 'redox': 'redox', 'hydrothermal': 'hidrotermalismo', 'climate': 'clima'},
        vals={'liquid': 'líquida', 'frozen': 'helada', 'none': 'ninguna', 'oxidised': 'oxidado', 'reduced': 'reducido', 'mixed': 'mixto', 'yes': 'sí', 'no': 'no', 'cold': 'frío', 'mild': 'templado', 'hot': 'cálido'},
        bulk_labels={'silica': 'sílice (cuarzo)', 'silicate': 'roca silicatada', 'ironOxide': 'óxido de hierro', 'waterIce': 'hielo de agua', 'carbonDioxideIce': 'hielo de dióxido de carbono', 'sulphurDioxideIce': 'hielo de dióxido de azufre', 'methaneIce': 'hielo de metano', 'nitrogenIce': 'hielo de nitrógeno', 'oxygenIce': 'hielo de oxígeno', 'hydrogenPeroxideIce': 'hielo de peróxido de hidrógeno', 'sulphuricAcidIce': 'hielo de ácido sulfúrico'},
        vein_line='El azufre nativo también forma vetas en el terreno, cristales amarillos en la roca; mínelas como las vetas de hielo.', vein_hot=' Aquí hace más calor que el punto de fusión del azufre: un montón extraído empieza a fundirse al instante, así que guárdelo en una mochila.'),
}


def read(path):
    with open(path, encoding='utf-8', newline='') as f:
        return f.read()


def load_species_items():
    """species -> item prefab name, from Minerals.cs and the constants in ContentRegistry.cs"""
    consts = dict(re.findall(r'public const string (\w+Name)\s*=\s*"([^"]+)"', read(P('Content', 'ContentRegistry.cs'))))
    out = {}
    src = read(P('Mining', 'Minerals.cs'))
    for sp, ref in re.findall(r'\{\s*"(\w+)",\s*(?:Murk\.Regolith\.Content\.)?ContentRegistry\.(\w+Name)\s*\}', src):
        if ref in consts:
            out[sp] = consts[ref]
    for sp, lit in re.findall(r'\{\s*"(\w+)",\s*"(Item\w+)"\s*\}', src):   # vanilla items: carbon -> coal, trace ores
        out.setdefault(sp, lit)
    return out


def load_names(xml):
    return dict(re.findall(r'<Key>(\w+)</Key>\s*<Value>([^<]*)</Value>', xml))


def passes(env, gates, mineral):
    alts = gates.get(mineral)
    if not alts:
        return True
    for clause in alts:
        ok = True
        for k, vals in clause.items():
            have = env.get(k)
            if not have:
                continue
            if have.lower() not in [v.lower() for v in vals]:
                ok = False
                break
        if ok:
            return True
    return False


def num(x, L, digits):
    s = f'{x:.{digits}f}'
    return s.replace('.', L['dec'])


def pct(v, L):
    x = v * 100
    if x >= 10: t = num(x, L, 0)
    elif x >= 1: t = num(x, L, 1)
    elif x >= 0.1: t = num(x, L, 2)
    else: return L['under']
    return t + (L['nbsp'] if L['dec'] == ',' else '') + '%'


def occurrences(profiles, assoc, species_items):
    """world -> species -> {'soil': share or None, 'rock': share or None, 'seed': bool}"""
    gates = assoc['gates']
    res = {}
    for w, prof in profiles.items():
        env = prof.get('environment', {})
        d = prof.get('default', {})
        soil, rock = dict(d.get('soil', {})), dict(d.get('rock', {}))
        entry = {}
        for sp in set(soil) | set(rock):
            entry[sp] = {'soil': soil.get(sp), 'rock': rock.get(sp), 'seed': False}
        for sp, v in (prof.get('seeds') or {}).items():
            known = sp in species_items or sp in ('ironOxide', ROCK_ONLY)
            if not known or not passes(env, gates, sp):
                continue
            e = entry.setdefault(sp, {'soil': None, 'rock': None, 'seed': True})
            if sp not in soil and sp != ROCK_ONLY:
                e['soil'] = v; e['seed'] = True
            if sp not in rock:
                e['rock'] = v * ROCK_SEED_SCALE; e['seed'] = True
        res[w] = entry
    return res


def richer_ores(profiles, assoc, w, sp):
    env = profiles[w].get('environment', {})
    gate_ok = passes(env, assoc['gates'], sp)
    ores = set()
    defl = profiles[w].get('deflections') or {}
    for ore, table in assoc['ores'].items():
        m = table.get(sp)
        if ore in defl and sp in defl[ore]:
            m = defl[ore][sp]
        if m and m > 1 and gate_ok:
            ores.add(ore)
    return ores


def join_or(items, L):
    return items[0] if len(items) == 1 else ', '.join(items[:-1]) + ' ' + L['sep_or'] + ' ' + items[-1]


def where_text(w, e, L):
    s, r = e.get('soil'), e.get('rock')
    if s and r: t = f"{L['soil']} {pct(s, L)}, {L['rock']} {pct(r, L)}"
    elif s: t = f"{L['soil']} {pct(s, L)}"
    else: t = f"{L['rock']} {pct(r, L)}"
    return f"{L['worlds'][w]} ({t})"


def vein_worlds(profiles):
    return [w for w in WORLD_ORDER if (profiles.get(w) or {}).get('nativeSulphurVeins', {}).get('density', 0) > 0]


def found_on(sp, occ, profiles, assoc, L):
    parts, ores = [], set()
    for w in WORLD_ORDER:
        e = occ.get(w, {}).get(sp)
        if not e or (not e.get('soil') and not e.get('rock')):
            continue
        parts.append(where_text(w, e, L))
        ores |= richer_ores(profiles, assoc, w, sp)
    if not parts:
        return None
    text = L['found'] + ' ' + '; '.join(parts) + '.'
    if sp == 'nativeSulphur':
        text += L['vein'].format(', '.join(L['worlds'][w] for w in vein_worlds(profiles)))
    if ores:
        pick = [L['ores'][o] for o in ORE_KEYS if o in ores]
        text += L['richer'].format(join_or(pick, L))
    return text


def minerals_page(occ, profiles, species_items, names, L):
    lines = ['Key: RegolithMineralsPage', 'Title: ' + L['title'], '', L['intro'], '']
    absent = sorted(names[i] for sp, i in species_items.items() if i.startswith('ItemRegolith') and i in names
                    and not any(occ[w].get(sp, {}).get('soil') or occ[w].get(sp, {}).get('rock') for w in occ))
    if absent:
        lines += [L['absent'].format(', '.join(absent)), '']
    for w in WORLD_ORDER:
        prof = profiles.get(w)
        if not prof:
            continue
        env = prof.get('environment', {})
        name = L['worlds'][w]
        lines.append('{HEADER:' + name[0].upper() + name[1:] + '}')
        flags = ', '.join(f"{L['flags'][k]} {L['vals'].get(v, v)}" for k, v in env.items() if k in L['flags'])
        if flags:
            lines.append(L['setting'].format(flags))
        d = prof.get('default', {})
        bulk = []
        for sp in BULK:
            s, r = d.get('soil', {}).get(sp), d.get('rock', {}).get(sp)
            if s or r:
                bulk.append(f"{L['bulk_labels'][sp]} ({L['soil']} {pct(s, L) if s else L['none']}, {L['rock']} {pct(r, L) if r else L['none']})")
        if bulk:
            lines.append(L['bulk'].format('; '.join(bulk)))
        rows = []
        for sp, e in occ[w].items():
            if sp in BULK:
                continue
            tot = (e.get('soil') or 0) + (e.get('rock') or 0)
            if sp == 'ironNickel':   # the game's Dirty Ore, so it has no item of ours
                label = L['iron_nickel']
            elif sp in species_items:
                key = species_items[sp]
                if key.startswith('ItemRegolith'):
                    label = '{THING:' + key + '}'
                elif key == 'ItemCoalOre':
                    label = L['coal']
                else:
                    label = L['trace_ores'].get(sp, sp)
            elif sp == ROCK_ONLY:
                label = '{THING:ItemRegolithNativeSulphur}'
            elif sp in L['trace_ores']:
                label = L['trace_ores'][sp]
            else:
                continue
            soil, rock = e.get('soil'), e.get('rock')
            t = ', '.join(x for x in (f"{L['soil']} {pct(soil, L)}" if soil else '', f"{L['rock']} {pct(rock, L)}" if rock else '') if x)
            rows.append((tot, f'- {label}: {t}' + (f" ({L['trace']})" if e.get('seed') and tot < 0.01 else '')))
        lines += [line for _, line in sorted(rows, key=lambda x: (-x[0], x[1]))]
        if w in vein_worlds(profiles):
            lines.append('- ' + L['vein_line'] + (L['vein_hot'] if env.get('climate') == 'hot' else ''))
        lines.append('')
    return '\n'.join(lines).rstrip() + '\n'


def parse_page(text):
    head, _, body = text.replace('\r\n', '\n').partition('\n\n')
    meta = dict(l.split(': ', 1) for l in head.splitlines() if ': ' in l)
    return meta['Key'].strip(), meta['Title'].strip(), body.strip('\n')


# the game's own items a page may name (they are not in the mod's language files)
VANILLA_THINGS = {'ItemIronIngot', 'ItemCopperIngot', 'ItemNickelIngot', 'ItemLeadIngot', 'ItemSilverIngot', 'ItemGoldIngot', 'ItemSiliconIngot', 'ItemGlassSheets', 'ItemDirtyOre'}


def validate(body, key, thing_keys, page_keys):
    problems = []
    for t in re.findall(r'\{THING:([^}]+)\}', body):
        if t not in thing_keys:
            problems.append(f'{key}: {{THING:{t}}} is not an item or structure in the language file')
    for l in re.findall(r'\{LINK:([^;}]+);', body):
        if l not in page_keys:
            problems.append(f'{key}: {{LINK:{l}}} is not a page this generator makes')
    return problems


def build_language(code, profiles, assoc, species_items, occ):
    L = LANGS[code]
    xml_path = P('GameData', 'Language', L['file'])
    if not os.path.exists(xml_path):
        print(f'[{code}] {L["file"]} not found; skipped')
        return 0
    xml = read(xml_path)
    names = load_names(xml)
    english_names = load_names(read(P('GameData', 'Language', 'english.xml')))
    changed = 0
    for sp, item in species_items.items():
        if not item.startswith('ItemRegolith'):
            continue
        text = found_on(sp, occ, profiles, assoc, L)
        m = re.search(r'(<Key>' + item + r'</Key>\s*<Value>[^<]*</Value>\s*<Description>)([^<]*)(</Description>)', xml)
        if not m:
            print(f'[{code}] no description for {item}')
            continue
        desc = re.sub(r'\s*(Found on:|' + re.escape(L['found']) + r').*$', '', m.group(2), flags=re.S).rstrip()
        new = desc + (' ' + escape(text) if text else '')
        if new != m.group(2):
            xml = xml[:m.start(2)] + new + xml[m.end(2):]
            changed += 1

    pages = []
    pedia_dir = P(*L['pedia'].split('/'))
    for f in sorted(glob.glob(os.path.join(pedia_dir, '*.txt'))):
        if os.path.basename(f).upper().startswith('GLOSSARY'):
            continue
        pages.append(parse_page(read(f)))
    mp = parse_page(minerals_page(occ, profiles, species_items, names, L))
    pages.insert(1, mp)
    page_keys = {k for k, _, _ in pages}
    problems = []
    for k, t, b in pages:
        problems += validate(b, k, set(names) | VANILLA_THINGS, page_keys)
    if code != 'en':
        en_keys = [parse_page(read(f))[0] for f in sorted(glob.glob(P('Pedia', '*.txt')))]
        missing = [k for k in en_keys if k not in page_keys]
        if missing:
            problems.append(f'missing translated pages: {missing}')
    block = ['\t<!-- REGOLITH-PEDIA-BEGIN: generated by Tools/make_pedia.py; edit Pedia/**/*.txt, not this block -->', '\t<HelpPage>']
    for k, t, b in pages:
        block += ['\t\t<StationpediaPage>', f'\t\t\t<Key>{k}</Key>', '\t\t\t<DisplayFilter>Guides</DisplayFilter>',
                  f'\t\t\t<Title>{escape(t)}</Title>', '\t\t\t<Text>' + escape(b) + '\n\t\t\t</Text>', '\t\t</StationpediaPage>']
    block += ['\t</HelpPage>', '\t<!-- REGOLITH-PEDIA-END -->']
    block_text = '\n'.join(block)
    if '\r\n' in xml:
        block_text = block_text.replace('\r\n', '\n').replace('\n', '\r\n')
    if 'REGOLITH-PEDIA-BEGIN' in xml:
        xml = re.sub(r'\t<!-- REGOLITH-PEDIA-BEGIN.*?REGOLITH-PEDIA-END -->', lambda m: block_text, xml, flags=re.S)
    else:
        xml = xml.replace('</Language>', block_text + '\n</Language>')
    with open(xml_path, 'w', encoding='utf-8', newline='') as f:
        f.write(xml)
    print(f'[{code}] descriptions changed: {changed}; pages: {len(pages)}; problems: {len(problems)}')
    for p in problems:
        print('   ', p)
    return len(problems)


def main():
    assoc = json.load(open(P('Data', 'Chemistry', 'associations.json'), encoding='utf-8'))
    profiles = {}
    for f in glob.glob(P('Data', 'Profiles', '*.json')):
        d = json.load(open(f, encoding='utf-8'))
        profiles[d['world']] = d
    species_items = load_species_items()
    occ = occurrences(profiles, assoc, species_items)
    missing = [i for sp, i in species_items.items() if i.startswith('ItemRegolith') and not found_on(sp, occ, profiles, assoc, LANGS['en'])]
    if missing:
        print('Minerals with an item but found on no world profile:', ', '.join(sorted(m.replace('ItemRegolith', '') for m in missing)))
    langs = sys.argv[1:] or list(LANGS)
    return 1 if sum(build_language(c, profiles, assoc, species_items, occ) for c in langs) else 0


if __name__ == '__main__':
    sys.exit(main())
