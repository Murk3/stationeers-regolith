#!/usr/bin/env python3
"""
Writes the vanadium chain, the nitrite and nitrogen routes and the catalyst changes into Data/Recipes/kiln.json and Data/Chemistry/precipitates.json,
with every quantity worked out here from molar masses.

    python Tools/vanadium_chain.py           write (the same entries are replaced each run) and print the mass checks

An item is 100 g. Enthalpies kJ/mol at 298 K from NBS 1982, except where marked "memory" (formation enthalpies of Fe3O4 and Fe2O3, and the
entropies used for the sodium nitrite equilibrium). Sign: positive takes heat in, as everywhere in kiln.json.

THE ORE (a model, not a lattice): vanadium sits inside magnetite. One item of the concentrate is 98.764 g Fe3O4 and 1.236 g V2O3 (= 1.5 g of V2O5 as the usual grade is
quoted, "ore 0.2-1 % V2O5, Bushveld best 1.7 %": a concentrate).
THE ROAST (soda ash, 800-850 C, air): V2O3 + Na2CO3 + O2 -> 2 NaVO3 + CO2 (-335.5 per V2O3) and 4 Fe3O4 + O2 -> 6 Fe2O3 (-117.9 per Fe3O4, from memory: -1118.4 and
-824.2). Left out: the real roast uses more soda ash than this and converts only 65-85 % of the vanadium, and the chromium and silica/alumina clean-up.
"""
import io, json, os, re, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
P = lambda *a: os.path.join(ROOT, *a)

M = {'V2O3': 149.88, 'V2O5': 181.88, 'NaVO3': 121.93, 'NH4VO3': 116.98, 'Na2CO3': 105.99, 'Fe3O4': 231.54, 'Fe2O3': 159.69, 'CO2': 44.01, 'O2': 32.00,
     'NH3': 17.03, 'H2O': 18.015, 'NaNO3': 84.99, 'NaNO2': 69.00, 'SiO2': 60.08, 'Na2SO4': 142.04, 'NH42SO4': 132.14}
ok = True


def check(name, a, b, tol=0.002):
    global ok
    good = abs(a - b) <= tol * max(abs(a), 1)
    ok &= good
    print(('   ok ' if good else ' FAIL ') + f'{name}: {a:.4f} vs {b:.4f}')


def r5(x):
    return float(f'{x:.5g}')


# ---------------------------------------------------------------- the ore and its roast
ORE_V2O3_G = 1.5 * M['V2O3'] / M['V2O5']                 # 1.236 g of V2O3 in 100 g carries the same vanadium as 1.5 g of V2O5
ORE_FE3O4_G = 100.0 - ORE_V2O3_G
v2o3 = ORE_V2O3_G / M['V2O3']                              # mol
fe3o4 = ORE_FE3O4_G / M['Fe3O4']
nav = 2 * v2o3
fe2o3 = fe3o4 * 1.5
soda = v2o3
o2 = v2o3 + fe3o4 / 4
co2 = v2o3
calcine_g = nav * M['NaVO3'] + fe2o3 * M['Fe2O3']
heat_roast = -(v2o3 * 335.5 + fe3o4 * 117.9)               # kJ, an item
print('roast, per ore item')
check('mass in (ore + soda + O2) vs out (calcine + CO2)', 100.0 + soda * M['Na2CO3'] + o2 * M['O2'], calcine_g + co2 * M['CO2'])
CALCINE_ITEMS = calcine_g / 100.0
NAVO3_PER_CALCINE_ITEM = nav / CALCINE_ITEMS            # mol
FE2O3_PER_CALCINE_ITEM = fe2o3 * M['Fe2O3'] / calcine_g  # items of iron ore (100 g of oxide each)
print(f'   calcine {CALCINE_ITEMS:.4f} items: NaVO3 {NAVO3_PER_CALCINE_ITEM:.5f} mol, iron ore residue {FE2O3_PER_CALCINE_ITEM:.4f} items, soda ash {soda * M["Na2CO3"] / 100:.5f} items, heat {heat_roast:.1f} kJ')

