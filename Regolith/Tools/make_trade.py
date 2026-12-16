# -*- coding: utf-8 -*-
"""Trade prices for Regolith's items and fluids: the one place the numbers live.

Writes Data/Recipes/trade.json (the six Regolith traders and each item's TradeValue) and sets the trading prices in
Data/GasCore/definitions (GasCore builds its own Gas Exchange traders from those). Run from the Regolith project folder.

Sell is what a trader charges and is also the item's TradeValue; buy is what a trader pays: 80 % of sell, except bulk rock and sand at 0.15 and
a raw material that can be made more cheaply than that. Made things are priced from their recipes by Tools/make_prices.py: run it first.
"""
import json, glob, re, os
R = os.path.dirname(os.path.dirname(os.path.abspath(__file__))).replace('\\', '/') + '/'
s = open(R + 'GameData/Language/english.xml', encoding='utf-8').read()
names = dict(re.findall(r'<Key>(Item[^<]+)</Key>\s*<Value>([^<]*)</Value>', s))
def short(k): return k.replace('ItemKitRegolith', 'K:').replace('ItemRegolith', 'R:')
def full(k): return ('ItemKitRegolith' if k[0] == 'K' else 'ItemRegolith') + k[2:]
have = {short(k): v for k, v in names.items()}

G = []   # (heading, explanation, [(sell, 'key key key')])
def grp(t, why, rows): G.append((t, why, rows))

grp('1. Bulk rock and soil', 'What you get by the thousand. Priced like Unprocessed Ore (0.2) and Oxite (0.5).', [
 (0.05,'R:Tailings'),(0.2,'R:Stone R:Gravel R:SoilBag'),(0.28,'R:Sand'),(0.4,'R:Clay R:Pozzolan R:WetLimestone R:WetGypsum'),(0.5,'R:Limestone'),(5,'R:SoilCan')])
grp('2. Rock-forming minerals', 'Raw, common, a step or more from anything useful. Below iron ore (1).', [
 (0.5,'R:Albite R:Orthoclase R:Augite R:Orthopyroxene'),(0.6,'R:Olivine R:Serpentine R:Gypsum'),(0.7,'R:Bassanite R:Anhydrite'),(0.8,'R:Anorthite R:Dolomite')])
grp('3. Raw salts, ices and non-metal minerals', 'Raw but more useful or scarcer. Same band as vanilla ores (1 to 4). Halite takes the vanilla Salt price.', [
 (1,'R:Magnesite R:Jarosite R:Epsomite R:MethaneClathrate'),(1.2,'R:Alunite R:Kieserite R:AmmoniaHydrate'),(1.5,'R:Bischofite R:NativeSulphur R:Perchlorate'),
 (2,'R:Sylvite R:Niter R:Borax R:Apatite R:Fluorite'),(3,'R:Cryolite R:Lautarite'),(4,'R:Halite')])
grp('4. Metal ores', 'Anchored on the vanilla ore of the same metal: iron 1, copper 1.2, lead 2.5, nickel 4.', [
 (1,'R:Pyrite R:Troilite R:Pyrrhotite R:Marcasite R:Greigite R:Magnetite R:Siderite'),(1.2,'R:Chalcopyrite R:Malachite'),(1.4,'R:Bornite'),(1.5,'R:Niningerite'),
 (2,'R:Ilmenite R:Sphalerite'),(2.5,'R:Galena R:Rutile'),(3,'R:Pentlandite R:Spodumene R:VanadiferousMagnetite')])
grp('5. One step in a kiln or tank', 'Semi-raw. Roughly ore price plus a small premium, up to about a basic alloy.', [
 (0.8,'R:CalcinedClay'),(1,'R:Quicklime R:Plaster R:CalciumSulphide'),(1.2,'R:SlakedLime R:SpongeIron'),(1.5,'R:GlaubersSalt R:CalciumChloride'),
 (2,'R:Clinker R:Magnesia R:MagnesiumSulphate R:MagnesiumHydroxychloride R:RoastedAlunite'),(2.5,'R:PortlandCement R:CalciumChlorideAnhydrous'),
 (3,'R:ZincOxide R:BlackAsh R:AluminateSinter'),(4,'R:BetaSpodumene'),(5,'R:RoastedSpodumene R:RoastedVanadiumOre')])
