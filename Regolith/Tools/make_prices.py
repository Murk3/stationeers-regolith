# -*- coding: utf-8 -*-
"""
Trader prices for everything that is made, worked out from the recipes. Writes Tools/prices.json, which Tools/make_trade.py applies.

The rule: raw materials keep the price written in make_trade.py. A made thing is priced so that buying a step's inputs from traders and selling
what comes out earns that step's margin: 15 % for a simple step (mill, dissolve, dry, filter, crystallise, melt, print, cast), 25 % for a process
step (kiln, leach tank, precipitation tank, absorber, catalytic converter), 40 % for a heavy one (electrolysers, Kroll reactor, chlorinator, acid
plant, corona generator, high-pressure converter). Where several steps make the same thing the cheapest sets the price, so no step earns more than
its margin and the dearer routes earn less or lose. Margins compound along a chain.

One exception: a cast kit that Portland cement and cheaper mixes both make is priced so that casting it from bought Portland cement breaks even. Priced
off its cheapest mix, Portland lost up to 30 %. The price is halfway on purpose: the lime-pozzolan mix earns well over a simple step's margin from it.

Not counted: power, time, catalyst wear. Water is free and a vented vanilla gas earns nothing.

    python Tools/make_prices.py            work out the prices and write Tools/prices.json
    python Tools/make_prices.py --check    report every step's margin at the prices now in trade.json and the GasCore definitions
"""
import glob, json, os, re, sys, xml.etree.ElementTree as ET

R = os.path.dirname(os.path.dirname(os.path.abspath(__file__))).replace('\\', '/') + '/'
SIMPLE, PROCESS, HEAVY = 0.15, 0.25, 0.40
SPREAD = 0.8   # a trader pays this share of what they charge
KILN_MARGIN = {'electrolyser': HEAVY, 'membrane': HEAVY, 'kroll': HEAVY, 'chlorinator': HEAVY, 'acid': HEAVY, 'corona': HEAVY}


# What a player can turn into something else for nothing but water, heat or cold is one thing as far as prices go: otherwise they buy the cheap form
# and sell the dear one. A gas and its liquid; hydrogen iodide and the acid it makes in water.
SAME = {'regolith:liquid_' + x: 'regolith:' + x for x in ('hydrogen_sulphide', 'ammonia', 'hydrogen_peroxide', 'nitric_acid', 'nitric_oxide',
        'nitrogen_dioxide', 'sulphur_dioxide', 'sulphuric_acid', 'titanium_tetrachloride')}
SAME['regolith:sulphur_vapour'] = 'regolith:liquid_sulphur'
SAME['regolith:hydroiodic_acid'] = 'regolith:hydroiodic_acid_solution'
# Water turns these back into phosphoric acid: moles of it from one mole of each.
TIMES = {'regolith:liquid_pyrophosphoric_acid': 2.0, 'regolith:liquid_metaphosphoric_acid': 1.0}
PHOSPHORIC = 'regolith:liquid_phosphoric_acid'


def read(path):
    return open(path, encoding='utf-8', newline='').read()


def load(path):
    return json.loads(open(path, encoding='utf-8-sig').read())


CONSTS = dict(re.findall(r'\b(\w+Name)\s*=\s*"(\w+)"', read(R + 'Content/ContentRegistry.cs')))


def const(token):
    token = token.strip()
    return token.strip('"') if token.startswith('"') else CONSTS[token.split('.')[-1]]


# ---------------------------------------------------------------- prices that come from outside the recipes
WATER = {'Water', 'Steam'}
VANILLA_GAS = {'Oxygen': 0.15, 'Hydrogen': 0.15, 'Nitrogen': 0.10, 'Methane': 0.15, 'CarbonDioxide': 0.05, 'HydrochloricAcid': 0.20, 'LiquidHydrochloricAcid': 0.20}
VANILLA_ITEMS = {'ItemGoldIngot': 2.5, 'ItemSilverIngot': 1.25}   # the game's traders only buy these (2 and 1)


