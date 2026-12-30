#!/usr/bin/env python3
"""
Writes Data/Recipes/pedia.json: every process in the mod as "machine: these -> those", and for each world the shortest route from the ground to each
thing. Patches/PediaRecipes.cs turns it into the "How to get it", "What you can do with it" and "Route from the ground" sections of item, gas and
liquid pages. Run it after any change to a recipe table or a world profile:

    python Tools/make_recipes.py                      writes the file
    python Tools/make_recipes.py --show Mars2 ID...   also prints those things' sections in English (prefab name or fluid key)

Read from: Data/Recipes/kiln.json and precast.json, Data/Chemistry/precipitates.json, Data/Profiles, and the tables in Patches/LeachTankPatches.cs,
CrystalliserPatches.cs, ElectrolyzerPatches.cs and NutrientDoserPatches.cs. The crusher, trommel, magnetic separator and filter/dryer steps are
written out below, from their patches.
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import make_pedia as MP

ROOT = MP.ROOT
P = MP.P
read = MP.read
load = lambda *a: json.loads(open(P(*a), encoding='utf-8-sig').read())

# ---------------------------------------------------------------- names
CONSTS = dict(re.findall(r'\b(\w+Name)\s*=\s*"(\w+)"', read(P('Content', 'ContentRegistry.cs'))))


def const(token):
    token = token.strip()
    if token.startswith('"'):
        return token.strip('"')
    return CONSTS[token.split('.')[-1]]


VANILLA_FLUIDS = {'Steam': 'Water', 'Water': 'Water', 'LiquidHydrazine': 'Hydrazine', 'LiquidHydrochloricAcid': 'HydrochloricAcid',
                  'HydrochloricAcid': 'HydrochloricAcid', 'Oxygen': 'Oxygen', 'Nitrogen': 'Nitrogen', 'Hydrogen': 'Hydrogen', 'Methane': 'Methane',
                  'CarbonDioxide': 'CarbonDioxide', 'Ozone': 'Ozone', 'NitrousOxide': 'NitrousOxide', 'PollutedWater': 'PollutedWater'}


def fluid(key):
    """One id for a substance whatever its state: the gas and the liquid it condenses to are the same thing to a player. Mirrored in PediaRecipes.cs."""
    if key in VANILLA_FLUIDS:
        return VANILLA_FLUIDS[key]
    pack, name = key.split(':', 1)
    if name.startswith('liquid_'):
        name = name[len('liquid_'):]
    if name.endswith('_vapour') and name.startswith('sulphur'):
        name = 'sulphur'
    return pack + ':' + name


# ---------------------------------------------------------------- processes
PROCESSES = []


def add(machine, inputs, outputs, worlds=None, weight=1.0, route=True, **more):
    def clean(things):
        out = []
        for t in things:
            if t not in out:
                out.append(t)
        return out
    p = {'m': machine, 'i': clean(inputs), 'o': clean(outputs)}
    if worlds is not None:
        p['w'] = sorted(worlds)
    p.update({k: v for k, v in more.items() if v})
    p['_weight'] = weight
    p['_route'] = route
    PROCESSES.append(p)
    return p


GROUP_MACHINE = {'': 'kiln', 'kiln': 'kiln', 'absorber': 'StructureRegolithGasAbsorber', 'membrane': 'StructureRegolithMembraneCell', 'corona': 'StructureRegolithCoronaGenerator', 'catalytic': 'StructureRegolithClausConverter',
                 'precipitation': 'StructureRegolithPrecipitationTank', 'electrolyser': 'StructureRegolithElectrolyser',
                 'chlorinator': 'StructureRegolithChlorinator', 'kroll': 'StructureRegolithKrollReactor', 'acid': 'StructureRegolithAcidPlant'}


def kiln_recipes():
    for r in load('Data', 'Recipes', 'kiln.json'):
        inputs = ([r['input']] if r.get('input') else []) + list(r.get('with', {}))   # a flux is not an input: the recipe runs without it, slower (x and fr below)
        if r.get('fuel'):
            inputs.append('ItemCoalOre')
        inputs += [fluid(k) for k in r.get('gasIn', {})]
        outputs = list(r.get('solidOut', {})) + [fluid(k) for k in r.get('gasOut', {})]
        if not inputs or not outputs:
            continue
        for group in r.get('group', '').split(','):
            machine = GROUP_MACHINE[group.strip()]
            if machine == 'StructureRegolithClausConverter' and r.get('minRating', 0) >= 15000:
                machine = 'StructureRegolithHighPressureConverter'
            add(machine, inputs, outputs, _id=r['id'], t0=r.get('minKelvin'), t1=r.get('maxKelvin'), p0=r.get('minKPa'), p1=r.get('maxKPa'), c=list(r.get('catalyst', {})),
                x=list(r.get('flux', {})), fr=round(r.get('fluxRate', 0.4) * 100) if r.get('flux') else None)


def table(source, start, end):
    a = source.index(start)
    return source[a:source.index(end, a + len(start))]


def leach_tank():
    src = read(P('Patches', 'LeachTankPatches.cs'))
    tank = 'StructureRegolithLeachTank'
    salts = table(src, 'Salts = Build(', 'public class Hydration')
    for item, brine in re.findall(r'new Salt \{ Item = ([\w."]+), Brine = "([^"]+)"', salts):
        add(tank, [const(item), 'Water'], [fluid(brine)])
    for item, product in re.findall(r'new Hydration \{ Item = ([\w."]+), Product = ([\w."]+)', table(src, 'Hydrations = BuildHydrations(', 'SetRewets')):
        add(tank, [const(item), 'Water'], [const(product)])
    leaches = table(src, 'Leaches = BuildLeaches(', 'Dictionary<int, Leach> BuildLeaches(')
    leaches = leaches.split('public static void AddPoppy')[0]   # the hidden Strange Cake chain's leach is never written into the pedia data
    leaches = re.sub(r'(?m)^\s*//.*$', '', leaches)
    for chunk in leaches.split('new Leach {')[1:]:
        field = lambda n: (re.search(r'\b' + n + r'\s*=\s*([\w."\-:]+)', chunk) or [None, None])[1]
        inputs = [const(field('Item'))]
        if field('With'):
            inputs.append(const(field('With')))
        acid = field('AcidKey')
        if acid:
            inputs.append(fluid(const(acid)))
        elif float((field('HClPerItem') or '0').rstrip('f')) > 0:
            inputs.append('HydrochloricAcid')
        inputs.append('Water')
        outputs = [fluid(b) for b in re.findall(r'\("([^"]+)",\s*[\d.]+f,', chunk)]
        outputs.append(const(field('Residue')) if field('Residue') else CONSTS['TailingsName'])
        if field('Residue2'):
            outputs.append(const(field('Residue2')))
        add(tank, inputs, outputs)


def crystalliser():
    src = table(read(P('Patches', 'CrystalliserPatches.cs')), 'Brine[] Brines =', 'public static readonly Brine MixBrine')
    for chunk in src.split('new Brine {')[1:]:
        key = re.search(r'Key = "([^"]+)"', chunk)[1]
        salt = const(re.search(r'Salt = ([\w."]+)', chunk)[1])
        gas = re.search(r'\bGas = "([^"]+)"', chunk)
        inputs = [fluid(key)]
        if 'Mix = ' in chunk:   # the lithium carbonate wash liquor crystallises only with the two sodium liquors it carries
            inputs += ['regolith:sodium_sulphate_solution', 'regolith:sodium_carbonate_solution']
        add('StructureRegolithCrystalliser', inputs, [salt, 'Water'] + ([fluid(gas[1])] if gas else []))
        if 'OtherMix = ' in chunk:   # the same liquid washed out of the chloride route carries salt brine instead of sodium sulphate
            add('StructureRegolithCrystalliser', [fluid(key), 'regolith:sodium_chloride_solution', 'regolith:sodium_carbonate_solution'], ['ItemRegolithWetChlorideLithiumCarbonate', 'Water'])


def neutralisation():
    """Reactions where fluids meet in a pipe, tank or room (Patches/NeutralisationPatches.cs): acids with bases, gases into liquids, gas pairs."""
    data = load('Data', 'Recipes', 'neutralisation.json')
    species = data['species']

    def key(name):
        forms = species[name]['forms']
        want_gas = name.endswith('g')
        return next((f['key'] for f in forms if f['gas'] == want_gas), forms[0]['key'])

    for r in data['reactions']:
        inputs = [fluid(key(k)) for k in r['in']] + [fluid(key(k)) for k in r.get('when', [])] + (['Water'] if r.get('wet') else [])
        outputs = [fluid(key(k)) for k in r['out']] + [fluid(k) for k in r['gas']] + list(r.get('solid', {}))
        add('mix', inputs, outputs, weight=1.5, t0=r.get('min'), t1=r.get('max'))
    add('mix', ['PollutedWater', 'halogens:chlorine'], ['Water'], weight=1.5, t0=275, t1=365)


def electrolyzer():
    src = read(P('Patches', 'ElectrolyzerPatches.cs'))
    names = dict(re.findall(r'(\w+) = "([^"]+)"', table(src, 'private const string Brine', ';')))
    value = lambda t: names[t.strip()] if t.strip() in names else t.strip().strip('"')
    for chunk in src.split('new Cell {')[1:]:
        chunk = chunk.split('\n        };')[0]
        chunk = ' '.join(l for l in chunk.split('\n') if not l.strip().startswith('//'))
        inputs = [fluid(value(m)) for m in re.findall(r'\(([\w"]+),\s*[\d.]+f\)', chunk.split('Product =')[0])]
        product = fluid(value(re.search(r'Product = ([\w"]+)', chunk)[1]))
        second = re.search(r'SecondProduct = ([\w"]+)', chunk)
        low, high = re.search(r'MinKelvin = (\w+)', chunk), re.search(r'MaxKelvin = (\w+)', chunk)
        outs = [product] + ([fluid(value(second[1]))] if second else []) + ['Hydrogen'] + (['Oxygen'] if 'Oxygen =' in chunk else [])
        add('StructureElectrolyzer', inputs, outs, t0=313 if low else None, t1=313 if high else None)
    add('StructureElectrolyzer', ['Water'], ['Hydrogen', 'Oxygen'])   # the game's own


def precipitates():
    for e in load('Data', 'Chemistry', 'precipitates.json'):
        product = e['product']
        short = product[len('ItemRegolith'):] if product.startswith('ItemRegolith') else product
        name = e.get('name') or short
        wet, cake, crude = 'ItemRegolithWet' + name, 'ItemRegolith' + short + 'FilterCake', 'ItemRegolithCrude' + name
        has_crude = any(x.get('saltItem') and x['saltItem'] != product and x.get('saltItemPerMol', 0) > 0 for x in e.get('entrained', []))
        dryer = 'StructureRegolithPaddleDryer'
        if e.get('dryOnly'):
            add(dryer, [wet], [product, 'Water'])
            continue
        add('StructureRegolithBeltFilter', [wet, 'Water'], [cake], t0=e['wash']['minKelvin'])
        add(dryer, [cake], [product, 'Water'])
        add(dryer, [wet], [crude if has_crude else product, 'Water'])
        if has_crude:
            add('StructureRegolithLeachTank', [crude, 'Water'], [wet])


def precast():
    seen = set()
    for r in load('Data', 'Recipes', 'precast.json'):
        for v in r['variants']:
            inputs = []
            for k in v['ingredients']:
                inputs.append('regolith:sulphur' if k == '@sulphur' else k)
            if v.get('water'):
                inputs.append('Water')
            routes = [(v.get('kit'), [])]
            if v.get('altKit'):
                routes.append((v['altKit'], list(v.get('altAccelerator', {}))))
            for a in v.get('accelerators', []):      # the accelerator list: one that makes a different piece is a route of its own
                if a.get('kit'):
                    routes.append((a['kit'], list(a.get('items', {}))))
            for kit, extra in routes:
                if not kit:
                    continue
                full = inputs + extra
                if (kit, tuple(full)) not in seen:
                    seen.add((kit, tuple(full)))
                    add('StructureRegolithPrecastPlant', full, [kit])


def doser():
    src = read(P('Patches', 'NutrientDoserPatches.cs'))
    for item, solution in re.findall(r'new Salt \{ Item = ([\w."]+), Solution = "([^"]+)"', src):
        add('StructureRegolithNutrientDoser', [const(item), 'Water'], [fluid(solution)])


def rock_and_soil(profiles, assoc, species_items):
    crusher, trommel = 'StructureRegolithRockCrusher', 'StructureRegolithTrommel'
    stone, soil = 'ItemRegolithStone', 'ItemDirtCanister'
    plain = [CONSTS['GravelName'], CONSTS['SandName'], CONSTS['TailingsName']]
    add(crusher, [stone], plain)
    add(trommel, [soil], plain)
    found = MP.occurrences(profiles, assoc, species_items)
    by_item = {}
    for world, entries in found.items():
        for species, entry in entries.items():
            item = species_items.get(species)
            if not item:
                continue
            for where, machine, source in (('rock', crusher, stone), ('soil', trommel, soil)):
                if entry.get(where):
                    by_item.setdefault((item, machine, source), {})[world] = entry[where]
    for (item, machine, source), worlds in sorted(by_item.items()):
        # a scarce mineral costs more, so a route leans on what the ground really holds
        richest = max(worlds.values())
        add(machine, [source], [item], worlds=list(worlds), weight=2.0 if richest < 0.001 else 1.2 if richest < 0.005 else 1.0)
    add(crusher, [CONSTS['SandName']], ['ItemRegolithPozzolan'])
    add(crusher, ['ItemSiliconOre'], [CONSTS['SandName']])
    add(crusher, [CONSTS['ClinkerName'], CONSTS['GypsumName']], [CONSTS['PortlandCementName']])
    sep = 'StructureRegolithMagneticSeparator'
    add(sep, [CONSTS['TailingsName']], [CONSTS['IlmeniteName'], 'ItemIronOre'])
    add(sep, [CONSTS['SandName']], [CONSTS['IlmeniteName']])
    add(sep, [CONSTS['GravelName']], [CONSTS['IlmeniteName']])


# The game's own smelting, for the metals our recipes take as ingots.
VANILLA_ORES = ['ItemCoalOre', 'ItemIronOre', 'ItemSiliconOre', 'ItemCopperOre', 'ItemSilverOre', 'ItemGoldOre', 'ItemLeadOre', 'ItemNickelOre', 'ItemCobaltOre', 'ItemUraniumOre']


def vanilla():
    for metal in ('Iron', 'Copper', 'Silver', 'Gold', 'Lead', 'Nickel', 'Silicon'):
        add('StructureArcFurnace', ['Item%sOre' % metal], ['Item%sIngot' % metal])


def by_hand_and_by_code():
    """Steps written into a machine's or an item's own code rather than a table. 'melt', 'wet' and 'burn' are not machines."""
    # the Kroll Retort vacuum bakes and casts titanium sponge (AcidBoilerPatches.cs)
    add('StructureRegolithKrollReactor', [CONSTS['TitaniumSpongeName']], [CONSTS['TitaniumIngotName']])
    # the Autolathe's extra metals (AutolatheExtras.cs)
    src = table(read(P('Patches', 'AutolatheExtras.cs')), 'Needs =', 'TakenHashes')
    for product, needs in re.findall(r'\{ ContentRegistry\.(\w+), new Dictionary<string, float> \{ (.*?) \} \},', src):
        add('StructureAutolathe', [CONSTS[n] for n in re.findall(r'ContentRegistry\.(\w+)', needs)], [CONSTS[product]])
    add('melt', ['ItemRegolithNativeSulphur'], ['regolith:sulphur'])
    add('melt', [CONSTS['CalciumNitrateName']], ['regolith:calcium_nitrate'], t0=316)
    add('melt', [CONSTS['CalciumChlorideName']], ['regolith:calcium_chloride_hydrate'], t0=303)
    add('melt', ['regolith:calcium_chloride_hydrate'], [CONSTS['CalciumChlorideAnhydrousName'], 'Water'], t0=473)
    add('wet', [CONSTS['SodiumName'], 'Water'], ['regolith:sodium_hydroxide_solution', 'Hydrogen'])
    add('StructureCentrifuge', ['ItemDirtyOre'], ['ItemIronOre', 'ItemNickelOre'])


def build():
    PROCESSES.clear()
    profiles = {}
    for name in MP.WORLD_ORDER:
        profiles[name] = load('Data', 'Profiles', name + '.json')
    assoc = load('Data', 'Chemistry', 'associations.json')
    species_items = MP.load_species_items()
    species_items.setdefault('ironNickel', 'ItemDirtyOre')   # named by its own constant in Minerals.cs
    kiln_recipes()
    leach_tank()
    crystalliser()
    neutralisation()
    electrolyzer()
    precipitates()
    precast()
    doser()
    rock_and_soil(profiles, assoc, species_items)
    vanilla()
    by_hand_and_by_code()
    return profiles


# ---------------------------------------------------------------- the things people set out to make
ENDS = {
    'Metals': ['ItemIronIngot', 'ItemCopperIngot', 'ItemNickelIngot', 'ItemLeadIngot', 'ItemSilverIngot', 'ItemGoldIngot', 'ItemSiliconIngot',
               'ItemRegolithAluminiumIngot', 'ItemRegolithMagnesiumIngot', 'ItemRegolithTitaniumIngot'],
    'Building': ['ItemKitRegolithConcreteSlab', 'ItemKitRegolithConcreteSlabFastSet', 'ItemKitRegolithMarscreteSlab', 'ItemKitRegolithPlasterCladding',
                 'ItemRegolithPortlandCement', 'ItemGlassSheets', 'ItemKitRegolithAluminiumHullWall', 'ItemKitRegolithTitaniumHullWall'],
    'Feeding plants': ['ItemRegolithNiter', 'ItemRegolithCalciumNitrate', 'ItemRegolithAmmoniumNitrate', 'ItemRegolithMonoammoniumPhosphate',
                       'ItemRegolithDiammoniumPhosphate', 'ItemRegolithPotassiumSulphate', 'ItemRegolithSylvite', 'ItemRegolithMagnesiumSulphate'],
    'Chemicals and fuels': ['regolith:sulphuric_acid', 'regolith:nitric_acid', 'regolith:ammonia', 'Hydrazine', 'ItemRegolithSodiumHydroxide',
                            'ItemRegolithLithiumCarbonate', 'ItemRegolithLithiumHydroxide'],
}


# ---------------------------------------------------------------- the sensible way
# A route follows how the thing is really made, and only then counts steps.
# For each substance below, the ways in order of preference; a world that cannot do the first takes the next. Digging it up always comes first.
# A way is a kiln.json recipe id, or "machine|an input" for the other tables. Anything not listed for a substance is a last resort.
# Substances not listed at all are decided by the step count (both ways to magnesium metal are real, so it has no entry).
PREFER = {
    # sulphur burning is the main source of SO2; without sulphur, roasting sulphide minerals
    'regolith:sulphur': ['melt|ItemRegolithNativeSulphur'],
    'regolith:sulphur_dioxide': ['burn-native-sulphur', 'roast-pyrite', 'roast-pyrrhotite', 'roast-troilite', 'roast-marcasite', 'roast-greigite',
                                 'roast-chalcopyrite', 'roast-bornite', 'roast-pentlandite', 'roast-galena', 'muller-kuhne-anhydrite'],
    # the contact process; electrolysing SO2 (the hybrid sulphur cycle) has never left the pilot plant
    'regolith:sulphuric_acid': ['contact-process-sulphuric-acid', 'oxidise-sulphurous-acid-over-cobalt', 'lead-chamber-sulphuric-acid', 'peroxide-sulphuric-acid', 'StructureElectrolyzer|regolith:sulphur_dioxide'],
    'Hydrogen': ['StructureElectrolyzer|Water', 'steam-reform-methane', 'water-gas-shift', 'crack-methane'],
    'regolith:ammonia': ['release-ammonia-from-hydrate', 'haber-ammonia', 'lime-ammonium-sulphate', 'lime-ammonium-chloride'],
    'regolith:nitric_acid': ['absorb-nitric-oxide', 'niter-with-sulphuric-acid'],
    'regolith:nitric_oxide': ['oxidise-ammonia-to-nitric-oxide'],
    'regolith:nitrogen_dioxide': ['oxidise-nitric-oxide'],
    'ItemRegolithQuicklime': ['calcine-limestone', 'calcine-dolomite', 'muller-kuhne-anhydrite'],
    'ItemRegolithMagnesia': ['calcine-magnesite', 'calcine-dolomite', 'roast-bischofite', 'calcine-magnesium-sulphate'],
    'ItemRegolithAlumina': ['calcine-aluminium-hydroxide', 'StructureRegolithLeachTank|ItemRegolithRoastedAlunite', 'roast-aluminium-chloride', 'roast-aluminium-sulphate'],
    'ItemRegolithPotassiumSulphate': ['mannheim-sylvite', 'roast-jarosite', 'niter-with-sulphuric-acid'],
    # soda ash by Solvay, as the world makes it (Leblanc black ash before that); sodium peroxide is a spacecraft scrubber, not a source
    'ItemRegolithSodiumCarbonate': ['calcine-sodium-bicarbonate', 'dry-soda-monohydrate'],
    'ItemRegolithWetSodiumBicarbonate': ['solvay-sodium-bicarbonate'],
    'ItemRegolithWetLithiumCarbonate': ['precipitate-lithium-carbonate'],
    'ItemRegolithWetChlorideLithiumCarbonate': ['precipitate-lithium-carbonate-from-chloride'],
    # fluorspar and sulphuric acid is where industry gets HF; the apatite leach only catches it as a by-product
    'halogens:hydrogen_fluoride': ['fluorite-to-hydrogen-fluoride'],
    # a titanium works gets its chlorine back from the magnesium cells (the Kroll loop)
    'halogens:chlorine': ['electrolyse-magnesium-chloride', 'electrolyse-sodium-chloride', 'deacon-chlorine'],
    'regolith:sodium_carbonate_solution': ['StructureRegolithLeachTank|ItemRegolithBlackAsh', 'carbonate-sodium-aluminate', 'scrub-carbon-dioxide-with-caustic'],
}
DIGGERS = ('StructureRegolithRockCrusher', 'StructureRegolithTrommel')


def matches(p, way):
    if '|' in way:
        machine, needs = way.split('|')
        return p['m'] == machine and needs in p['i']
    return p.get('_id') == way


def digging(p):
    return p['m'] in DIGGERS and set(p['i']) <= {'ItemRegolithStone', 'ItemDirtCanister'}


def gives(p):
    """What a route may take from a step. The 'tailings' left by a reaction or a leach is slag and silica with nothing magnetic in it, so only
    the crusher's and trommel's tailings count as something to work on."""
    return p['o'] if p['m'] in DIGGERS else [o for o in p['o'] if o != 'ItemRegolithTailings']


def penalty(p, out, ways):
    """0 for the best way this world can do, 100 more for each step down the list."""
    if not ways or digging(p):
        return 0.0
    for rank, way in enumerate(ways):
        if matches(p, way):
            return 100.0 * rank
    return 100.0 * (len(ways) + 1)


# ---------------------------------------------------------------- routes
BASICS = ['Water', 'Oxygen', 'Nitrogen', 'CarbonDioxide', 'Methane']   # the air and the game's own ices
ICES = {'sulphurDioxideIce': 'regolith:sulphur_dioxide', 'hydrogenPeroxideIce': 'regolith:hydrogen_peroxide', 'sulphuricAcidIce': 'regolith:sulphuric_acid'}


def world_raws(world, profile):
    raws = set(BASICS) | set(VANILLA_ORES) | {'ItemRegolithStone', 'ItemDirtCanister'}
    blob = json.dumps(profile)
    for key, gas in ICES.items():
        if key in blob:
            raws.add(gas)
    for gas in (profile.get('traceGases') or {}):
        raws.add(fluid(gas))
    if world in MP.vein_worlds({world: profile}):
        raws.add('regolith:sulphur')
        raws.add('ItemRegolithNativeSulphur')
    return raws


def routes(world, profile):
    """For every material reachable on this world, the processes that make it the sensible way (see PREFER) with the least total weight, from the raws."""
    raws = world_raws(world, profile)
    usable = [i for i, p in enumerate(PROCESSES) if p['_route'] and (p.get('w') is None or world in p['w'])]
    # what can be reached at all, so that a preference this world cannot follow costs the next one nothing
    reach, grew = set(raws), True
    while grew:
        grew = False
        for i in usable:
            p = PROCESSES[i]
            if all(n in reach for n in p['i'] + p.get('c', [])) and not set(gives(p)) <= reach:
                reach.update(gives(p))
                grew = True
    here = {thing: [w for w in ways if any(matches(PROCESSES[i], w) and thing in PROCESSES[i]['o'] and all(n in reach for n in PROCESSES[i]['i'] + PROCESSES[i].get('c', [])) for i in usable)]
            for thing, ways in PREFER.items()}

    best = {r: (0.0, {}) for r in raws}      # cost, and the cost of each process used
    changed = True
    while changed:
        changed = False
        for i in usable:
            p = PROCESSES[i]
            needs = p['i'] + p.get('c', [])
            if any(n not in best for n in needs):
                continue
            before = {}
            for n in needs:
                for step, c in best[n][1].items():
                    before[step] = min(c, before.get(step, c))
            for out in gives(p):
                if out in raws:
                    continue
                steps = dict(before)
                steps[i] = p['_weight'] + penalty(p, out, here.get(out))
                cost = sum(steps.values())
                if out not in best or cost < best[out][0] - 1e-9:
                    best[out] = (cost, steps)
                    changed = True
    return raws, {thing: (cost, pruned(thing, steps, raws, here) if steps else steps) for thing, (cost, steps) in best.items()}


def works(thing, steps, raws):
    have, left = set(raws), set(steps)
    while True:
        ready = [i for i in left if all(n in have for n in PROCESSES[i]['i'] + PROCESSES[i].get('c', []))]
        if not ready:
            return not left and thing in have
        for i in ready:
            have.update(gives(PROCESSES[i]))
            left.discard(i)


def pruned(thing, steps, raws, here):
    """Drop what the rest of the route already covers: the Kroll cells give the magnesium as well as the chlorine, so no second way to magnesium.
    The least preferred steps are tried first, so a by-product of a poor way never pushes out the proper one."""
    def worth(i):
        p = PROCESSES[i]
        ranks = [penalty(p, o, here[o]) for o in p['o'] if here.get(o)]
        return (0 if ranks and min(ranks) == 0 else 1 if not ranks else 2, ranks and min(ranks) or 0.0, i)

    keep = dict(steps)
    dropped = True
    while dropped:
        dropped = False
        for i in sorted(keep, key=worth, reverse=True):
            rest = [j for j in keep if j != i]
            if rest and works(thing, rest, raws):
                del keep[i]
                dropped = True
                break
    return keep


def ordered(steps, raws):
    """The route's processes, each after everything it needs."""
    have, left, out = set(raws), sorted(steps), []
    while left:
        ready = [s for s in left if all(n in have for n in PROCESSES[s]['i'] + PROCESSES[s].get('c', []))]
        if not ready:
            ready = left[:1]
        s = ready[0]
        out.append(s)
        have.update(gives(PROCESSES[s]))
        left.remove(s)
    return out