grp('6. Wet, filter cake and crude', 'Half-finished. Always below the finished salt, so nobody is paid to stop early.', [
 (1,'R:WetSodiumBicarbonate'),(1.2,'R:CrudeSodiumBicarbonate'),(1.5,'R:SodiumBicarbonateFilterCake R:WetAluminiumHydroxide R:WetCausticAluminiumHydroxide'),
 (2,'R:CrudeAluminiumHydroxide R:CrudeCausticAluminiumHydroxide'),(2.5,'R:AluminiumHydroxideFilterCake'),
 (5,'R:WetLithiumCarbonate R:WetChlorideLithiumCarbonate R:WetAmmoniumMetavanadate'),(6,'R:CrudeLithiumCarbonate R:CrudeChlorideLithiumCarbonate R:CrudeAmmoniumMetavanadate'),
 (8,'R:LithiumCarbonateFilterCake R:AmmoniumMetavanadateFilterCake')])
grp('7. Ordinary chemicals', 'Two or three steps. Between steel (1.5) and Invar (5).', [
 (2.5,'R:SodiumBicarbonate R:SodiumCarbonateMonohydrate R:SodiumSulphate'),
 (3,'R:SodiumCarbonate R:PotassiumSulphate R:SodiumNitrate R:CalciumNitrate R:AmmoniumSulphate R:AmmoniumChloride R:AluminiumChloride R:AluminiumSulphate R:SodiumSilicate R:SodiumSulphite R:BleachingPowder'),
 (4,'R:SodiumHydroxide R:SodiumSulphide R:CalciumNitrateAnhydrous R:AmmoniumNitrate R:Urea R:MonoammoniumPhosphate R:DiammoniumPhosphate R:SodiumNitrite R:SodiumFluoride R:SodiumAluminate R:SodiumBromide R:AluminiumHydroxide'),
 (5,'R:MonosodiumPhosphate R:DisodiumPhosphate R:TrisodiumPhosphate R:PotassiumNitrite R:SodiumChlorate R:CalciumChlorate')])
grp('8. Refined and difficult chemicals', 'Long chains, high heat or electrolysis. Invar (5) up to the super alloys (11 to 15).', [
 (6,'R:Alumina R:MagnesiumChloride R:SodiumIodide R:SodiumOxide R:PotassiumOxide'),(7,'R:SodiumPerchlorate'),(8,'R:SodiumPeroxide R:LithiumSulphate'),
 (9,'R:SodiumMetavanadate'),(10,'R:Sodium'),(12,'R:LithiumCarbonate R:LithiumChloride R:LithiumHydroxideMonohydrate R:AmmoniumMetavanadate'),
 (14,'R:LithiumHydroxide'),(15,'R:VanadiumPentoxide R:VanadiumTetroxide'),(16,'R:LithiumOxide'),(25,'R:VanadiumCatalyst')])
grp('9. Regolith metals', 'Harder to make than any vanilla alloy, so above them (vanilla tops out at 15). Per ingot: aluminium is 25 g, titanium 50 g.', [
 (18,'R:TitaniumSponge R:AluminiumIngot'),(22,'R:MagnesiumIngot'),(30,'R:TitaniumIngot')])
grp('10. Aluminium parts', 'Ingots used times the ingot price, plus about 10%.', [
 (10,'R:AluminiumSheets K:AluminiumHullWall'),(25,'K:AluminiumDoor'),(320,'R:BusBarAluminium')])
grp('11. Titanium parts', 'Ingots used times the ingot price, plus about 10%. Half an ingot for a pipe kit, 20 for a tank, 35 for a Mk II.', [
 (17,'R:TitaniumSheets K:TitaniumHullWall K:TitaniumPipe K:TitaniumPipeLiquid'),(35,'K:TitaniumInsulatedPipe K:TitaniumInsulatedLiquidPipe'),(38,'K:TitaniumDoor'),
 (165,'K:TitaniumPipeUtility K:TitaniumPipeUtilityLiquid K:TitaniumInsulatedPipeUtility K:TitaniumInsulatedPipeUtilityLiquid R:TitaniumGasCanisterEmpty R:TitaniumLiquidCanisterEmpty'),
 (500,'R:TitaniumGasCanisterSmart R:TitaniumLiquidCanisterSmart'),
 (660,'K:TitaniumTank K:TitaniumTankInsulated K:TitaniumLiquidTank K:TitaniumLiquidTankInsulated K:TitaniumDynamicCanister K:TitaniumDynamicLiquidCanister'),
 (1150,'K:TitaniumDynamicMKIILiquidCanister K:TitaniumDynamicGasTankAdvanced')])