def vanilla_prices():
    """The game's own trader prices for vanilla items, if the game is where the project file expects it; otherwise the figures below."""
    sell = {'ItemIronOre': 1, 'ItemCoalOre': 1.5, 'ItemCopperOre': 1.5, 'ItemSiliconOre': 1.75, 'ItemLeadOre': 3, 'ItemNickelOre': 4, 'ItemSilverOre': 2,
            'ItemGoldOre': 2.25, 'ItemCobaltOre': 3.75, 'ItemSteelIngot': 1.5, 'ItemSolderIngot': 4, 'ItemElectrumIngot': 3.75, 'ItemInvarIngot': 5,
            'ItemConstantanIngot': 5, 'ItemDirtyOre': 1}
    sell.update(VANILLA_ITEMS)
    return sell


def base_tables():
    """The hand-written prices in make_trade.py: the raw materials, and the starting guess for how value splits between the outputs of one step."""
    src = read(R + 'Tools/make_trade.py')
    env = {'__file__': R + 'Tools/make_trade.py'}
    exec(src[:src.index('# What is made is priced from its recipe')], env)
    items, group = {}, {}
    for title, _, rows in env['G']:
        n = int(title.split('.')[0])
        for p, keys in rows:
            for k in keys.split():
                full = ('ItemKitRegolith' if k[0] == 'K' else 'ItemRegolith') + k[2:]
                items[full], group[full] = float(p), n
    for v, p in [('Iron', 1.25), ('Copper', 1.5), ('Silicon', 1.75), ('Lead', 3), ('Nickel', 4.5), ('Cobalt', 4.5)]:
        items['Item%sIngot' % v], group['Item%sIngot' % v] = p, 0
    t = src[src.index('tiers = ['):]
    tenv = {}
    exec(t[:t.index('\n]') + 2], tenv)
    fluids = {'regolith:' + k: p / 100.0 for p, keys in tenv['tiers'] for k in keys.split()}
    return items, group, fluids


