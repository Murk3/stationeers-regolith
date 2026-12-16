#!/usr/bin/env python3
"""
Molten salts: one liquid per salt, never merged; decomposers break down into what they become; NaOH and PbS get vapours. New chemicals: Na2O, Li2O, K2O, KNO2, V2O4, NaF,
sodium vapour, sodium tetrafluoroaluminate vapour.

Writes everything from one table of source figures (JANAF, NBS or Janz; each figure's weak spots are listed below):

    python Tools/make_molten_salts.py          write and print the checks

  Data/GasCore/definitions/molten_salts.json       one liquid for each salt that melts, a vapour for each that boils, sodium vapour, NaAlF4 vapour
  Data/GasCore/definitions/vanilla_fixes.json      the NaCl vapour rewritten to the real curve, condensing to our liquid (only that entry is touched)
  Data/GasCore/localization/{EN,DE,FR,ES}.json    names and descriptions (entries between two marker lines, replaced on each run)
  Data/Recipes/molten_salts.json                   the melt table the code reads (Patches/CalciumNitratePatches.cs, SaltMelt.All)
  Data/Recipes/molten_breakdown.json               what each liquid breaks down into when pushed past its limit (Patches/MoltenBreakdownPatches.cs)

Vapour curves: GasCore takes P(kPa) = A * T^B. The real curves are ln P(Pa) = a - b / T from JANAF (halides, NaOH, PbS) or Stull (NaI, NaCl); the power law is fitted through the
boiling point (101.325 kPa exactly) with the slope that fits best between melting and boiling, so it is exact at the boiling point and off in between: the worst error is printed.
The liquid holds up to the temperature where the fitted curve reaches 6,000 kPa (the convention of the solution liquids). Liquids that do not boil keep the pattern of Molten
Ammonium Nitrate: a curve through 1 Pa at the melting point and 1 atmosphere at the limit, never used because they have no vapour.

Weak spots (said in the Stationpedia where it matters): the sulphates really volatilise as molecules, here they break down; Li2CO3's decomposition pressure differs by orders of magnitude
between sources (1100 K is soft); NaI's gas heat capacity is an estimate (no JANAF table); Na2S, FeS and Na2SiO3 have no measured vaporisation; Na2SiO3, Na2S and the Na2SiO3 density
are estimates; NaNO3 liquid heat capacity is 140.6 with a spread to 158; LiOH melts with a 6 % density spread; the solid-solid heats of Na2SO4, K2SO4 and Li2SO4 are charged with the
melting, as for ammonium nitrate.
"""
import io, json, math, os, re

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
P = lambda *a: os.path.join(ROOT, *a)
R = 8.314

# ------------------------------------------------------------------ the salts
# key: (formula, molar mass g/mol, item prefab, melting K, fusion J/mol (with solid-solid heats where said), liquid Cp J/mol/K, liquid molar volume L/mol, colour,
#       names [en, de, fr, es, gender for fr/es 'm' or 'f'])
S = {}
def salt(key, formula, mass, item, mp, fus, cp, vm, colour, en, de, fr, es, fem=False):
    S[key] = dict(key=key, formula=formula, mass=mass, item=item, mp=mp, fus=fus, cp=cp, vm=vm, colour=colour, names=(en, de, fr, es), fem=fem)