roast = {'id': 'roast-vanadiferous-magnetite', 'input': 'ItemRegolithVanadiferousMagnetite', 'with': {'ItemRegolithSodiumCarbonate': r5(soda * M['Na2CO3'] / 100)},
         'minKelvin': 1073, 'rate': 0.3, 'enthalpy': round(heat_roast * 1000), 'gasIn': {'Oxygen': r5(o2)}, 'gasOut': {'CarbonDioxide': r5(co2)},
         'solidOut': {'ItemRegolithRoastedVanadiumOre': r5(CALCINE_ITEMS)}}

# ---------------------------------------------------------------- precipitation: 2 NaVO3 + (NH4)2SO4 -> 2 NH4VO3 + Na2SO4  (pH 8.2-9, about 25 C)
W_NAVO3, W_AS, W_NA2SO4 = 35.07, 9.65, 40.4         # moles of water each solution species carries
EXCESS, CONV = 1.10, 0.98                             # chosen values: 10 % more ammonium sulphate than the equation needs, 98 % of the vanadate precipitated
in_navo3, in_as = 1.0, 0.5 * EXCESS
reacted = CONV * in_navo3
amv = reacted
na2so4 = reacted / 2
left_as = in_as - reacted / 2
left_navo3 = in_navo3 - reacted
AMV_ITEMS = amv * M['NH4VO3'] / 100.0
print('precipitation, per mole of sodium metavanadate solution')
check('mass in vs out (solids and salts, water excluded)', in_navo3 * M['NaVO3'] + in_as * M['NH42SO4'],
      amv * M['NH4VO3'] + na2so4 * M['Na2SO4'] + left_as * M['NH42SO4'] + left_navo3 * M['NaVO3'])
ENTRAINED = {'sodium_sulphate_solution': 0.045, 'sodium_metavanadate_solution': 0.0006, 'ammonium_sulphate_solution': 0.003}   # mol of mother liquor in each Wet item (estimate: a few per cent of the liquor)
out_na2so4 = na2so4 - AMV_ITEMS * ENTRAINED['sodium_sulphate_solution']
out_navo3 = left_navo3 - AMV_ITEMS * ENTRAINED['sodium_metavanadate_solution']
out_as = left_as - AMV_ITEMS * ENTRAINED['ammonium_sulphate_solution']
water_in = in_navo3 * W_NAVO3 + in_as * W_AS
water_in_solutions = na2so4 * W_NA2SO4 + left_as * W_AS + left_navo3 * W_NAVO3
free_water = water_in - water_in_solutions
print(f'   Wet items {AMV_ITEMS:.4f}; liquors out {out_na2so4:.4f} / {out_navo3:.5f} / {out_as:.4f}; water left free {free_water:.3f} mol')
precip = {'id': 'precipitate-ammonium-metavanadate', 'group': 'precipitation', 'gasOnly': True, 'minKelvin': 288, 'maxKelvin': 308, 'rate': 0.2, 'enthalpy': 0,
          'gasIn': {'regolith:sodium_metavanadate_solution': in_navo3, 'regolith:ammonium_sulphate_solution': r5(in_as)},
          'gasOut': {'regolith:sodium_sulphate_solution': r5(out_na2so4), 'regolith:ammonium_sulphate_solution': r5(out_as), 'regolith:sodium_metavanadate_solution': r5(out_navo3),
                     'Water': r5(free_water)},
          'solidOut': {'ItemRegolithWetAmmoniumMetavanadate': r5(AMV_ITEMS)}}
precipitate = {
    'id': 'ammonium_metavanadate', 'product': 'ItemRegolithAmmoniumMetavanadate', 'productMolPerItem': r5(100.0 / M['NH4VO3']), 'productGramsPerMol': M['NH4VO3'],
    'cakeWaterMol': 1.85, 'wash': {'waterMol': 11.1, 'minKelvin': 283}, 'dissolvedGramsPer100gWater': 0.5,
    'entrained': [
        {'liquid': 'regolith:sodium_sulphate_solution', 'mol': ENTRAINED['sodium_sulphate_solution'], 'litresPerMol': 0.737, 'waterMol': W_NA2SO4, 'saltItem': 'ItemRegolithSodiumSulphate', 'saltItemPerMol': 1.4204},
        {'liquid': 'regolith:sodium_metavanadate_solution', 'mol': ENTRAINED['sodium_metavanadate_solution'], 'litresPerMol': 0.655, 'waterMol': W_NAVO3, 'saltItem': 'ItemRegolithSodiumMetavanadate', 'saltItemPerMol': 1.2193},
        {'liquid': 'regolith:ammonium_sulphate_solution', 'mol': ENTRAINED['ammonium_sulphate_solution'], 'litresPerMol': 0.247, 'waterMol': W_AS, 'saltItem': 'ItemRegolithAmmoniumSulphate', 'saltItemPerMol': 1.3214}]}