# ---------------------------------------------------------------- every production step, with quantities
def steps():
    out = []

    def one(d):
        same = {}
        for k, q in dict(d).items():
            k = SAME.get(k, k)
            same[k] = same.get(k, 0) + q
        return same

    def add(name, margin, ins, outs):
        ins, outs = one(ins), one(outs)
        for k in set(ins) & set(outs):   # what a step recycles is neither bought nor sold
            both = min(ins[k], outs[k])
            ins[k] -= both
            outs[k] -= both
        if '@sulphur' in ins:            # moles of sulphur: 100 g of native sulphur is 3.119 mol
            ins['ItemRegolithNativeSulphur'] = ins.get('ItemRegolithNativeSulphur', 0) + ins.pop('@sulphur') / 3.119
        out.append({'name': name, 'margin': margin, 'in': {k: q for k, q in ins.items() if q > 1e-9}, 'out': {k: q for k, q in outs.items() if q > 1e-9}})

    def merged(*parts):
        d = {}
        for part in parts:
            for k, q in part.items():
                d[k] = d.get(k, 0) + q
        return d

    for r in load(R + 'Data/Recipes/kiln.json'):
        ins = merged({r['input']: 1.0} if r.get('input') else {}, r.get('with', {}), r.get('flux', {}), r.get('gasIn', {}),
                     {'ItemCoalOre': r['fuel']} if r.get('fuel') else {})
        group = r.get('group', '')
        margin = KILN_MARGIN.get(group, PROCESS)
        if r.get('minRating', 0) >= 15000:
            margin = HEAVY
        add(r['id'], margin, ins, merged(r.get('solidOut', {}), r.get('gasOut', {})))

    src = read(R + 'Patches/LeachTankPatches.cs')
    salts = src[src.index('Salts = Build('):src.index('public class Hydration')]
    for m in re.finditer(r'new Salt \{ Item = ([\w."]+), Brine = "([^"]+)", BrineMoles = ([\d.]+)f, WaterPerBrine = ([\d.]+)f', salts):
        it = const(m[1])
        add('dissolve ' + it, SIMPLE, {it: 1.0, 'Water': float(m[3]) * float(m[4])}, {m[2]: float(m[3])})
    for m in re.finditer(r'new Hydration \{ Item = ([\w."]+), Product = ([\w."]+), WaterPerItem = ([\d.]+)f, ProductPerItem = ([\d.]+)f', src):
        it, made_ = const(m[1]), const(m[2])
        add('hydrate %s' % it, SIMPLE, {it: 1.0, 'Water': float(m[3])}, {made_: float(m[4])})
    a = src.index('Leaches = BuildLeaches(')
    text = re.sub(r'(?m)^\s*//.*$', '', src[a:src.index('Dictionary<int, Leach> BuildLeaches(', a)])
    for ch in text.split('new Leach {')[1:]:
        field = lambda n: (re.search(r'\b' + n + r'\s*=\s*([\w."\-:]+)', ch) or [None, None])[1]
        num = lambda n: float((field(n) or '0').rstrip('f'))
        it = const(field('Item'))
        ins = {it: 1.0, 'Water': num('WaterPerItem')}
        if field('With'):
            ins[const(field('With'))] = num('WithPerItem') or 1.0
        acid = field('AcidKey')
        if num('HClPerItem') > 0:
            ins[const(acid) if acid else 'HydrochloricAcid'] = num('HClPerItem')
        outs = {k: float(v) for k, v in re.findall(r'\("([^"]+)",\s*([\d.]+)f,', ch)}
        res = const(field('Residue')) if field('Residue') else 'ItemRegolithTailings'
        outs = merged(outs, {res: num('ResiduePerItem')}, {const(field('Residue2')): num('Residue2PerItem')} if field('Residue2') else {})
        add('leach %s%s' % (it, ' with ' + acid.split(':')[-1].strip('"') if acid else ''), PROCESS, ins, outs)

    cs = read(R + 'Patches/CrystalliserPatches.cs')
    for ch in cs[cs.index('Brine[] Brines ='):cs.index('public static readonly Brine MixBrine')].split('new Brine {')[1:]:
        m = re.search(r'Key = "([^"]+)", Salt = ([\w."]+), SaltPerBrine = ([\d.]+)f, WaterPerBrine = ([\d.]+)f', ch)
        if m:
            add('crystallise ' + const(m[2]), SIMPLE, {m[1]: 1.0}, {const(m[2]): float(m[3]), 'Water': float(m[4])})

    for s in load(R + 'Data/Recipes/molten_salts.json'):
        add('melt ' + s['item'], SIMPLE, {s['item']: 1.0}, {s['melt']: s['molesPerItem']})
        add('freeze ' + s['melt'], SIMPLE, {s['melt']: s['molesPerItem']}, {s['item']: 1.0})

    # salts that melt in their own water (their melting is in C#)
    add('melt ItemRegolithCalciumNitrate', SIMPLE, {'ItemRegolithCalciumNitrate': 1.0}, {'regolith:liquid_calcium_nitrate': 0.4235})
    add('melt ItemRegolithCalciumChloride', SIMPLE, {'ItemRegolithCalciumChloride': 1.0}, {'regolith:liquid_calcium_chloride_hydrate': 0.4566})
    add('melt ItemRegolithAmmoniumNitrate', SIMPLE, {'ItemRegolithAmmoniumNitrate': 1.0}, {'regolith:liquid_ammonium_nitrate': 1.249})
    add('mill sand to pozzolan', SIMPLE, {'ItemRegolithSand': 1.0}, {'ItemRegolithPozzolan': 1.0})
    add('melt titanium sponge', PROCESS, {'ItemRegolithTitaniumSponge': 1.0}, {'ItemRegolithTitaniumIngot': 2.0})
    add('grind cement', SIMPLE, {'ItemRegolithClinker': 19.0, 'ItemRegolithGypsum': 1.0}, {'ItemRegolithPortlandCement': 20.0})

    for p in load(R + 'Data/Chemistry/precipitates.json'):
        name = p.get('name') or ''.join(w.capitalize() for w in p['id'].split('_'))
        product = p['product']
        wet = 'ItemRegolithWet' + {'ItemRegolithLimestone': 'Limestone', 'ItemRegolithGypsum': 'Gypsum'}.get(product, name)
        if p.get('dryOnly'):
            add('dry ' + wet, SIMPLE, {wet: 1.0}, {product: 1.0})
            continue
        cake = product + 'FilterCake'
        add('filter ' + wet, SIMPLE, {wet: 1.0}, {cake: 1.0})
        add('dry ' + cake, SIMPLE, {cake: 1.0}, {product: 1.0})
        crude = 'ItemRegolithCrude' + name
        add('dry ' + wet, SIMPLE, {wet: 1.0}, {crude: 1.0})

    for r in load(R + 'Data/Recipes/precast.json'):
        for v in r['variants']:
            if not v.get('kit'):
                continue
            casts = [(v['kit'], dict(v['ingredients']))]
            for acc in v.get('accelerators', []):
                if acc.get('kit'):
                    casts.append((acc['kit'], merged(v['ingredients'], acc['items'])))
            for kit, ins in casts:
                add('cast %s / %s' % (kit, v['name']), SIMPLE, ins, {kit: float(r.get('yield', 1))})
                if r['id'] == 'block':   # the larger blocks are that many 1x1 blocks' worth of mix
                    for across, along in ((1, 2), (1, 3), (1, 4), (1, 5), (1, 10), (2, 2), (2, 4), (2, 5), (3, 3)):
                        add('cast %s%dx%d / %s' % (kit, across, along, v['name']), SIMPLE, {k: q * across * along for k, q in ins.items()}, {'%s%dx%d' % (kit, across, along): 1.0})

    printed = {}
    for path in glob.glob(R + 'GameData/*.xml'):
        s = read(path).lstrip('﻿')
        for rd in ET.fromstring(s.split('?>', 1)[1] if s.startswith('<?xml') else s).iter('RecipeData'):
            n, rec = rd.findtext('PrefabName'), rd.find('Recipe')
            if not n or rec is None or not n.startswith(('ItemRegolith', 'ItemKitRegolith')):
                continue
            ins = printed.setdefault(n, {})
            for c in rec:
                if c.tag not in ('Time', 'Energy') and (c.text or '').strip():
                    k = {'Titanium': 'ItemRegolithTitaniumIngot', 'Aluminium': 'ItemRegolithAluminiumIngot', 'Magnesium': 'ItemRegolithMagnesiumIngot'}.get(c.tag, 'Item%sIngot' % c.tag)
                    ins[k] = ins.get(k, 0) + float(c.text)

    def resolve(token):
        m = re.match(r'TitaniumPlumbing\.KitName\("ItemKit(\w+)"\)', token.strip())
        if m:
            return 'ItemKitRegolithTitanium' + m[1]
        m = re.match(r'TitaniumPlumbing\.NameOf\("Item(\w+)"\)', token.strip())
        if m:
            return 'ItemRegolithTitanium' + m[1]
        return const(token)

    for m in re.finditer(r'\{ ([^{}]+?), new Dictionary<string, float> \{ \{ ContentRegistry\.(\w+), ([\d.]+)f \} \} \}', read(R + 'Patches/AutolatheExtras.cs')):
        ins = printed.setdefault(resolve(m[1]), {})
        ins[CONSTS[m[2]]] = ins.get(CONSTS[m[2]], 0) + float(m[3])
    for n, ins in printed.items():
        if ins:
            add('print ' + n, SIMPLE, ins, {n: 1.0})
    # a kit that Portland and other mixes both make is priced from Portland alone, at break-even
    casts = [s for s in out if s['name'].startswith('cast ')]
    portland = {k for s in casts if s['name'].endswith(' / portland') for k in s['out']}
    other = {k for s in casts if not s['name'].endswith(' / portland') for k in s['out']}
    for s in casts:
        if set(s['out']) & portland & other:
            if s['name'].endswith(' / portland'):
                s['margin'] = 0.0
            else:
                s['alt'] = True   # does not set the price
    return out