# boiling ones: vapour = dict(bp K, a, b of ln P(Pa) = a - b/T, dHvap J/mol, cpg J/mol/K)
salt('sodium_chloride', 'NaCl', 58.44, 'ItemRegolithHalite', 1073.8, 28160, 70.7, 0.0377, None, 'Sodium Chloride', 'Natriumchlorid', 'Chlorure de sodium', 'Cloruro de sodio')
salt('potassium_chloride', 'KCl', 74.55, 'ItemRegolithSylvite', 1044.0, 26280, 73.6, 0.0488, None, 'Potassium Chloride', 'Kaliumchlorid', 'Chlorure de potassium', 'Cloruro de potasio')
salt('lithium_chloride', 'LiCl', 42.39, 'ItemRegolithLithiumChloride', 883.0, 19830, 65.0, 0.0282, None, 'Lithium Chloride', 'Lithiumchlorid', 'Chlorure de lithium', 'Cloruro de litio')
salt('sodium_bromide', 'NaBr', 102.89, 'ItemRegolithSodiumBromide', 1020.0, 26110, 62.3, 0.0439, None, 'Sodium Bromide', 'Natriumbromid', 'Bromure de sodium', 'Bromuro de sodio')
salt('sodium_iodide', 'NaI', 149.89, 'ItemRegolithSodiumIodide', 933.0, 23600, 64.85, 0.0547, None, 'Sodium Iodide', 'Natriumiodid', 'Iodure de sodium', 'Yoduro de sodio')
salt('magnesium_chloride', 'MgCl2', 95.21, 'ItemRegolithMagnesiumChloride', 987.0, 43100, 92.1, 0.0567, None, 'Magnesium Chloride', 'Magnesiumchlorid', 'Chlorure de magnésium', 'Cloruro de magnesio')
salt('calcium_chloride', 'CaCl2', 110.98, 'ItemRegolithCalciumChlorideAnhydrous', 1045.0, 28540, 102.5, 0.0532, None, 'Calcium Chloride', 'Calciumchlorid', 'Chlorure de calcium', 'Cloruro de calcio')
salt('calcium_fluoride', 'CaF2', 78.08, 'ItemRegolithFluorite', 1691.0, 29710, 99.9, 0.0310, '#8DD9C2', 'Calcium Fluoride', 'Calciumfluorid', 'Fluorure de calcium', 'Fluoruro de calcio')
salt('sodium_hydroxide', 'NaOH', 40.00, 'ItemRegolithSodiumHydroxide', 596.0, 6580, 86.1, 0.0224, '#424266', 'Sodium Hydroxide', 'Natriumhydroxid', 'Hydroxyde de sodium', 'Hidróxido de sodio')
salt('lead_sulphide', 'PbS', 239.27, 'ItemRegolithGalena', 1386.5, 18830, 66.944, 0.0368, '#525E66', 'Lead Sulphide', 'Bleisulfid', 'Sulfure de plomb', 'Sulfuro de plomo')
VAPOUR = {
    'sodium_chloride': dict(bp=1738.0, a=24.172, b=21979.0, dh=161000.0, cpg=38.37),      # Stull-pinned (41 Pa at mp, 1 atm at 1738 K), within 5 % of Stull
    'potassium_chloride': dict(bp=1710.0, a=23.316, b=20157.0, dh=150000.0, cpg=38.50),   # JANAF-based; the handbook gives 1770 K
    'lithium_chloride': dict(bp=1656.0, a=23.160, b=19262.0, dh=154000.0, cpg=38.02),
    'sodium_bromide': dict(bp=1684.0, a=23.277, b=19785.0, dh=157000.0, cpg=38.53),
    'sodium_iodide': dict(bp=1576.0, a=24.567, b=20555.0, dh=163000.0, cpg=38.6),         # Stull via NIST WebBook; gas Cp ESTIMATED (no JANAF NaI gas table)
    'magnesium_chloride': dict(bp=1624.0, a=25.273, b=22319.0, dh=174000.0, cpg=62.08),   # the handbook gives 1685 K
    'calcium_chloride': dict(bp=2208.0, a=25.932, b=31811.0, dh=234000.0, cpg=62.22),     # the fit is 40 % off over the liquid range
    'calcium_fluoride': dict(bp=2806.0, a=25.924, b=40407.0, dh=307000.0, cpg=57.84),
    'sodium_hydroxide': dict(bp=1830.0, a=23.554, b=21942.0, dh=175000.0, cpg=57.05),      # JANAF; the handbook's 1661 K is rated uncertain (1830 K chosen)
    'lead_sulphide': dict(bp=1590.0, a=25.821, b=22774.0, dh=186000.0, cpg=37.79),
}
# liquid only (they break down past 'limit'); the limit is the highest temperature the liquid is reasonably stable at
salt('sodium_sulphate', 'Na2SO4', 142.04, 'ItemRegolithSodiumSulphate', 1157.0, 23850 + 260 + 10900, 197.0, 0.0687, None, 'Sodium Sulphate', 'Natriumsulfat', 'Sulfate de sodium', 'Sulfato de sodio')
salt('potassium_sulphate', 'K2SO4', 174.26, 'ItemRegolithPotassiumSulphate', 1342.0, 34390 + 8450, 201.5, 0.0932, None, 'Potassium Sulphate', 'Kaliumsulfat', 'Sulfate de potassium', 'Sulfato de potasio')
salt('lithium_sulphate', 'Li2SO4', 109.94, 'ItemRegolithLithiumSulphate', 1132.0, 8580 + 28450, 205.0, 0.0549, None, 'Lithium Sulphate', 'Lithiumsulfat', 'Sulfate de lithium', 'Sulfato de litio')
salt('sodium_carbonate', 'Na2CO3', 105.99, 'ItemRegolithSodiumCarbonate', 1123.0, 29660, 189.5, 0.0552, None, 'Sodium Carbonate', 'Natriumcarbonat', 'Carbonate de sodium', 'Carbonato de sodio')
salt('lithium_carbonate', 'Li2CO3', 73.89, 'ItemRegolithLithiumCarbonate', 993.0, 44770, 185.4, 0.0403, None, 'Lithium Carbonate', 'Lithiumcarbonat', 'Carbonate de lithium', 'Carbonato de litio')
salt('lithium_hydroxide', 'LiOH', 23.95, 'ItemRegolithLithiumHydroxide', 744.3, 20880, 87.0, 0.0168, None, 'Lithium Hydroxide', 'Lithiumhydroxid', 'Hydroxyde de lithium', 'Hidróxido de litio')
salt('sodium_nitrate', 'NaNO3', 84.99, 'ItemRegolithSodiumNitrate', 581.0, 15900, 140.6, 0.0446, None, 'Sodium Nitrate', 'Natriumnitrat', 'Nitrate de sodium', 'Nitrato de sodio')
salt('potassium_nitrate', 'KNO3', 101.10, 'ItemRegolithNiter', 607.0, 9200, 138.4, 0.0542, None, 'Potassium Nitrate', 'Kaliumnitrat', 'Nitrate de potassium', 'Nitrato de potasio')
salt('sodium_sulphide', 'Na2S', 78.04, 'ItemRegolithSodiumSulphide', 1445.0, 19250, 92.1, 0.050, '#8C001C', 'Sodium Sulphide', 'Natriumsulfid', 'Sulfure de sodium', 'Sulfuro de sodio')
salt('sodium_silicate', 'Na2SiO3', 122.06, 'ItemRegolithSodiumSilicate', 1362.0, 51800, 177.3, 0.0536, '#007E8C', 'Sodium Silicate', 'Natriumsilikat', 'Silicate de sodium', 'Silicato de sodio')
salt('cryolite', 'Na3AlF6', 209.94, 'ItemRegolithCryolite', 1285.0, 110000, 395.5, 0.1004, '#D9D98D', 'Cryolite', 'Kryolith', 'Cryolithe', 'Criolita', fem=True)
salt('vanadium_pentoxide', 'V2O5', 181.88, 'ItemRegolithVanadiumPentoxide', 948.0, 65000, 190.8, 0.0846, '#B25900', 'Vanadium Pentoxide', 'Vanadiumpentoxid', 'Pentoxyde de vanadium', 'Pentóxido de vanadio')
salt('iron_sulphide', 'FeS', 87.91, 'ItemRegolithTroilite', 1463.0, 31460, 62.6, 0.0231, '#B29A74', 'Iron Sulphide', 'Eisensulfid', 'Sulfure de fer', 'Sulfuro de hierro')