grp('12. Concrete and plaster building parts', 'Cheap materials. Near the vanilla wall kit (1.5) and frames (3), rising with size.', [
 (3,'K:PlasterCladding'),(4,'K:ConcreteSlab K:MarscreteSlab'),(5,'K:PlasterCladdingWindow K:ConcreteSlabFastSet K:ConcreteRamp K:MarscreteRamp K:ConcreteBlock K:MarscreteBlock'),
 (6,'K:ConcreteWindow K:MarscreteWindow K:FlameRetardantCladding'),(7,'K:ConcreteWindowFastSet'),
 (8,'K:ConcreteBlock1x2 K:MarscreteBlock1x2'),(12,'K:ConcreteBlock1x3 K:MarscreteBlock1x3'),(16,'K:ConcreteBlock1x4 K:MarscreteBlock1x4 K:ConcreteBlock2x2 K:MarscreteBlock2x2'),
 (20,'K:ConcreteBlock1x5 K:MarscreteBlock1x5'),(32,'K:ConcreteBlock2x4 K:MarscreteBlock2x4'),(36,'K:ConcreteBlock3x3 K:MarscreteBlock3x3'),(40,'K:ConcreteBlock1x10 K:MarscreteBlock1x10 K:ConcreteBlock2x5 K:MarscreteBlock2x5')])
grp('13. Tools and fittings', 'Against vanilla hand tools (6 to 15) and the fire extinguisher (200).', [
 (10,'R:MouldSlab R:MouldRamp R:MouldBlock'),(15,'R:MouldWindow'),(40,'R:BusBar'),(100,'R:DryPowderExtinguisher')])
grp('14. Machine kits: simple', 'Against the vanilla Autolathe kit box (100) and appliances (25 to 75).', [
 (40,'K:SpoilTip'),(60,'K:BulkHopper K:Silo'),(80,'K:OxygenCandle K:UvLamp'),(100,'K:BasicKiln K:NutrientDoser K:Co2Rack'),
 (120,'K:RockCrusher K:Trommel K:LeachTank K:BeltFilter K:LeadAcidBattery'),(150,'K:Crystalliser K:PrecipitationTank K:PaddleDryer K:PrecastPlant')])
grp('15. Machine kits: advanced', 'Against the vanilla generator kit (195), weather station (245) and heavy rocket engines (1,000).', [
 (200,'K:MagneticSeparator K:CoronaGenerator'),(250,'K:ElectricKiln K:GasAbsorber'),(300,'K:ClausConverter K:Chlorinator'),(350,'K:MembraneCell'),
 (400,'K:AcidPlant K:AirSeparator'),(600,'K:HighPressureConverter K:Electrolyser'),(800,'K:KrollReactor')])

grp('16. Stone from other worlds', 'Sold only. Each is priced so that crushing it and selling what comes out earns about 15 %, the icy ones by the water in them.', [
 (0.38,'R:StoneMars'),(0.39,'R:StoneVenus'),(0.41,'R:StoneLunar'),(0.42,'R:StoneVulcan'),(0.55,'R:StoneAntarctica'),(2,'R:StoneTitan'),(2.2,'R:StoneMimas'),(2.35,'R:StoneEuropa')])

# What is made is priced from its recipe by Tools/make_prices.py (run that first). The prices above stand for raw materials and for the few things no modelled step makes.
with open(R + 'Tools/prices.json', encoding='utf-8') as f: worked = json.load(f)
BUY_AT = dict(worked['buyCaps'], ItemRegolithStone=0.15, ItemRegolithGravel=0.15, ItemRegolithSand=0.15, ItemRegolithSoilBag=0.15)
def not_sold(k): return k.endswith('_solution') or k in ('liquid_calcium_nitrate', 'liquid_calcium_chloride_hydrate', 'liquid_ammonium_nitrate')

def buy(p):
    b = p * 0.8
    return round(b, 2) if b < 2 else round(b, 1) if b < 10 else int(round(b))

# Which trader carries each numbered group above, and how much of an item it stocks and will take (half of the game's own figures).
MINERALS, CHEMICALS, METALS = 'RegolithMineralsTrader', 'RegolithChemicalsTrader', 'RegolithMetalsTrader'
AGGREGATES = 'RegolithAggregatesTrader'
def trader_of(n): return AGGREGATES if n == 16 else MINERALS if n <= 4 else CHEMICALS if n <= 8 else METALS
def stock_of(n, k):
    if n == 16: return (200, 200, True)
    if k in ('R:AluminiumSheets', 'R:TitaniumSheets') or n == 9: return (50, 50, True)
    if k == 'R:SoilCan' or n > 9: return (1, 4, False)     # 1 to 3: the game's range excludes the maximum
    return (200, 200, True) if n <= 4 else (100, 100, True)