# ---------------------------------------------------------------- the calculation
RAW_GROUPS = {0, 1, 2, 3, 4, 16}
raised, caps = {}, {}
MADE_IN_RAW_GROUPS = {'ItemRegolithWetLimestone', 'ItemRegolithWetGypsum', 'ItemRegolithSoilCan'}


def solve():
    items, group, base_fluids = base_tables()
    fixed = dict(vanilla_prices())
    for k, p in items.items():
        if group[k] in RAW_GROUPS and k not in MADE_IN_RAW_GROUPS:
            fixed[k] = p
    for k, p in VANILLA_GAS.items():
        fixed[k] = p
    for k in WATER:
        fixed[k] = 0.0
    every_step = steps()
    all_steps = [s for s in every_step if not s.get('alt')]   # the steps that set prices
    made = {k for s in every_step for k in s['out']} - set(fixed)
    guess = dict(base_fluids)
    guess.update(items)
    price = dict(fixed)
    # Outward from the raw materials, a step at a time: a thing is priced by the cheapest of the most direct ways to make it, and then stays put.
    while True:
        found = {}
        for s in all_steps:
            if any(k not in price for k in s['in']):
                continue
            cost = sum(q * price[k] for k, q in s['in'].items())
            open_out = {k: q for k, q in s['out'].items() if k not in price}
            if cost < 1e-9 or not open_out:
                continue
            target = (1 + s['margin']) * cost
            credit = sum(q * SPREAD * price[k] for k, q in s['out'].items() if k in price)
            rest = max(target - credit, 0.25 * target)
            weight = sum(q * SPREAD * max(guess.get(k, 0.05), 1e-4) for k, q in open_out.items())
            for k in open_out:
                candidate = rest * max(guess.get(k, 0.05), 1e-4) / weight
                if k not in found or candidate < found[k]:
                    found[k] = candidate
        if not found:
            break
        price.update(found)
    # Then bring down anything a longer, cheaper route makes: a step with one main product may not earn more than its margin on it.
    floor = {k: v * 0.002 for k, v in price.items()}
    for _ in range(300):
        moved = 0
        for s in all_steps:
            if any(k not in price for k in s['in']) or any(k not in price for k in s['out']):
                continue
            cost = sum(q * price[k] for k, q in s['in'].items())
            own = {k: q * SPREAD * price[k] for k, q in s['out'].items() if k not in fixed}
            if cost < 1e-9 or not own:
                continue
            main = max(own, key=own.get)
            credit = sum(q * SPREAD * price[k] for k, q in s['out'].items() if k != main)
            revenue = credit + own[main]
            target = (1 + s['margin']) * cost
            if revenue <= target * 1.001 or own[main] < 0.6 * revenue:
                continue
            new_price = max((target - credit) / (s['out'][main] * SPREAD), floor[main])
            if new_price < price[main] * (1 - 1e-6):
                price[main] = new_price
                moved += 1
        if not moved:
            break
    # A step with several valuable products that still earns too much: take them down together, a few times only.
    for _ in range(6):
        for s in all_steps:
            if any(k not in price for k in s['in']) or any(k not in price for k in s['out']):
                continue
            cost = sum(q * price[k] for k, q in s['in'].items())
            own = {k: q * SPREAD * price[k] for k, q in s['out'].items() if k not in fixed}
            if cost < 1e-9 or not own:
                continue
            credit = sum(q * SPREAD * price[k] for k, q in s['out'].items() if k in fixed)
            target = (1 + s['margin']) * cost
            if credit + sum(own.values()) > target * 1.02 and credit < target:
                scale = (target - credit) / sum(own.values())
                for k in own:
                    price[k] = max(price[k] * scale, floor.get(k, 0))
    # A thing no modelled step makes keeps its hand price, raised if a step that uses it would otherwise earn too much.
    for _ in range(6):
        for s in all_steps:
            unknown = [k for k in s['in'] if k not in price]
            byhand = dict(items, **raised)
            if len(unknown) != 1 or unknown[0] not in items or any(k not in price and k not in byhand for k in s['out']):
                continue
            k = unknown[0]
            revenue = sum(q * SPREAD * price.get(o, byhand.get(o, 0)) for o, q in s['out'].items())
            rest = sum(q * price[i] for i, q in s['in'].items() if i != k)
            need = (revenue / (1 + s['margin']) - rest) / s['in'][k]
            raised[k] = max(raised.get(k, items[k]), need)
    # A raw material that can also be made: traders pay no more for it than making it justifies.
    for s in all_steps:
        if any(k not in price for k in list(s['in']) + list(s['out'])):
            continue
        cost = sum(q * price[k] for k, q in s['in'].items())
        ours = [k for k in s['out'] if k in fixed and k in items and k != 'ItemRegolithTailings']
        if cost < 1e-9 or not ours:
            continue
        k = max(ours, key=lambda x: s['out'][x] * items[x])
        other = sum(q * SPREAD * price[o] for o, q in s['out'].items() if o != k)
        target = (1 + s['margin']) * cost
        pay = (target - other) / s['out'][k]
        if 0 < pay < items[k] * SPREAD and other < 0.5 * target:
            caps[k] = min(caps.get(k, items[k] * SPREAD), pay)
    return items, group, base_fluids, fixed, made, price, every_step