# the colours of the salts that follow their solution come from the solution's own definition (display.color), the rest are above
FOLLOW = {'sodium_chloride': 'sodium_chloride_solution', 'potassium_chloride': 'potassium_chloride_solution', 'lithium_chloride': 'lithium_chloride_solution',
          'sodium_bromide': 'sodium_bromide_solution', 'sodium_iodide': 'sodium_iodide_solution', 'magnesium_chloride': 'magnesium_chloride_solution',
          'calcium_chloride': 'calcium_chloride_solution', 'sodium_sulphate': 'sodium_sulphate_solution', 'potassium_sulphate': 'potassium_sulphate_solution',
          'lithium_sulphate': 'lithium_sulphate_solution', 'sodium_carbonate': 'sodium_carbonate_solution', 'lithium_carbonate': 'lithium_carbonate_solution',
          'lithium_hydroxide': 'lithium_hydroxide_solution', 'sodium_nitrate': 'sodium_nitrate_solution', 'potassium_nitrate': 'potassium_nitrate_solution'}

# ------------------------------------------------------------------ breakdown: per mole of liquid. limit K, gas products, solid products (item or None, moles), joules taken
# solid items: (prefab, molar mass). Gas keys are GasCore keys or the game's names.
LIMIT = {'sodium_sulphate': 1473, 'potassium_sulphate': 1473, 'lithium_sulphate': 1400, 'sodium_carbonate': 1573, 'lithium_carbonate': 1100, 'lithium_hydroxide': 900,
         'sodium_nitrate': 870, 'potassium_nitrate': 870, 'sodium_sulphide': 1700, 'sodium_silicate': 1673, 'cryolite': 1350, 'vanadium_pentoxide': 1350, 'iron_sulphide': 1650}
ITEM_MASS = {'ItemRegolithSodiumOxide': 61.98, 'ItemRegolithLithiumOxide': 29.88, 'ItemRegolithPotassiumOxide': 94.20, 'ItemRegolithSodiumNitrite': 69.00,
             'ItemRegolithPotassiumNitrite': 85.10, 'ItemRegolithVanadiumTetroxide': 165.88, 'ItemRegolithSodiumFluoride': 41.99, 'ItemRegolithSpongeIron': 55.85, 'ItemSiliconOre': 60.08}
SO2, SULPHUR, NA, NAALF4 = 'regolith:sulphur_dioxide', 'regolith:sulphur_vapour', 'regolith:sodium_vapour', 'regolith:sodium_tetrafluoroaluminate_vapour'
BREAK = {
    # Na2SO4 -> Na2O + SO3 (+574) and SO3 -> SO2 + 1/2 O2 (+98.9): the gas over the liquid is SO2 + O2, SO3 is under 0.1 % of it, so no SO3 gas is needed
    'sodium_sulphate': dict(gas={SO2: 1.0, 'Oxygen': 0.5}, solid={'ItemRegolithSodiumOxide': 1.0}, joules=672900),
    'potassium_sulphate': dict(gas={SO2: 1.0, 'Oxygen': 0.5}, solid={'ItemRegolithPotassiumOxide': 1.0}, joules=777900),
    'lithium_sulphate': dict(gas={SO2: 1.0, 'Oxygen': 0.5}, solid={'ItemRegolithLithiumOxide': 1.0}, joules=540900),
    'sodium_carbonate': dict(gas={'CarbonDioxide': 1.0}, solid={'ItemRegolithSodiumOxide': 1.0}, joules=323000),
    'lithium_carbonate': dict(gas={'CarbonDioxide': 1.0}, solid={'ItemRegolithLithiumOxide': 1.0}, joules=223800),
    'lithium_hydroxide': dict(gas={'Steam': 0.5}, solid={'ItemRegolithLithiumOxide': 0.5}, joules=64700),      # 2 LiOH -> Li2O + H2O
    'sodium_nitrate': dict(gas={'Oxygen': 0.5}, solid={'ItemRegolithSodiumNitrite': 1.0}, joules=109300),       # the nitrite then breaks down as a solid item (kiln recipe)
    'potassium_nitrate': dict(gas={'Oxygen': 0.5}, solid={'ItemRegolithPotassiumNitrite': 1.0}, joules=115500),
    'sodium_sulphide': dict(gas={NA: 2.0, SULPHUR: 1.0}, solid={}, joules=667000),
    'cryolite': dict(gas={NAALF4: 1.0}, solid={'ItemRegolithSodiumFluoride': 2.0}, joules=325000),
    'vanadium_pentoxide': dict(gas={'Oxygen': 0.5}, solid={'ItemRegolithVanadiumTetroxide': 1.0}, joules=123400),
    # FeS -> Fe + S: the iron is left as sponge iron (the item that already is iron, 100 g of Fe); S2(g) is the sulphur vapour (S, 32.06) the mod already has
    'iron_sulphide': dict(gas={SULPHUR: 1.0}, solid={'ItemRegolithSpongeIron': 1.0}, joules=164000),
    # Na2SiO3 -> 2 Na(g) + SiO2 + 1/2 O2, +858.6 kJ from the crystal (NBS Na2SiO3 -1554.90, quartz -910.94, Na(g) +107.32); the silica is Silicon Ore, which the mod treats as quartz
    'sodium_silicate': dict(gas={NA: 2.0, 'Oxygen': 0.5}, solid={'ItemSiliconOre': 1.0}, joules=858600),
}