def generate():
    profiles = build()
    stale = [(m, w) for m, ways in PREFER.items() for w in ways if not any(m in p['o'] and matches(p, w) for p in PROCESSES)]
    if stale:
        sys.exit('PREFER names ways that no longer exist: %s' % stale)
    data = {'processes': [], 'worlds': {}, 'ends': [e for group in ENDS.values() for e in group]}
    known = {x for p in PROCESSES for x in p['i'] + p['o']}
    unknown = [e for e in data['ends'] if e not in known]
    if unknown:
        sys.exit('end products no process mentions: %s' % unknown)
    for world, profile in profiles.items():
        raws, best = routes(world, profile)
        paths = {thing: ordered(steps, raws) for thing, (_, steps) in best.items() if len(steps) >= 2}
        outputs = {o for p in PROCESSES for o in p['o']}
        data['worlds'][world] = {'raws': sorted(raws), 'routes': dict(sorted(paths.items())), 'none': sorted(outputs - set(best))}
    data['processes'] = [{k: v for k, v in p.items() if not k.startswith('_')} for p in PROCESSES]
    return data


PLAIN = {'ItemRegolithStone', 'ItemDirtCanister'}


def minerals(data, world):
    """What each thing the ground gives on this world is for: the end products it is on the way to, else what it turns into. Mirrored in PediaRecipes.cs."""
    here = data['worlds'][world]
    live = [p for p in data['processes'] if p.get('w') is None or world in p['w']]
    dug = []
    for p in live:
        if set(p['i']) <= PLAIN:
            dug += [o for o in p['o'] if o not in dug]
    out = []
    for m in dug:
        leads = []
        for end in data['ends']:
            if end == m or end in here['none']:
                continue
            path = [data['processes'][i] for i in here['routes'].get(end, [])] or [p for p in live if end in p['o']]
            if any(m in p['i'] or m in p.get('c', []) or m in p.get('x', []) for p in path):
                leads.append(end)
        turns = []
        for p in live:
            if m in p['i'] or m in p.get('c', []) or m in p.get('x', []):
                turns += [o for o in p['o'] if o not in turns and o != m]
        out.append((m, leads, turns))
    return out