def tidy(x):
    """Rounded down, so rounding never adds margin."""
    if x < 0.01:
        return 0.01
    step = 0.01 if x < 10 else 0.1 if x < 100 else 1.0
    return round(int(x / step + 1e-6) * step, 2)


def is_solution(key):
    """Traders buy these and do not sell them: a lot of 100 mol holds far more salt than any sensible price for a lot."""
    return key.endswith('_solution') or key in ('regolith:liquid_calcium_nitrate', 'regolith:liquid_calcium_chloride_hydrate', 'regolith:liquid_ammonium_nitrate')


def current():
    """What traders charge and pay now: trade.json for items, the GasCore definitions for fluids (per mole)."""
    sell, buy = dict(vanilla_prices()), {k: v * SPREAD for k, v in vanilla_prices().items()}
    buy.update({'ItemGoldIngot': 2.0, 'ItemSilverIngot': 1.0})
    for t in load(R + 'Data/Recipes/trade.json')['traders']:
        for i in t['items']:
            sell[i['prefab']], buy[i['prefab']] = i['sell'], i['buy']
    for path in glob.glob(R + 'Data/GasCore/definitions/*.json'):
        d = load(path)
        for g in (d if isinstance(d, list) else [d]):
            found = re.search(r'"trading": \{[^{}]*\}', json.dumps(g))
            if not found:
                continue
            t = json.loads('{' + found[0] + '}')['trading']
            if t.get('traderSellPricePer100Moles') is not None:
                sell[g['key']] = t['traderSellPricePer100Moles'] / 100.0
            if t.get('traderBuyPricePer100Moles') is not None:
                buy[g['key']] = t['traderBuyPricePer100Moles'] / 100.0
    return sell, buy