# the two gases with no liquid of their own (they never condense in the game: liquid sodium belongs with the metals ambition, NaAlF4 condenses as a solid)
# sodium (JANAF/WebBook, source check of 12 December): mp 370.98 K, fusion 2.603 kJ/mol, 0.0248 L/mol, bp 1172 K, 97.0 kJ/mol; ln P(Pa) = 21.934 - 12121 / T over 500-1100 K
SODIUM_VAPOUR = dict(key='regolith:sodium_vapour', name=('Sodium Vapour', 'Natriumdampf', 'Vapeur de sodium', 'Vapor de sodio'), symbol='Na', mass=22.99, cpg=20.8, mp=370.98, bp=1172.0,
                     a=21.934, b=12121.0, dh=97000.0, fus=2603.0, vm=0.0248)
# NaAlF4(g): Cp 131.25 at 1500 K (JANAF), molar mass 125.96. It has no melting or boiling point of its own: the curve is the pressure over a cryolite melt, ln P(Pa) = 24.448 - 24281 / T
# over 1400-1700 K, which assumes a NaF activity of 0.37 (1 atm at about 1880 K); the weakest figure here.
# fus=1.0 J/mol is a placeholder that is never used: NaAlF4 has no heat of fusion (the solid decomposes incongruently into chiolite and AlF3 before it could melt) and has no liquid here, but GasCore rejects the whole registry if the value is not above zero.
NAALF4_VAPOUR = dict(key=NAALF4, name=('Sodium Tetrafluoroaluminate Vapour', 'Natriumtetrafluoroaluminat-Dampf', 'Vapeur de tétrafluoroaluminate de sodium', 'Vapor de tetrafluoroaluminato de sodio'),
                     symbol='NaAlF4', mass=125.96, cpg=131.25, mp=1285.0, bp=1880.0, a=24.448, b=24281.0, dh=24281.0 * R, fus=1.0, vm=0.05)
ART_COLOURS = {'sodium_vapour': '#FFB300', 'naalf4': '#BFBF60'}   # proposed colours, not yet confirmed
TOXIC = {'sodium_hydroxide': 0.00061, 'lead_sulphide': 0.00117}   # human partial pressure kPa: NIOSH IDLH 10 mg/m3 NaOH and 100 mg/m3 Pb (recalled, not source-checked)

# ------------------------------------------------------------------ the fits
def power_fit(a, b, mp, bp):
    """P(kPa) = A * T^B through (bp, 101.325 kPa) with the slope that best fits ln P(Pa) = a - b/T between the melting point (or where the real pressure is 1 Pa, if higher) and the boiling point. Returns A, B and the worst error in per cent."""
    low = max(mp, b / a)                                               # where the real vapour pressure reaches 1 Pa: below it nothing matters
    ts = [low + (bp - low) * i / 100.0 for i in range(101)]
    ys = [a - b / t - math.log(1000.0) for t in ts]                  # ln P in kPa
    xs = [math.log(t) for t in ts]
    x0, y0 = math.log(bp), math.log(101.325)
    num = sum((x - x0) * (y - y0) for x, y in zip(xs, ys)); den = sum((x - x0) ** 2 for x in xs)
    B = num / den; A = math.exp(y0 - B * x0)
    worst = max(abs(math.exp(math.log(A) + B * x) / math.exp(y) - 1.0) for x, y in zip(xs, ys)) * 100
    return A, B, worst

def temperature_at(A, B, kpa):
    return math.exp((math.log(kpa) - math.log(A)) / B)