# ---------------------------------------------------------------- calcining the ammonium metavanadate: 2 NH4VO3 -> V2O5 + 2 NH3 + H2O (+222 per 2), 450-550 C
mol_amv = 100.0 / M['NH4VO3']
v2o5 = mol_amv / 2
print('calcine, per item')
check('mass', 100.0, v2o5 * M['V2O5'] + mol_amv * M['NH3'] + v2o5 * M['H2O'], 0.001)
calcine = {'id': 'calcine-ammonium-metavanadate', 'input': 'ItemRegolithAmmoniumMetavanadate', 'minKelvin': 723, 'maxKelvin': 900, 'rate': 0.3, 'enthalpy': round(111.0 * mol_amv * 1000),
           'gasOut': {'regolith:ammonia': r5(mol_amv), 'Steam': r5(v2o5)}, 'solidOut': {'ItemRegolithVanadiumPentoxide': r5(v2o5 * M['V2O5'] / 100)}}

# ---------------------------------------------------------------- the catalyst: 7 % V2O5 on silica (6-8 %); the potassium or caesium sulphate promoter is left out
CAT_V = 0.07
cat_items_per_v2o5_item = 1.0 / CAT_V                      # 100 g of V2O5 carries 1,428.6 g of catalyst
sand = cat_items_per_v2o5_item - 1.0
print('catalyst, per item of V2O5')
check('mass', 100.0 + sand * 100.0, cat_items_per_v2o5_item * 100.0)
catalyst = {'id': 'make-vanadium-catalyst', 'input': 'ItemRegolithVanadiumPentoxide', 'with': {'ItemRegolithSand': r5(sand)}, 'minKelvin': 673, 'rate': 0.2, 'enthalpy': 0,
            'solidOut': {'ItemRegolithVanadiumCatalyst': r5(cat_items_per_v2o5_item)}}

# ---------------------------------------------------------------- nitrite: NaNO3 -> NaNO2 + 1/2 O2 (+109.2), an equilibrium
mol_nano3 = 100.0 / M['NaNO3']
print('nitrite, per item of sodium nitrate')
check('mass', 100.0, mol_nano3 * M['NaNO2'] + 0.5 * mol_nano3 * M['O2'], 0.001)
# p(O2) = p0 * exp(2 dS / R) * exp(-2 dH / (R T)); dS = S(NaNO2) + S(O2)/2 - S(NaNO3) = 103.8 + 102.6 - 116.5 = 89.9 J/K (entropies from memory)
import math
R, DH, DS = 8.314, 109200.0, 89.9
A_EQ, B_EQ = 101.325 * math.exp(2 * DS / R), 2 * DH / R
print(f'   equilibrium oxygen: a {A_EQ:.3g} kPa, b {B_EQ:.0f} K  (1 atm of air\'s oxygen at {B_EQ / (math.log(21.2 / A_EQ) * -1):.0f} K)')
nitrite = {'id': 'decompose-sodium-nitrate-to-nitrite', 'input': 'ItemRegolithSodiumNitrate', 'minKelvin': 873, 'rate': 0.2, 'enthalpy': round(109.2 * mol_nano3 * 1000),
           'gasOut': {'Oxygen': r5(0.5 * mol_nano3)}, 'solidOut': {'ItemRegolithSodiumNitrite': r5(mol_nano3 * M['NaNO2'] / 100)},
           'equilibrium': {'gas': 'Oxygen', 'a': float(f'{A_EQ:.4g}'), 'b': float(f'{B_EQ:.0f}')}}