def check(trial=None):
    _, _, _, fixed, _, value, all_steps = solve()
    sell, buy = current()
    if trial:
        t = load(trial)
        for k, v in t['items'].items():
            sell[k], buy[k] = v, v * SPREAD
        for k, v in t.get('buyCaps', {}).items():
            buy[k] = v
        for k, v in t['fluids'].items():
            buy[k] = v * SPREAD / 100.0
            if is_solution(k):
                sell.pop(k, None)
            else:
                sell[k] = v / 100.0
    bands = {'money printer': [], 'cheaper concrete mix': [], 'on target or under': [], 'loses': [], 'cannot be scored': []}
    for s in all_steps:
        cost = unknown = 0
        for k, q in s['in'].items():
            if k in WATER:
                continue
            if k in sell:
                cost += q * sell[k]
            elif k in VANILLA_GAS:
                cost += q * VANILLA_GAS[k]
            elif k in value:                 # not for sale: costed at what it takes to make
                cost += q * value[k]
            else:
                unknown += 1
        if unknown or cost < 1e-6:
            bands['cannot be scored'].append((0, s['name']))
            continue
        rev = sum(q * buy.get(k, 0) for k, q in s['out'].items() if k not in WATER and k not in VANILLA_GAS)
        m = rev / cost - 1
        key = 'money printer' if m > s['margin'] + 0.06 and rev - cost > 0.05 else 'loses' if m < -0.005 else 'on target or under'
        if key == 'money printer' and s.get('alt'):
            key = 'cheaper concrete mix'
        bands[key].append((m, s['name'], s['margin'], cost, rev))
    for k, v in bands.items():
        print('%-20s %3d' % (k, len(v)))
    loops = []
    forms = [(k, c, 1.0) for k, c in SAME.items()] + [(k, PHOSPHORIC, n) for k, n in TIMES.items()]
    for k, c, n in forms:   # n moles of c come from one of k, and back
        for a, b, per in ((k, c, n), (c, k, 1.0 / n)):
            if a in sell and b in buy and buy[b] * per > sell[a] + 1e-9:
                loops.append('  buy %s at %.2f a lot, sell as %s for %.2f' % (a, sell[a] * 100, b, buy[b] * per * 100))
    print('\nBuying one form and selling another at a profit: %s' % ('none' if not loops else len(loops)))
    for line in loops:
        print(line)
    print('\nSteps that earn more than their margin:')
    for m, name, margin, cost, rev in sorted(bands['money printer'], reverse=True):
        print('  %-66s %+6.0f%% (meant %2.0f%%)  pay %8.2f  get %8.2f' % (name[:66], m * 100, margin * 100, cost, rev))