def entry(key, name, symbol, descr_key, aliases, state, family, s, vapour_to=None, condenses_to=None, colour='#FFFFFF', thermo_extra=None, toxic=None, display_mass=None):
    d = {
        'schemaVersion': 9, 'key': key, 'requires': [],
        'display': {'name': name, 'symbol': symbol, 'descriptionKey': descr_key, 'color': colour, 'thumbnail': None},
        'identity': {'vanillaGasType': None, 'vanillaGasTypeValue': None, 'gasMixtureField': None, 'xmlAliases': aliases, 'legacyAliases': [], 'matterState': state, 'phaseFamily': family},
        'thermo': s,
        'phaseChange': {'evaporatesTo': vapour_to, 'evaporationRatio': 1, 'condensesTo': condenses_to, 'freezesToIcePrefab': None, 'genericIceAllowed': True, 'solidForm': 'Ice'},
        'combustion': {'roles': [], 'autoIgnitionTemperatureK': None, 'autoIgnitionPressurePa': None, 'reactions': []},
        'biology': {'breathable': False, 'humanToxicPartialPressureKPa': toxic, 'plantHarmfulPartialPressureKPa': None, 'potableLiquid': False},
        'gameplay': {'waterEquivalentLiquid': False, 'filterable': True, 'genericFilterAllowed': True, 'canisterAllowed': True, 'stationpedia': True, 'icVisible': True,
                     'spaceMineable': False, 'terrainOreDensity': 0},
        'trading': {'traderBuyPricePer100Moles': None, 'traderSellPricePer100Moles': None},
    }
    return d

NACL = {}

def camel(name): return re.sub(r'[^A-Za-z0-9]', '', name.title().replace(' ', ''))

def load_colours():
    out = {}
    for f in os.listdir(P('Data', 'GasCore', 'definitions')):
        if not f.endswith('.json'): continue
        for e in json.load(io.open(P('Data', 'GasCore', 'definitions', f), encoding='utf-8-sig')):
            out[e['key']] = e['display']['color']
    return out

def build():
    colours = load_colours()
    gas, liquids, vapours, melts, breaks, report = [], [], [], [], [], []
    for k, s in S.items():
        colour = s['colour'] or colours['regolith:' + FOLLOW[k]]
        s['colour'] = colour
        en = s['names'][0]
        lk = 'regolith:liquid_' + k
        hold = s['key'] in VAPOUR
        if hold:
            v = VAPOUR[k]
            A, B, worst = power_fit(v['a'], v['b'], s['mp'], v['bp'])
            tmax = temperature_at(A, B, 6000.0)
            pmp = max(1.0, A * s['mp'] ** B * 1000.0)
            gam = v['cpg'] / (v['cpg'] - R)
            common = dict(molarMassGPerMol=s['mass'], molarVolumeLiquidLPerMol=s['vm'], latentHeatVaporizationJPerMol=v['dh'], latentHeatFusionJPerMol=s['fus'],
                          heatCapacityRatio=round(gam, 3), thermalEfficiency=0, freezingTemperatureK=s['mp'], minLiquidPressurePa=round(pmp, 3),
                          maxLiquidTemperatureK=round(tmax, 1), minimumLiquidPressureAtMaxTemperaturePa=6000000, vaporPressureCoefficientA=A, vaporPressureCoefficientB=B,
                          inWorldLiquidVolumeMultiplier=1.0)
            vk = f'regolith:{k}_vapour'
            # GasCore requires one specific heat for a gas and its liquid (phase family): the liquid's is used for both, so the vapour holds about 1.6 to 1.8 times its real heat per mole (gas Cp is in VAPOUR['cpg'], used for the heat capacity ratio only)
            liquids.append(entry(lk, f'Molten {en}', 'L' + s['formula'], f'Regolith_Molten{camel(en)}_Description', [f'Molten{camel(en)}'], 'Liquid', vk, dict(common, specificHeatJPerMolK=s['cp']),
                                 vapour_to=vk, colour=colour, toxic=TOXIC.get(k)))
            if k == 'sodium_chloride': NACL.update(dict(common, specificHeatJPerMolK=s['cp']))   # the NaCl vapour already exists and is rewritten in place (main)
            if k != 'sodium_chloride':
                vapours.append(entry(vk, f'{en} Vapour', s['formula'], f'Regolith_{camel(en)}Vapour_Description', [f'{camel(en)}Vapour'], 'Gas', vk, dict(common, specificHeatJPerMolK=s['cp']),
                                     condenses_to=lk, colour=colour, toxic=TOXIC.get(k)))
            report.append(f'{s["formula"]:7s} vapour fit A={A:.3e} B={B:.3f} worst {worst:.0f} % ; liquid to {tmax:.0f} K')
        else:
            tmax = LIMIT[k]
            B = math.log(101325.0 / 1.0) / math.log(tmax / s['mp']); A = math.exp(math.log(101.325) - B * math.log(tmax))
            th = dict(specificHeatJPerMolK=s['cp'], molarMassGPerMol=s['mass'], molarVolumeLiquidLPerMol=s['vm'], latentHeatVaporizationJPerMol=16000, latentHeatFusionJPerMol=s['fus'],
                      heatCapacityRatio=1.33, thermalEfficiency=0, freezingTemperatureK=s['mp'], minLiquidPressurePa=1, maxLiquidTemperatureK=float(tmax),
                      minimumLiquidPressureAtMaxTemperaturePa=101325, vaporPressureCoefficientA=A, vaporPressureCoefficientB=B, inWorldLiquidVolumeMultiplier=1.0)
            liquids.append(entry(lk, f'Molten {en}', 'L' + s['formula'], f'Regolith_Molten{camel(en)}_Description', [f'Molten{camel(en)}'], 'Liquid', lk, th, colour=colour))
        melts.append(dict(name=f'{en}', melt=lk, item=s['item'], molesPerItem=round(100.0 / s['mass'], 5), meltKelvin=s['mp'] + 0.05, freezeKelvin=s['mp'],
                          fusionJoulesPerMole=s['fus'], boils=hold))
    # the two extra vapours
    for v, ck in ((SODIUM_VAPOUR, 'sodium_vapour'), (NAALF4_VAPOUR, 'naalf4')):
        colour = ART_COLOURS.get(ck, '#FFFFFF')
        A, B, worst = power_fit(v['a'], v['b'], v['mp'], v['bp'])
        tmax = temperature_at(A, B, 6000.0)
        th = dict(specificHeatJPerMolK=v['cpg'], molarMassGPerMol=v['mass'], molarVolumeLiquidLPerMol=v['vm'], latentHeatVaporizationJPerMol=v['dh'], latentHeatFusionJPerMol=v['fus'],
                  heatCapacityRatio=round(v['cpg'] / (v['cpg'] - R), 3), thermalEfficiency=0, freezingTemperatureK=v['mp'], minLiquidPressurePa=round(max(1.0, A * v['mp'] ** B * 1000.0), 3),
                  maxLiquidTemperatureK=round(tmax, 1), minimumLiquidPressureAtMaxTemperaturePa=6000000, vaporPressureCoefficientA=A, vaporPressureCoefficientB=B, inWorldLiquidVolumeMultiplier=1.0)
        vapours.append(entry(v['key'], v['name'][0], v['symbol'], 'Regolith_' + camel(v['name'][0]) + '_Description', [camel(v['name'][0])], 'Gas', v['key'], th, colour=colour))
        report.append(f'{v["symbol"]:7s} vapour fit A={A:.3e} B={B:.3f} worst {worst:.0f} %')
    for k, b in BREAK.items():
        s = S[k]
        solids = {}
        for item, mol in b['solid'].items():
            solids[item] = round(mol * ITEM_MASS[item] / 100.0, 5)     # items of 100 g per mole of liquid
        breaks.append(dict(liquid='regolith:liquid_' + k, name=s['names'][0], limitKelvin=LIMIT[k], gas=b['gas'], solid=solids, joules=b['joules'], itemsPerMole=solids))
    return liquids, vapours, melts, breaks, report