# ---------------------------------------------------------------- english preview (also used for the Steam guide)
def english_names():
    names = {}
    vanilla = r'D:\SteamLibrary\steamapps\common\Stationeers\rocketstation_Data\StreamingAssets\Language\english.xml'
    for path in (vanilla, P('GameData', 'Language', 'english.xml')):
        if os.path.isfile(path):
            names.update(MP.load_names(read(path)))
    gases = load('Data', 'GasCore', 'localization', 'EN.json')['gases']
    for key, value in gases.items():
        names.setdefault(fluid(key), value['name'].replace('Liquid ', '').replace(' Vapour', '') if not key.endswith('_solution') else value['name'])
    names.update({'Water': 'Water', 'Oxygen': 'Oxygen', 'Nitrogen': 'Nitrogen', 'CarbonDioxide': 'Carbon Dioxide', 'Methane': 'Methane', 'Hydrogen': 'Hydrogen',
                  'HydrochloricAcid': 'Hydrochloric Acid', 'Hydrazine': 'Hydrazine', 'NitrousOxide': 'Nitrous Oxide', 'PollutedWater': 'Polluted Water',
                  'kiln': 'Kiln', 'melt': 'Warmed', 'wet': 'Touching water', 'StructureArcFurnace': 'Arc Furnace', 'halogens:chlorine': 'Chlorine', 'halogens:hydrogen_fluoride': 'Hydrogen Fluoride', 'halogens:iodine': 'Iodine',
                  'halogens:bromine': 'Bromine', 'coal-gas:carbon_monoxide': 'Carbon Monoxide'})
    return names