# ---------------------------------------------------------------- SCR: 4 NO + 4 NH3 + O2 -> 4 N2 + 6 H2O(g), -1628.4 per 4 NO, a catalyst bed of the vanadium catalyst
scr = {'id': 'scr-nitric-oxide-with-ammonia', 'group': 'catalytic', 'gasOnly': True, 'minKelvin': 520, 'maxKelvin': 700, 'rampKelvin': 40, 'rate': 0.5, 'enthalpy': -407100, 'maxKPa': 1000,
       'gasIn': {'regolith:nitric_oxide': 1.0, 'regolith:ammonia': 1.0, 'Oxygen': 0.25}, 'gasOut': {'Nitrogen': 1.0, 'Steam': 1.5},
       'catalyst': {'ItemRegolithVanadiumCatalyst': {'activity': 1.0, 'life': 400}}}
print('scr, per NO: N', 2 * 1.0, '=', 2 * 1.0, ' O', 1.0 + 0.5, '=', 1.5, ' H', 3.0, '=', 3.0)

# ---------------------------------------------------------------- 2 NO + O2 -> 2 NO2 (-57.19 per NO: NO +90.29, NO2 +33.10, NBS; -114.1 for the run), no catalyst; the window is an estimate
oxidise = {'id': 'oxidise-nitric-oxide', 'group': 'absorber', 'gasOnly': True, 'minKelvin': 275, 'maxKelvin': 430, 'rampKelvin': 20, 'rate': 2, 'enthalpy': -57190,
           'gasIn': {'regolith:nitric_oxide': 1.0, 'Oxygen': 0.5}, 'gasOut': {'regolith:nitrogen_dioxide': 1.0}}
check('oxidise: N and O', 1.0 + 1.0, 1.0 + 1.0)

NEW = [roast, precip, calcine, catalyst, nitrite, scr, oxidise]


def main():
    path = P('Data', 'Recipes', 'kiln.json')
    text = io.open(path, encoding='utf-8-sig', newline='').read()
    crlf = '\r\n' in text
    t = text.replace('\r\n', '\n')
    lines = t.split('\n')
    ids = {e['id'] for e in NEW}
    keep = [l for l in lines if not any(f'"id": "{i}"' in l for i in ids)]
    t = '\n'.join(keep)
    end = t.rstrip().rfind(']')
    body = t[:end].rstrip().rstrip(',')   # an earlier run's entries sit last: drop the comma they leave
    new = ',\n'.join('  ' + json.dumps(e, ensure_ascii=False) for e in NEW)
    t = body + ',\n' + new + '\n]\n'
    # the Acid Plant's contact process now needs the catalyst (a used-up bed, 5,000 moles of reaction an item: a tuning value)
    m = re.search(r'\{\s*"id": "contact-process-sulphuric-acid".*?\n  \}', t, re.S)
    assert m, 'contact process not found'
    block = m.group(0)
    if '"catalyst"' not in block:
        nb = block.replace('"maxKPa": 600\n  }', '"maxKPa": 600,\n    "catalyst": {\n      "ItemRegolithVanadiumCatalyst": {\n        "activity": 1.0,\n        "life": 5000\n      }\n    }\n  }')
        assert nb != block
        t = t.replace(block, nb)
    json.loads(t)
    if crlf:
        t = t.replace('\n', '\r\n')
    with io.open(path, 'w', encoding='utf-8', newline='') as f:
        f.write(t)
    p2 = P('Data', 'Chemistry', 'precipitates.json')
    raw = io.open(p2, encoding='utf-8-sig', newline='').read()
    crlf2 = '\r\n' in raw
    r = raw.replace('\r\n', '\n')
    entry = '\n'.join('  ' + l for l in json.dumps(precipitate, indent=2, ensure_ascii=False).split('\n'))
    at = r.find('"id": "%s"' % precipitate['id'])
    if at >= 0:     # replace this entry only; the others keep their own layout
        start = r.rfind('\n  {', 0, at) + 1
        stop = r.find('\n  }', at) + len('\n  }')
        r = r[:start] + entry + r[stop:]
    else:
        end = r.rstrip().rfind(']')
        r = r[:end].rstrip() + ',\n' + entry + '\n]\n'
    json.loads(r)
    out = r
    if crlf2:
        out = out.replace('\n', '\r\n')
    with io.open(p2, 'w', encoding='utf-8', newline='') as f:
        f.write(out)
    print('written' if ok else 'WRITTEN WITH FAILED CHECKS')
    sys.exit(0 if ok else 1)


if __name__ == '__main__':
    main()