def mass_check():
    """Atoms are balanced by the equations in the BREAK comments; here the mass of every breakdown is balanced: grams of the liquid = grams of products."""
    gmass = {SO2: 64.066, 'Oxygen': 31.998, 'CarbonDioxide': 44.009, 'Steam': 18.015, NA: 22.990, SULPHUR: 32.06, NAALF4: 125.96}
    print('breakdown mass balance (g of liquid against g of products, per mole):')
    for k, b in BREAK.items():
        s = S[k]
        out = sum(gmass[g] * m for g, m in b['gas'].items()) + sum(ITEM_MASS[i] * m for i, m in b['solid'].items())
        # oxygen entries are O2 = 31.998 per mole of O2: the dict counts moles of O2; LiOH is per mole of LiOH
        liquid = s['mass']
        print(f'  {s["formula"]:8s} {liquid:8.2f} -> {out:8.2f}  ({"ok" if abs(liquid - out) < 0.6 else "CHECK"})')


# ------------------------------------------------------------------ names and descriptions, four languages
LANG = ('EN', 'DE', 'FR', 'ES')
PROD = {   # names of the products inside a sentence
    'ItemRegolithSodiumOxide': ('Sodium Oxide', 'Natriumoxid', 'oxyde de sodium', 'óxido de sodio'),
    'ItemRegolithLithiumOxide': ('Lithium Oxide', 'Lithiumoxid', 'oxyde de lithium', 'óxido de litio'),
    'ItemRegolithPotassiumOxide': ('Potassium Oxide', 'Kaliumoxid', 'oxyde de potassium', 'óxido de potasio'),
    'ItemRegolithSodiumNitrite': ('Sodium Nitrite', 'Natriumnitrit', 'nitrite de sodium', 'nitrito de sodio'),
    'ItemRegolithPotassiumNitrite': ('Potassium Nitrite', 'Kaliumnitrit', 'nitrite de potassium', 'nitrito de potasio'),
    'ItemRegolithVanadiumTetroxide': ('Vanadium Tetroxide', 'Vanadiumtetroxid', 'tétroxyde de vanadium', 'tetróxido de vanadio'),
    'ItemRegolithSodiumFluoride': ('Sodium Fluoride', 'Natriumfluorid', 'fluorure de sodium', 'fluoruro de sodio'),
    'ItemRegolithSpongeIron': ('Sponge Iron', 'Eisenschwamm', 'fer spongieux', 'hierro esponja'),
    'ItemSiliconOre': ('Silicon Ore', 'Siliziumerz', 'minerai de silicium', 'mineral de silicio'),
    SO2: ('sulphur dioxide', 'Schwefeldioxid', 'dioxyde de soufre', 'dióxido de azufre'),
    'Oxygen': ('oxygen', 'Sauerstoff', 'oxygène', 'oxígeno'),
    'CarbonDioxide': ('carbon dioxide', 'Kohlendioxid', 'dioxyde de carbone', 'dióxido de carbono'),
    'Steam': ('steam', 'Wasserdampf', "vapeur d'eau", 'vapor de agua'),
    NA: ('Sodium Vapour', 'Natriumdampf', 'vapeur de sodium', 'vapor de sodio'),
    SULPHUR: ('Sulphur Vapour', 'Schwefeldampf', 'vapeur de soufre', 'vapor de azufre'),
    NAALF4: ('Sodium Tetrafluoroaluminate Vapour', 'Natriumtetrafluoroaluminat-Dampf', 'vapeur de tétrafluoroaluminate de sodium', 'vapor de tetrafluoroaluminato de sodio'),
}
AND = ('and', 'und', 'et', 'y')