# Plain Stone is bought only: it crushes into more than it costs.
def buy_only(n, k): return n in (6, 14, 15) or k in ('R:Stone', 'R:WetLimestone', 'R:WetGypsum')

# weight: how often a trader is picked for a contact slot, against 1 for any other trader.
traders = {
    MINERALS: {'id': MINERALS, 'weight': 0.5, 'items': []},
    CHEMICALS: {'id': CHEMICALS, 'items': []},
    METALS: {'id': METALS, 'items': []},
    AGGREGATES: {'id': AGGREGATES, 'weight': 2, 'items': []},
}
def add(tid, prefab, p, sells, mn, mx, bulk):
    p = worked['items'].get(prefab, p)
    traders[tid]['items'].append({'prefab': prefab, 'sell': p, 'buy': BUY_AT.get(prefab, buy(p)), 'sells': sells, 'min': mn, 'max': mx, 'bulk': bulk})
seen = set()
for title, why, rows in G:
    n = int(title.split('.')[0])
    for p, keys in rows:
        for k in keys.split():
            assert k in have, ('unknown item', k); assert k not in seen, ('priced twice', k); seen.add(k)
            mn, mx, bulk = stock_of(n, k)
            add(trader_of(n), full(k), p, not buy_only(n, k), mn, mx, bulk)
missing = sorted(set(have) - seen)
assert not missing, ('items with no price', missing)
for v, p in [('Iron', 1.25), ('Copper', 1.5), ('Silicon', 1.75), ('Lead', 3), ('Nickel', 4.5)]:  # the game has cobalt ore but no cobalt ingot
    add(METALS, 'Item%sIngot' % v, p, True, 50, 50, True)
# Two more traders, each in one contact slot of its own, carry a selection of the listings above at the same prices and stock:
# the high-end goods for the Exotics slot, and whatever our machines and tools use up for the Utility slot.
listed = {i['prefab']: i for t in traders.values() for i in t['items']}

# The Aggregates trader has Stone, Gravel and Sand to itself. Items with the same pool number share one offer, of which a visit shows one.
# For sale: Gravel and Sand always, and four offers that are each one of two world stones or a common mineral. Bought: Stone, Gravel and Sand
# always, and three offers shared out between the world stones.
world = {i['prefab']: i for i in traders[AGGREGATES]['items']}
traders[AGGREGATES]['items'] = []
def offer(k, sell_pool=None, buy_pool=None):
    i = dict(world.get(full(k)) or listed[full(k)])
    i['sells'], i['buys'] = sell_pool is not None, buy_pool is not None
    if sell_pool is not None: i['pool'] = sell_pool
    if buy_pool is not None: i['buyPool'] = buy_pool
    traders[AGGREGATES]['items'].append(i)
offer('R:Stone', buy_pool=10)
offer('R:Gravel', sell_pool=10, buy_pool=11)
offer('R:Sand', sell_pool=11, buy_pool=12)
for pool, (stones, mineral) in enumerate([(('Mars', 'Europa'), 'Clay'), (('Lunar', 'Titan'), 'Limestone'), (('Venus', 'Mimas'), 'Gypsum'), (('Vulcan', 'Antarctica'), 'Olivine')]):
    for w, buy_pool in zip(stones, {0: (0, 0), 1: (0, 1), 2: (1, 1), 3: (2, 2)}[pool]):
        offer('R:Stone' + w, sell_pool=pool, buy_pool=buy_pool)
    offer('R:' + mineral, sell_pool=pool)
gone = {full('R:' + x) for x in ('Stone', 'Gravel', 'Sand')}
traders[MINERALS]['items'] = [i for i in traders[MINERALS]['items'] if i['prefab'] not in gone]
for tid, slot, keys in [
    ('RegolithExoticsTrader', 'ExoticsTrader',
     'R:TitaniumIngot R:TitaniumGasCanisterSmart R:TitaniumLiquidCanisterSmart K:TitaniumDynamicMKIILiquidCanister K:TitaniumDynamicGasTankAdvanced '
     'R:LithiumHydroxide R:LithiumOxide R:VanadiumPentoxide R:VanadiumCatalyst '
     'K:KrollReactor K:Electrolyser K:HighPressureConverter K:AcidPlant K:AirSeparator K:MembraneCell'),
    ('RegolithConsumablesTrader', 'UtilityTrader',
     'R:Niter R:Sylvite R:CalciumNitrate R:CalciumNitrateAnhydrous R:MonoammoniumPhosphate R:DiammoniumPhosphate R:PotassiumSulphate R:MagnesiumSulphate R:Kieserite R:Epsomite '
     'R:LithiumHydroxide R:SodiumPeroxide R:SodiumChlorate R:SodiumBicarbonate R:DryPowderExtinguisher R:BusBar R:BusBarAluminium R:VanadiumCatalyst'),
]:
    traders[tid] = {'id': tid, 'slots': [slot], 'items': [dict(listed[full(k)]) for k in keys.split()]}