if __name__ == '__main__':
    if '--check' in sys.argv:
        check(sys.argv[sys.argv.index('--trial') + 1] if '--trial' in sys.argv else None)
    else:
        items, group, base_fluids, fixed, made, price, all_steps = solve()
        out = {'items': {}, 'fluids': {}}
        for k in sorted(items):
            if k not in fixed and k in price:
                out['items'][k] = tidy(price[k])
        for k in sorted(base_fluids):
            c = SAME.get(k, k)
            v = price.get(PHOSPHORIC, base_fluids[PHOSPHORIC]) * TIMES[k] if k in TIMES else price.get(c, base_fluids[c])
            out['fluids'][k] = tidy(v * 100)
        unpriced = sorted(k for k in items if k not in fixed and k not in price)
        for k in unpriced:
            if k in raised and raised[k] > items[k]:
                out['items'][k] = tidy(raised[k] * 1.01)
        out['buyCaps'] = {k: tidy(v) for k, v in sorted(caps.items())}
        out['keptByHand'] = [k for k in unpriced if k not in out['items']]
        target = sys.argv[sys.argv.index('--out') + 1] if '--out' in sys.argv else R + 'Tools/prices.json'
        with open(target, 'w', encoding='utf-8', newline='\n') as f:
            json.dump(out, f, indent=1)
        print('%d item prices and %d fluid prices worked out from %d steps; %d items no step makes keep their price' % (len(out['items']), len(out['fluids']), len(all_steps), len(unpriced)))