def lc(l, name):   # a salt name inside a sentence
    return name if l == 1 else name[0].lower() + name[1:]

def words(l, keys):
    ws = [PROD[k][l] for k in keys]
    return ws[0] if len(ws) == 1 else ', '.join(ws[:-1]) + f' {AND[l]} ' + ws[-1]

def describe(kind, l, salt, extra=None):
    """kind: 'boil' (liquid that boils), 'only' (liquid that breaks down), 'vapour'."""
    name = salt['names'][l]; mpc = int(round(salt['mp'] - 273.15)); fem = salt['fem']
    if kind == 'boil':
        bp = int(round(VAPOUR[salt['key']]['bp']))
        return (f'{name} melted, above {mpc} °C. It boils at about {bp} K into {name} Vapour, which condenses back to it. Cooled in a room or on the floor it sets back into {name} crystals. Do not let it freeze in a pipe.',
                f'Schmelze von {name}, über {mpc} °C. Sie siedet bei etwa {bp} K zu {name}-Dampf, der wieder zu ihr kondensiert. In einem Raum oder auf dem Boden abgekühlt, erstarrt sie wieder zu {name}-Kristallen. In einem Rohr nicht gefrieren lassen.',
                f'{name} {"fondue" if fem else "fondu"}, au-dessus de {mpc} °C. {"Elle" if fem else "Il"} bout vers {bp} K en vapeur de {lc(2, name)}, qui s\'y recondense. {"Refroidie" if fem else "Refroidi"} dans une pièce ou au sol, {"elle" if fem else "il"} reprend la forme de cristaux de {lc(2, name)}. Ne le laissez pas geler dans un tuyau.',
                f'{name} {"fundida" if fem else "fundido"}, por encima de {mpc} °C. Hierve a unos {bp} K y da vapor de {lc(3, name)}, que vuelve a condensarse en {"ella" if fem else "él"}. {"Enfriada" if fem else "Enfriado"} en una sala o en el suelo, vuelve a ser cristales de {lc(3, name)}. No lo dejes congelar en una tubería.')[l]
    if kind == 'only':
        limit = LIMIT[salt['key']]
        b = BREAK.get(salt['key'])
        prods = list(b['gas'].keys()) + list(b['solid'].keys()) if b else []
        # solids first, as the sentence reads: oxide, then the gases
        prods = list(b['solid'].keys()) + list(b['gas'].keys()) if b else []
        en_break = f'It does not boil: pushed past about {limit} K it breaks down into {words(0, prods)}.' if b else 'It does not boil.'
        de_break = f'Sie siedet nicht: über etwa {limit} K zerfällt sie in {words(1, prods)}.' if b else 'Sie siedet nicht.'
        fr_break = f'{"Elle" if fem else "Il"} ne bout pas : au-delà de {limit} K environ, {"elle" if fem else "il"} se décompose en {words(2, prods)}.' if b else f'{"Elle" if fem else "Il"} ne bout pas.'
        es_break = f'No hierve: por encima de unos {limit} K se descompone en {words(3, prods)}.' if b else 'No hierve.'
        return (f'{name} melted, above {mpc} °C. {en_break} Cooled in a room or on the floor it sets back into {name} crystals.',
                f'Schmelze von {name}, über {mpc} °C. {de_break} In einem Raum oder auf dem Boden abgekühlt, erstarrt sie wieder zu {name}-Kristallen.',
                f'{name} {"fondue" if fem else "fondu"}, au-dessus de {mpc} °C. {fr_break} {"Refroidie" if fem else "Refroidi"} dans une pièce ou au sol, {"elle" if fem else "il"} reprend la forme de cristaux de {lc(2, name)}.',
                f'{name} {"fundida" if fem else "fundido"}, por encima de {mpc} °C. {es_break} {"Enfriada" if fem else "Enfriado"} en una sala o en el suelo, vuelve a ser cristales de {lc(3, name)}.')[l]
    if kind == 'vapour':
        return (f'What Molten {name} boils into, at very high temperature. It condenses back to it.',
                f'Was die Schmelze von {name} bei sehr hoher Temperatur abgibt. Es kondensiert wieder zu ihr.',
                f'Ce que le {lc(2, name)} fondu devient en bouillant, à très haute température. Il se recondense en lui.',
                f'En lo que hierve el {lc(3, name)} fundido, a muy alta temperatura. Vuelve a condensarse en él.')[l]
    raise ValueError(kind)