with open(R + 'Data/Recipes/trade.json', 'w', encoding='utf-8', newline='\n') as f:
    json.dump({'offersPerVisit': 15, 'slots': ['BasicTrader', 'MediumTrader', 'LargeTrader'], 'traders': list(traders.values())}, f, indent=1)

tiers = [
 (8, 'ammonia_solution sulphurous_acid_solution hydrogen_sulphide liquid_hydrogen_sulphide'),
 (6, 'sodium_chloride_solution potassium_chloride_solution magnesium_sulphate_solution calcium_chloride_solution sodium_sulphate_solution potassium_sulphate_solution sodium_carbonate_solution sodium_bicarbonate_solution aluminium_chloride_solution aluminium_sulphate_solution magnesium_chloride_solution ammonium_chloride_solution ammonium_sulphate_solution sodium_sulphite_solution sodium_aluminate_solution liquid_calcium_chloride_hydrate'),
 (10, 'bleach_solution calcium_hypochlorite_solution sodium_hydroxide_solution calcium_nitrate_solution liquid_calcium_nitrate sodium_nitrate_solution potassium_nitrate_solution ammonium_nitrate_solution liquid_ammonium_nitrate sodium_nitrite_solution monoammonium_phosphate_solution diammonium_phosphate_solution monosodium_phosphate_solution disodium_phosphate_solution trisodium_phosphate_solution sodium_bromide_solution sulphur_dioxide liquid_sulphur_dioxide sulphur_vapour liquid_sulphur'),
 (15, 'ammonia liquid_ammonia nitric_oxide liquid_nitric_oxide calcium_iodate_solution sodium_iodide_solution sodium_chlorate_solution calcium_chlorate_solution perchlorate_solution sodium_perchlorate_solution sodium_metavanadate_solution lithium_chloride_solution lithium_sulphate_solution lithium_carbonate_solution lithium_hydroxide_solution phosphoric_acid_solution'),
 (20, 'nitrogen_dioxide liquid_nitrogen_dioxide sulphuric_acid liquid_sulphuric_acid liquid_phosphoric_acid liquid_pyrophosphoric_acid liquid_metaphosphoric_acid'),
 (25, 'nitric_acid liquid_nitric_acid hydroiodic_acid hydroiodic_acid_solution'),
 (30, 'hydrogen_peroxide liquid_hydrogen_peroxide'),
 (60, 'titanium_tetrachloride liquid_titanium_tetrachloride'),
]

price = {}
for p, keys in tiers:
    for k in keys.split():
        assert k not in price, ('fluid priced twice', k); price[k] = p
found, changed = set(), 0
for path in sorted(glob.glob(R + 'Data/GasCore/definitions/*.json')):
    t = old = open(path, encoding='utf-8', newline='').read()
    for k, p in price.items():
        m = re.search(r'"key"\s*:\s*"regolith:' + re.escape(k) + '"', t)
        if not m: continue
        found.add(k)
        tm = re.compile(r'("trading"\s*:\s*\{\s*"traderBuyPricePer100Moles"\s*:\s*)([^,\s]+)(\s*,\s*"traderSellPricePer100Moles"\s*:\s*)([^\s}]+)').search(t, m.end())
        assert tm, ('no trading block', k)
        p = worked['fluids'].get('regolith:' + k, p)
        t = t[:tm.start()] + tm.group(1) + json.dumps(buy(p)) + tm.group(3) + json.dumps(None if not_sold(k) else p) + t[tm.end():]
    if t != old:
        open(path, 'w', encoding='utf-8', newline='').write(t); changed += 1
assert found == set(price), ('fluids not found', sorted(set(price) - found))
items = sum(len(x['items']) for x in traders.values())
print('trade: %d listings on 6 traders (%s), %d fluids priced, %d definition files changed' % (items, ', '.join(str(len(x['items'])) for x in traders.values()), len(found), changed))