def line(p, name):
    when = []
    t0, t1 = p.get('t0'), p.get('t1')
    if t0 and t1:
        when.append('%g-%g K' % (t0, t1) if t0 != t1 else ('below %g K' % t1))
    elif t0:
        when.append('%g K or more' % t0)
    elif t1:
        when.append('below %g K' % t1)
    if p.get('p0'):
        when.append('%g-%g kPa' % (p['p0'], p.get('p1', 0)))
    elif p.get('p1'):
        when.append('under %g kPa' % p['p1'])
    if p.get('c'):
        when.append('catalyst ' + ', '.join(name(c) for c in p['c']))
    if p.get('x'):
        when.append('without %s: %g %% speed' % (', '.join(name(x) for x in p['x']), p['fr']))
    return '%s%s: %s -> %s' % (name(p['m']), ' (%s)' % '; '.join(when) if when else '', ' + '.join(name(x) for x in p['i']), ' + '.join(name(x) for x in p['o']))


def show(data, world, things):
    names = english_names()
    name = lambda x: names.get(x, x)
    here = data['worlds'][world]
    for t in things:
        print('=== %s (%s)' % (name(t), world))
        gets = [p for p in data['processes'] if t in p['o'] and (p.get('w') is None or world in p['w'])]
        uses = [p for p in data['processes'] if (t in p['i'] or t in p.get('c', []) or t in p.get('x', [])) and (p.get('w') is None or world in p['w'])]
        print(' How to get it:')
        for p in gets:
            print('  - ' + line(p, name))
        print(' What you can do with it:')
        for p in uses[:25]:
            print('  - ' + line(p, name))
        if len(uses) > 25:
            print('  ... and %d more' % (len(uses) - 25))
        path = here['routes'].get(t)
        if t in here['none']:
            print(' Route from the ground: none on this world.')
        if path:
            steps = [data['processes'][i] for i in path]
            made = {o for p in steps for o in p['o']}
            start = []
            for p in steps:
                for x in p['i'] + p.get('c', []):
                    if x in here['raws'] and x not in start:
                        start.append(x)
            print(' Suggested route from the ground. Start with: ' + ', '.join(name(x) for x in start))
            for n, p in enumerate(steps, 1):
                print('  %d. %s' % (n, line(p, name)))


def main():
    data = generate()
    with open(P('Data', 'Recipes', 'pedia.json'), 'w', encoding='utf-8', newline='\n') as f:
        json.dump(data, f, separators=(',', ':'), sort_keys=True)
    print('Data/Recipes/pedia.json: %d processes, routes per world: %s' % (len(data['processes']), ', '.join('%s %d' % (w, len(v['routes'])) for w, v in data['worlds'].items())))
    if '--show' in sys.argv:
        i = sys.argv.index('--show')
        show(data, sys.argv[i + 1], sys.argv[i + 2:])


if __name__ == '__main__':
    main()