def localisation():
    """{lang index: {key: (name, description)}} for every key this script writes."""
    out = [dict() for _ in LANG]
    for k, s in S.items():
        boils = k in VAPOUR
        for l in range(4):
            mname = ('Molten ' + s['names'][0], 'Geschmolzenes ' + s['names'][1],
                     s['names'][2] + (' fondue' if s['fem'] else ' fondu'), s['names'][3] + (' fundida' if s['fem'] else ' fundido'))[l]
            if l == 0: mname = 'Molten ' + s['names'][0]
            out[l]['regolith:liquid_' + k] = (mname, describe('boil' if boils else 'only', l, s))
            if boils and k != 'sodium_chloride':
                vname = (f'{s["names"][0]} Vapour', f'{s["names"][1]}-Dampf', f'Vapeur de {lc(2, s["names"][2])}', f'Vapor de {lc(3, s["names"][3])}')[l]
                out[l][f'regolith:{k}_vapour'] = (vname, describe('vapour', l, s))
    extra = {
        'regolith:sodium_vapour': ('Sodium boiled off at very high temperature, from sodium sulphide breaking down. It does not condense in the game yet.',
                                   'Natrium, bei sehr hoher Temperatur abgegeben, wenn Natriumsulfid zerfällt. Es kondensiert im Spiel noch nicht.',
                                   'Du sodium dégagé à très haute température quand le sulfure de sodium se décompose. Il ne se condense pas encore dans le jeu.',
                                   'Sodio desprendido a muy alta temperatura al descomponerse el sulfuro de sodio. Aún no se condensa en el juego.'),
        NAALF4: ('What cryolite gives off when it breaks down above about 1350 K, leaving sodium fluoride. It does not condense in the game.',
                 'Was Kryolith über etwa 1350 K beim Zerfall abgibt; zurück bleibt Natriumfluorid. Es kondensiert im Spiel nicht.',
                 'Ce que la cryolithe dégage en se décomposant au-dessus de 1350 K environ, en laissant du fluorure de sodium. Il ne se condense pas dans le jeu.',
                 'Lo que desprende la criolita al descomponerse por encima de unos 1350 K, dejando fluoruro de sodio. No se condensa en el juego.'),
    }
    for v in (SODIUM_VAPOUR, NAALF4_VAPOUR):
        for l in range(4): out[l][v['key']] = (v['name'][l], extra[v['key'] if v['key'] != 'regolith:sodium_vapour' else 'regolith:sodium_vapour'][l])
    return out

def write_localisation():
    entries = localisation()
    for l, lang in enumerate(LANG):
        path = P('Data', 'GasCore', 'localization', lang + '.json')
        raw = io.open(path, 'rb').read().decode('utf-8')
        crlf = '\r\n' in raw
        lines = raw.replace('\r\n', '\n').split('\n')
        mine = set(entries[l])
        kept = [ln for ln in lines if not any(ln.lstrip().startswith(f'"{k}": {{"name"') for k in mine)]
        at = next(i for i, ln in enumerate(kept) if ln.strip() == '"gases": {')
        block = [f'    {json.dumps(k)}: {{"name": {json.dumps(n, ensure_ascii=False)}, "description": {json.dumps(d, ensure_ascii=False)}}},' for k, (n, d) in entries[l].items()]
        kept[at + 1:at + 1] = block
        text = '\n'.join(kept)
        json.loads(text)
        if crlf: text = text.replace('\n', '\r\n')
        io.open(path, 'w', encoding='utf-8', newline='').write(text)
    print(f'localisation: {len(entries[0])} entries in each of 4 languages')


def main():
    liquids, vapours, melts, breaks, report = build()
    print('\n'.join(report))
    mass_check()
    path = P('Data', 'GasCore', 'definitions', 'molten_salts.json')
    text = json.dumps(liquids + vapours, indent=2, ensure_ascii=False).replace('\n', '\r\n') + '\r\n'
    io.open(path, 'w', encoding='utf-8', newline='').write(text)
    # the vapour of the game's molten salt becomes the real one: the real curve, condensing to our liquid (the entry's own name, colour and thermalEfficiency stay)
    vp = P('Data', 'GasCore', 'definitions', 'vanilla_fixes.json')
    vd = json.loads(io.open(vp, encoding='utf-8-sig').read())
    for e in vd:
        if e['key'] == 'regolith:sodium_chloride_vapour':
            keep = e['thermo']['thermalEfficiency']
            e['thermo'] = dict(NACL, thermalEfficiency=keep)
            e['phaseChange'].update(condensesTo='regolith:liquid_sodium_chloride', freezesToIcePrefab=None, genericIceAllowed=True)
            e['identity']['phaseFamily'] = 'regolith:sodium_chloride_vapour'
    io.open(vp, 'w', encoding='utf-8', newline='').write(json.dumps(vd, indent=2, ensure_ascii=False).replace('\n', '\r\n') + '\r\n')
    io.open(P('Data', 'Recipes', 'molten_salts.json'), 'w', encoding='utf-8', newline='').write(json.dumps(melts, indent=1, ensure_ascii=False))
    io.open(P('Data', 'Recipes', 'molten_breakdown.json'), 'w', encoding='utf-8', newline='').write(json.dumps(breaks, indent=1, ensure_ascii=False))
    write_localisation()
    print(f'{len(liquids)} liquids, {len(vapours)} vapours, {len(melts)} melts, {len(breaks)} breakdowns written')


if __name__ == '__main__':
    main()
