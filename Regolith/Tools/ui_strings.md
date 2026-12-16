# Regolith: strings built in code (english_ui.xml)

Each row is one `<Interface>` record in `GameData/Language/<language>_ui.xml`. The text is a .NET format string: `{0}`, `{1:0.#}` are filled in by the mod. Keep every placeholder (the number after the colon is the number format: `0` whole, `0.#` one decimal if needed). `\n` below means a line break inside the value. Colour tags such as `<color=yellow>` are kept as they are.

## Mining/StackRegions.cs

| key | English | placeholders |
|---|---|---|
| RegolithStackRegionOrdinary | ordinary rock of this world | none |
| RegolithStackRegionName | {0} region | {0} = region.Substring(at + "Region".Length) |
| RegolithStackRegionFrom | From: {0} | {0} = string.Join(", ", fractions.OrderByDescending(kv => kv.Value).Selec... |
| RegolithStackRegionShare | {0} {1:0}% | {0} = ShortName(kv.Key); {1} = kv.Value * 100f |
| RegolithStackRegionNativeSulphur | \nNative sulphur: {0:0}% of its minerals, about {1:0.##} mol of sulphur per Stone crushed (50 mol is one sulphur ice). | {0} = share * 100f; {1} = mol |
| RegolithStackIceStone | 
Ice per Stone crushed: {0} (50 mol is one ice item). | {0} = ice kinds and moles, e.g. "water ice 8.8 mol" |
| RegolithStackIceSoil | 
Ice per bag screened: {0} (50 mol is one ice item). | {0} = ice kinds and moles |

## Multiplayer.cs

| key | English | placeholders |
|---|---|---|
| RegolithMultiplayerClientNote | Regolith machine state is not shown to clients yet (multiplayer is not supported). | none |
| RegolithMultiplayerNoticeClient | Regolith: multiplayer is not supported yet. As a client you will not see Regolith machine state (tooltips, lamps, levers, gauges); the host's machines still work. | none |
| RegolithMultiplayerNoticeHost | Regolith: multiplayer is not supported yet. Regolith machines run on the host, but clients cannot see their state (tooltips, lamps, levers, gauges). | none |

## Patches/AcidBoilerPatches.cs

| key | English | placeholders |
|---|---|---|
| RegolithAcidCoolBoiling | Cooling: boiling {0:0.#} g/s of water, taking {1:0.#} kW off the bed. | {0} = r.MolPerSecond * 18f; {1} = r.Watts / 1000f |
| RegolithAcidCoolNoWater | No cooling: no water on the liquid inlet. The bed will overheat and the conversion falls. | none |
| RegolithAcidCoolSteamBlocked | No cooling: the steam line is full. Let the steam out (the gas port beside the outlet) or the bed will overheat. | none |
| RegolithAcidCoolNoLines | No cooling: connect water (liquid inlet) and a steam pipe (gas port beside the outlet). | none |
| RegolithAcidCoolIdle | Cooling idle: it takes heat only above {0:0} K (the dial, kept within 700 to 780 K), or the machine is switched off. | {0} = CoolingHold.Setting(...) |
| RegolithKrollFeed | Feed: {0:0.#} g/s of liquid tetrachloride. | {0} = r.FeedMol * 189.68f |
| RegolithKrollNoFeed | Feed: no liquid tetrachloride on the liquid inlet. | none |
| RegolithKrollNoJacketLines | \nNo cooling: argon or helium in (gas inlet) and the hot gas port (beside the outlet) must both be piped. | none |
| RegolithKrollJacket | \nJacket: {2} {0:0.#} mol/s taking {1:0.#} kW off the bed. | {0} = r.CoolantMol; {1} = r.JacketWatts / 1000f; {2} = the coolant's name |
| RegolithKrollJacketIdle | \nJacket idle: it takes heat only above {0:0} K (the dial, kept within 1,050 to 1,300 K), and needs argon or helium on the inlet and the machine switched on. Without that flow a running reduction overheats and stalls above 1,400 K. | {0} = CoolingHold.Setting(...) |
| RegolithKrollStageBaking | \nStage: vacuum bake {0:0} / {1:0} s. Sponge is held until the chamber has been above {2:0} K and under {3:0.#} kPa for that long (pump the gas outlet down). | {0} = held; {1} = KilnTuning.BakeSeconds; {2} = KilnTuning.BakeKelvin; {3} = KilnTuning.BakeKPa |
| RegolithKrollStageMelting | \nStage: melting the sponge with the electrodes ({0:0} kW, {1:0} g/s). Keep the vacuum. | {0} = KilnTuning.MeltWatts / 1000f; {1} = KilnTuning.MeltItemsPerSecond * 100f |
| RegolithKrollStageVacuumLost | \nStage: melt paused, vacuum lost (above {0:0.#} kPa). Pump the gas outlet down. | {0} = KilnTuning.BakeKPa * 1.5f |
| RegolithKrollStageCasting | \nStage: casting an ingot. | none |
| RegolithKrollStageReducing | \nStage: reducing (no sponge waiting). | none |
| RegolithKrollStageIdle | \nStage: idle. | none |

## Patches/AirSeparatorPatches.cs

| key | English | placeholders |
|---|---|---|
| RegolithAirSepWasteFull | The waste line is full: pipe it to somewhere that takes the gas. | none |
| RegolithAirSepFilteredFull | The filtered line is full. | none |
| RegolithAirSepNoFilter | No gas filter fitted. | none |
| RegolithAirSepNoAir | No air to draw. | none |
| RegolithAirSepDrawingOutside | Outside air: drawing {0:0.###} mol per tick, the filters caught {1:0.#####} mol. | {0} = drawn; {1} = caughtMol |
| RegolithAirSepDrawingRoom | Room air: drawing {0:0.###} mol per tick, the filters caught {1:0.#####} mol. | {0} = drawn; {1} = caughtMol |
| RegolithAirSepDescribe | Trace Gas Capture: draws the air in front of it through an intake vent and runs it through the fitted gas filters; what they catch leaves by the filtered port, the rest by the waste port. | none |
| RegolithCommonSwitchedOff | Switched off. | none |
| RegolithAirSepConnectOutlets | Connect the filtered outlet and the waste outlet. | none |
| RegolithCommonNoPower | No power. | none |

## Patches/AutolatheExtras.cs

| key | English | placeholders |
|---|---|---|
| RegolithAutolatheNeed | <color={0}>{1:0.#} g</color>/<color=yellow>{2:0.#} g</color> <color=#B566FF>{3}</color>\n | {0} = have + 1e-4f >= n.Value ? "yellow" : "red"; {1} = have; {2} = n.Value; {3} = name |
| RegolithAutolatheStored | <color=#B566FF>{0}</color> <color=yellow>{1:0.#} g</color>\n | {0} = name; {1} = kv.Value |

## Patches/BusBarPatches.cs

| key | English | placeholders |
|---|---|---|
| RegolithBusBarMissing | No bus bar fitted: the cell will not run. Fit a Bus Bar in the port. | none |
| RegolithBusBarWornOut | Bus bar worn out: the cell has stopped. Swap it for a new one (the worn one can be recycled). | none |
| RegolithBusBarConditionExtra | Bus bar {0:0} %: the cell uses {1:0} % more energy as it wears. | {0} = s.BusCondition * 100f; {1} = extra |
| RegolithBusBarCondition | Bus bar {0:0} %. | {0} = s.BusCondition * 100f |

## Patches/CastSeepage.cs

| key | English | placeholders |
|---|---|---|
| RegolithSeepageSealed | Sealed by plaster cladding: no gas seeps through. | none |
| RegolithSeepageLeaks | Not airtight: gas seeps through at about {0:0.##} mol a minute at this pressure difference ({1:0} kPa). Plaster cladding on its face seals it. | {0} = s.MolPerMinute; {1} = s.DeltaKPa |

## Patches/CladdingBackingPatch.cs

| key | English | placeholders |
|---|---|---|
| RegolithCladdingDoubled | This face already has plaster cladding | none |
| RegolithCladdingNeedsBacking | Plaster cladding needs a concrete or marscrete surface behind it | none |

## Patches/CrusherPatches.cs

| key | English | placeholders |
|---|---|---|
| RegolithCrusherAdditive | Cement additive (gypsum or anhydrite) {0:0.#} / {1:0}   Waiting to leave {2:0.#} | {0} = stock; {1} = RockCrusher.GypsumCap; {2} = RockCrusher.Backlog(__instance) |
| RegolithCrusherClinkerUnground | \nClinker passes through unground until you feed it some gypsum or anhydrite (1 per 19 clinker). | none |
| RegolithCrusherWaitingToLeave | \nWaiting to leave: {0} | {0} = leaving |
| RegolithCrusherWorkingOn | Working on {0}\n | {0} = occupant.ToTooltip() |

## Patches/CrystalliserPatches.cs

| key | English | placeholders |
|---|---|---|
| RegolithCrystalliserBrineOf | {0} brine {1:0.#} L | {0} = RegolithText.NameOf(b.Salt); {1} = s.Stored[b.Key] * b.LitresPerBrine |
| RegolithCrystalliserBrineStoredWith | Brine stored {0:0.#} / {1:0} L ({2}) | {0} = s.StoredLitres; {1} = CrystalliserTuning.StoreLitres; {2} = string.Join(", ", brines) |
| RegolithCrystalliserBrineStored | Brine stored {0:0.#} / {1:0} L | {0} = s.StoredLitres; {1} = CrystalliserTuning.StoreLitres |
| RegolithCrystalliserSaltForming | \nSalt forming: {0} (an item leaves at 1) | {0} = salts |
| RegolithCrystalliserSteamLimit | \nSteam limit {0:0} kPa (wheel) | {0} = Crystalliser.SteamLimitKPa(chamber) |
| RegolithCrystalliserLeverOpenLong | \nLever open: boiling paused. Close it to carry on. | none |
| RegolithCrystalliserNoneYet | none yet | none |
| RegolithCrystalliserGaugeTitle | Brine level | none |
| RegolithCrystalliserGaugeText | Brine in the chamber <color=yellow>{0:0.#} L</color> of {1:0} L ({2:0}%)\nNeedle at the bottom: empty. At the top: full.\nSalt forming: <color=yellow>{3}</color> (an item leaves at 1)\n{4} | {0} = litres; {1} = full; {2} = Mathf.Clamp01(litres / full) * 100f; {3} = salt; {4} = __instance.IsOpen ? Loc.T("RegolithCrystalliserLeverOpen", "Lever o... |
| RegolithCrystalliserLeverOpen | Lever open: boiling paused | none |
| RegolithCrystalliserBoiling | Boiling | none |
| RegolithCrystalliserOff | Off | none |
| RegolithCrystalliserLimitDefault | Steam pressure limit <color=yellow>{0:0} kPa</color> (the default; the wheel has not been set) | {0} = limit |
| RegolithCrystalliserLimit | Steam pressure limit <color=yellow>{0:0} kPa</color> | {0} = limit |
| RegolithCrystalliserBoilingStops | Boiling stops while the steam pipe is above this, so the pipe cannot be overfilled. | none |
| RegolithCrystalliserNoSteamPipe | No steam pipe connected: nothing boils. | none |
| RegolithCrystalliserPipeNowOver | Steam pipe now <color=yellow>{0:0} kPa</color>: over the limit, boiling paused | {0} = now |
| RegolithCrystalliserPipeNow | Steam pipe now <color=yellow>{0:0} kPa</color> | {0} = now |

## Patches/ElectricKilnDialPatches.cs

| key | English | placeholders |
|---|---|---|
| RegolithKilnDialTarget | Target temperature {0:0} K ({1:0} C) | {0} = now; {1} = now - 273.15f |
| RegolithKilnDialName | Temperature | none |

## Patches/EmptyLeverPatches.cs

| key | English | placeholders |
|---|---|---|
| RegolithLeverStopEmptying | Stop emptying | none |
| RegolithLeverEmpty | Empty | none |
| RegolithLeverEmptying | Emptying: everything inside is being sent out of the outlet | none |
| RegolithLeverSendsAll | Sends everything inside out of the outlet | none |
| RegolithLeverName | Emptying lever | none |

## Patches/FeedBinHold.cs

| key | English | placeholders |
|---|---|---|
| RegolithFeedBinHeld | In the feed bin: {0}, not taken ({1}). Take it out to feed something else. | {0} = e.Name; {1} = e.Why |

## Patches/GasAbsorberPatches.cs

| key | English | placeholders |
|---|---|---|
| RegolithAbsorberLiquid | Liquid in the column {0:0} % of its volume (the glass reads full at {1:0} %); needs power for its pumps. | {0} = chamber.LiquidVolumeRatio * 100f; {1} = GasAbsorberArt.FullRatio * 100f |

## Patches/KilnPatches.cs

| key | English | placeholders |
|---|---|---|
| RegolithKilnAnotherCatalyst | another catalyst | none |
| RegolithKilnRefuseFuelFull | the fuel store is full | none |
| RegolithKilnRefuseChamberFull | the chamber is full | none |
| RegolithKilnRefuseSpongeEnough | the retort holds enough sponge | none |
| RegolithKilnRefuseOnlyCatalyst | only a catalyst goes in this reactor's bed | none |
| RegolithKilnRefuseBedHolds | the bed holds {0}: empty it with the lever before loading a different catalyst | {0} = heldName |
| RegolithKilnRefuseHoldsEnough | the kiln holds enough of it | none |
| RegolithKilnRefuseNearPressureLimit | the chamber is near its pressure limit | none |
| RegolithKilnIdleKelvinOutside | {0:0} K is outside its {1:0} to {2:0} K | {0} = kelvin; {1} = r.MinKelvin; {2} = r.MaxKelvin |
| RegolithKilnIdleKPaOutside | {0:0} kPa is outside its {1:0} to {2:0} kPa | {0} = kPa; {1} = r.MinKPa; {2} = r.MaxKPa |
| RegolithKilnIdleVesselRating | the vessel is rated {0:0} kPa, it needs {1:0} | {0} = rating; {1} = r.MinRating |
| RegolithKilnIdleGasHeld | {0} ({1:0.###} mol) | {0} = GasLabel(need.Key); {1} = have |
| RegolithKilnIdleNoGas | no {0} in the chamber | {0} = string.Join(Loc.T("RegolithKilnIdleOr", " or "), short_) |
| RegolithKilnIdleOr |  or  | none |
| RegolithKilnIdleRecipeLine |   {0}: {1} | {0} = r.Id.Replace('-', ' '); {1} = why ?? Loc.T("RegolithKilnIdleShouldRun", "should be running; the f... |
| RegolithKilnIdleShouldRun | should be running; the feed may be too thin or arriving slowly | none |
| RegolithKilnIdleHeader | \nIdle: nothing its catalyst bed runs can go ahead:\n{0} | {0} = string.Join("\n", lines) |
| RegolithKilnWarnOverpressure |   OVERPRESSURE | none |
| RegolithKilnWarnOverWorking |   OVER ITS WORKING PRESSURE: the reaction has stopped, vent it before it fails | none |
| RegolithKilnWarnStressed |   stressed | none |
| RegolithKilnPressureBurst | \nPressure {0:0} kPa: works up to {1:0}, fails at {2:0}{3} | {0} = p; {1} = working; {2} = burst; {3} = warn2 |
| RegolithKilnPressureRated | \nPressure {0:0} / {1:0} kPa rated{2} | {0} = p; {1} = working; {2} = warn |
| RegolithKilnErrorNoInlet | \nERROR: nothing is piped to the gas inlet, so the machine will not run. Connect the inlet pipe. | none |
| RegolithKilnErrorInletNotReady | \nERROR: the gas inlet pipe is not ready (the network is still updating). | none |
| RegolithKilnNotPowered | \nNOT POWERED: the heater and pumps want {0:0.#} kW or more. Check the supply and that the cable is rated for it. | {0} = (s.HeaterWatts + s.MeltWatts) / 1000f |
| RegolithKilnElectricHeating | \nElectric heater: target {0:0} K, heating   Reductant carbon {1:0.#} / {2:0}   Charge {3:0.#} / {4:0}   Products waiting {5:0.#} | {0} = s.TargetKelvin > 0f ? s.TargetKelvin : KilnTuning.DefaultTarget(Kil...; {1} = s.Fuel; {2} = KilnTuning.FuelCap; {3} = s.ChargeTotal; {4} = KilnTuning.ChargeCap; {5} = s.PendingTotal |
| RegolithKilnElectric | \nElectric heater: target {0:0} K   Reductant carbon {1:0.#} / {2:0}   Charge {3:0.#} / {4:0}   Products waiting {5:0.#} | {0} = s.TargetKelvin > 0f ? s.TargetKelvin : KilnTuning.DefaultTarget(Kil...; {1} = s.Fuel; {2} = KilnTuning.FuelCap; {3} = s.ChargeTotal; {4} = KilnTuning.ChargeCap; {5} = s.PendingTotal |
| RegolithKilnChamberEmpty | 
Heater idle: there is nothing in the chamber to heat. Pipe gas in, or feed it ice, which melts into the chamber. |  |
| RegolithKilnFuelBurning | \nFuel {0:0.#} / {1:0} (burning)   Charge {2:0.#} / {3:0}   Products waiting {4:0.#} | {0} = s.Fuel; {1} = KilnTuning.FuelCap; {2} = s.ChargeTotal; {3} = KilnTuning.ChargeCap; {4} = s.PendingTotal |
| RegolithKilnFuel | \nFuel {0:0.#} / {1:0}   Charge {2:0.#} / {3:0}   Products waiting {4:0.#} | {0} = s.Fuel; {1} = KilnTuning.FuelCap; {2} = s.ChargeTotal; {3} = KilnTuning.ChargeCap; {4} = s.PendingTotal |
| RegolithKilnAcidMaking | \nMaking sulphuric acid at {0:0.##} mol/s (conversion {1:0} %). It leaves as vapour on the gas output: condense it downstream. | {0} = last.Rate; {1} = last.Conversion * 100f |
| RegolithKilnAcidWarming | \nCatalyst bed warming: {0:0} / 700 K. | {0} = bed |
| RegolithKilnAcidTooHot | \nBed too hot for the catalyst: {0:0} K (it works at 700 to 780 K). | {0} = bed |
| RegolithKilnAcidWaiting | \nWaiting for sulphur dioxide, oxygen and steam in the chamber. | none |
| RegolithKilnCatalystFallback | catalyst | none |
| RegolithKilnCatalystEmpty | \nCatalyst bed empty: feed one kind of catalyst into the bin (alumina, nickel, copper, iron, cobalt ore or iron ore, by the reaction you want). | none |
| RegolithKilnCatalystBed | \nCatalyst bed: {0:0.##} {1} (it wears away as gas passes). Runs: {2}. To change reaction, empty the bed with the lever first. | {0} = bedItems; {1} = bedName; {2} = string.Join(", ", ids.Select(r => r.Id.Replace('-', ' '))) |
| RegolithKilnCatReacting | \nReacting at {0:0.##} mol/s. Products leave on the gas output. | {0} = catLast.Rate |
| RegolithKilnCatNothing | \nNothing here uses this catalyst. | none |
| RegolithKilnCatTooCold | \nBed too cold for its reactions: {0:0} K. Warm the incoming gas with a heat exchanger or pipe heater. | {0} = bedTemp |
| RegolithKilnCatTooHot | \nBed too hot for its reactions: {0:0} K. | {0} = bedTemp |
| RegolithKilnCatOverPressure | \nBed over the pressure its reactions run at: {0:0} kPa (at most {1:0}). Vent it before it fails at {2:0} kPa. | {0} = bedKPa; {1} = ids.Max(r => r.MaxKPa); {2} = KilnTuning.RatingFor(__instance) |
| RegolithKilnCatUnderPressure | \nBed under the pressure its reactions need: {0:0} kPa (at least {1:0}). | {0} = bedKPa; {1} = ids.Min(r => r.MinKPa) |
| RegolithKilnReducingSO2 | \nReducing sulphur dioxide to sulphur vapour at {0:0.##} mol/s. It leaves as vapour on the gas output: condense it downstream. | {0} = gasLast.Rate |
| RegolithKilnInTheKiln | \nIn the kiln: {0} | {0} = charge |
| RegolithKilnWaitingToLeave | \nWaiting to leave: {0} | {0} = products |
| RegolithItemFallback | item | none |
| RegolithKilnNeedCooler | {0:0} K or cooler for {1} | {0} = r.MaxKelvin; {1} = r.Id |
| RegolithKilnNeedWarmer | {0:0} K for {1} | {0} = r.MinKelvin; {1} = r.Id |
| RegolithKilnNeedLessKPa | {0:0} kPa or less for {1} | {0} = r.MaxKPa; {1} = r.Id |
| RegolithKilnNeedMoreKPa | {0:0} kPa or more for {1} | {0} = r.MinKPa; {1} = r.Id |
| RegolithKilnNeedReagent | {0} for {1} | {0} = Prefab.Find<Thing>(w.Key)?.DisplayName ?? Loc.T("RegolithKilnReagen...; {1} = r.Id |
| RegolithKilnReagentFallback | a reagent | none |
| RegolithKilnNoFluxBath | \nNo {0} in the bath: running at {1:0} % speed. | {0} = Prefab.Find<Thing>(f.Key)?.DisplayName ?? Loc.T("RegolithKilnFluxFa...; {1} = r.FluxRate * 100f |
| RegolithKilnFluxFallback | flux | none |
| RegolithKilnNoFluxChamber | \nNo {0} in the chamber: running at {1:0} % speed. | {0} = Prefab.Find<Thing>(f.Key)?.DisplayName ?? Loc.T("RegolithKilnFluxFa...; {1} = r.FluxRate * 100f |
| RegolithKilnNeedGas | {0} gas for {1} | {0} = g.Key.Split(':').Last(); {1} = r.Id |
| RegolithKilnNeedAtmosphere | {0} at least {1:0.#} times the {2} (and {3:0.#} mol) for {4} | {0} = protective gas; {1} = ratio; {2} = the other gas; {3} = moles; {4} = recipe name |
| RegolithKilnNeedFuel | carbon fuel for {0} | {0} = r.Id |
| RegolithKilnWaitingFor | \n{0} waiting for: {1} | {0} = name; {1} = string.Join("; ", reasons) |

## Patches/LeachTankPatches.cs

| key | English | placeholders |
|---|---|---|
| RegolithLeachRefuseTankFull | the tank is full | none |
| RegolithLeachRefuseNoReaction | it does not dissolve or set | none |
| RegolithLeachCharge | Charge {0:0.#} / {1:0} items | {0} = total; {1} = LeachTankTuning.ChargeCap |
| RegolithLeachDissolving | \nDissolving into brine: {0} | {0} = d |
| RegolithLeachSettingGypsum | \nSetting to gypsum: {0} | {0} = h |
| RegolithLeachLeaching | \nLeaching (hydrochloric or sulphuric acid, or water for black ash): {0} | {0} = lc |
| RegolithLeachEmpty | \nEmpty. Feed salt (halite, epsomite, perchlorate) to make brine, black ash with water for soda solution, anhydrite or plaster to make gypsum, or calcined clay or anorthite with hydrochloric acid on the inlet to leach aluminium. | none |
| RegolithLeachWaitingToLeave | \nWaiting to leave: {0} | {0} = leaving |
| RegolithLeachNoWaterPipe | No water pipe on the inlet. | none |
| RegolithLeachNoBrinePipe | No brine pipe on the outlet. | none |
| RegolithLeachWaitingForWater | Waiting for water on the inlet. | none |
| RegolithLeachBrinePipeFull | Brine pipe is full: nothing dissolves until it drains. | none |

## Patches/LeadAcidBattery.cs

| key | English | placeholders |
|---|---|---|
| RegolithLeadAcidBank | Lead-acid bank: {0:0.#} / {1:0.#} mol sulphuric acid ({2:0} %). | {0} = have; {1} = LeadAcidTuning.AcidMoles; {2} = fraction * 100f |
| RegolithLeadAcidEmptying | \nEmptying: the acid is being pumped back out of the liquid port. | none |
| RegolithLeadAcidNoAcid | \nNo acid: it does not work until it is at least {0:0} % full. Pipe sulphuric acid to the liquid port. | {0} = LeadAcidTuning.MinFraction * 100f |
| RegolithLeadAcidCapacity | \nIts capacity is {0:0} % of a Station Battery's, scaled by the acid it holds. Pull the emptying lever to drain it through the liquid port before taking it apart. | {0} = LeadAcidTuning.CapacityFraction * 100f * fraction |

## Patches/MagneticSeparatorPatches.cs

| key | English | placeholders |
|---|---|---|
| RegolithMagSepIronOnly | pulling iron ore only | none |
| RegolithMagSepIlmeniteIron | pulling ilmenite and iron ore | none |
| RegolithMagSepSilicates | pulling ilmenite and iron ore, with silicate grains dragged along | none |
| RegolithMagSepField | Field {0:0} %: {1}. | {0} = field; {1} = MagneticSeparator.Describe(field) |
| RegolithMagSepWaitingToLeave | \nWaiting to leave: {0} | {0} = leaving |
| RegolithMagSepEmpty | \nEmpty. Feed tailings, sand or gravel: the magnetic fraction leaves by the front outlet, the rest by the rear one. | none |
| RegolithMagSepBackedUp | \nOutputs backed up: it takes no more until they clear. | none |
| RegolithCommonNoPowerLine | \nNo power. | none |

## Patches/MarscreteHeat.cs

| key | English | placeholders |
|---|---|---|
| RegolithMarscreteMelted | Too hot ({0:0} C): the sulphur binder has melted and the piece is giving way. | {0} = h.Hottest - 273.15f |
| RegolithMarscreteSoftening | Hot ({0:0} C): the sulphur binder is softening, so its pressure rating is falling. Sulphur melts at 115 C. | {0} = h.Hottest - 273.15f |

## Patches/MiningPatches.cs

| key | English | placeholders |
|---|---|---|
| RegolithMiningBlockedTitle | Mining blocked | none |
| RegolithMiningBlockedText | Strict mining is on: you need a Dirt Canister or Soil Can with room. | none |

## Patches/PrecastPatches.cs

| key | English | placeholders |
|---|---|---|
| RegolithPrecastRefuseMouldFitted | this mould is already fitted | none |
| RegolithPrecastRefuseStoreFull | its store is full | none |
| RegolithPrecastRefuseNoRecipe | no recipe uses it | none |
| RegolithPrecastNoMould | No mould fitted: put a mould on the chute, or choose a product by logic (Setting 1 and up). | none |
| RegolithPrecastProductByLogic | Product chosen by logic (Setting {0}) | {0} = s.Selected |
| RegolithPrecastMould | Mould: {0} | {0} = Prefab.Find<Thing>(Animator.StringToHash(s.Mould ?? ""))?.DisplayNa... |
| RegolithPrecastMaking | Making: {0}   ({1}) | {0} = ProductName(current); {1} = source |
| RegolithPrecastCuringHeatedAccelerated | \nCuring {0:0} s (heated) (accelerated) | {0} = s.JobLeft |
| RegolithPrecastCuringHeated | \nCuring {0:0} s (heated) | {0} = s.JobLeft |
| RegolithPrecastCuringAccelerated | \nCuring {0:0} s (accelerated) | {0} = s.JobLeft |
| RegolithPrecastCuring | \nCuring {0:0} s | {0} = s.JobLeft |
| RegolithPrecastGivingOff | \nGiving off into the room: {0} | {0} = string.Join(", ", new[] { s.JobSulphurDioxide > 0f ? Loc.T("Regolit... |
| RegolithPrecastGasSulphurDioxide | sulphur dioxide | none |
| RegolithPrecastGasHydrogenSulphide | hydrogen sulphide | none |
| RegolithPrecastGasWaterVapour | water vapour | none |
| RegolithPrecastGasHeat | heat | none |
| RegolithPrecastIngredientsHeader | \nIngredients (held / needed): | none |
| RegolithPrecastIngredientLine | {0} {1:0.#}/{2:0.#} | {0} = Name(i.Key); {1} = have; {2} = i.Value |
| RegolithPrecastWaterLine | Water {0:0.#}/{1:0} mol | {0} = haveWater; {1} = variant.Water |
| RegolithPrecastOptional | optional {0} | {0} = string.Join(", ", variant.Accelerator.Select(a => Loc.T("RegolithPr... |
| RegolithCo2RackLoad | Load Lithium Hydroxide | Co2RackPatches.cs |
| RegolithCo2RackFull | The rack is full | Co2RackPatches.cs |
| RegolithCo2RackCharge | Lithium Hydroxide: {0:0.#} of {1:0} | Co2RackPatches.cs |
| RegolithCo2RackOutside | \nNot in a sealed room: it does nothing here. | Co2RackPatches.cs |
| RegolithCo2RackRate | \nCO2 here: {0:0.##} kPa. Taking {1:0.#} mol an hour. | Co2RackPatches.cs |
| RegolithCo2RackEmpty | \nUse Lithium Hydroxide on it to load it. | Co2RackPatches.cs |
| RegolithPrecastAlternative | or else {0} | {0} = the second accelerator line(s), as RegolithPrecastAcceleratorLine |
| RegolithPrecastFastSetWeaker |  (fast-set: holds less pressure) | after the second accelerator when it makes fast-set walls or windows |
| RegolithPrecastAcceleratorLine | {0} {1:0.##}/{2:0.##} (cure {3} % as long) | {0} = Name(a.Key); {1} = s.Ingredients.TryGetValue(a.Key, out var ha) ? ha : 0f; {2} = a.Value; {3} = (int)(variant.Acceleration * 100f) |
| RegolithPrecastVariantLine | \n  {0}{1}: {2}{3} | {0} = complete ? Loc.T("RegolithPrecastReadyTag", "[ready] ") : ""; {1} = variant.Name; {2} = string.Join(", ", parts); {3} = variant.Heated ? Loc.T("RegolithPrecastHeatedCureTag", " (heated cu... |
| RegolithPrecastReadyTag | [ready]  | none |
| RegolithPrecastHeatedCureTag |  (heated cure) | none |
| RegolithPrecastStored | \nStored: {0} | {0} = string.Join(", ", s.Ingredients.Where(i => i.Value >= 0.05f).Select... |
| RegolithPrecastIngredientStored | {0} {1:0.#} | {0} = Name(i.Key); {1} = i.Value |
| RegolithPrecastWaitingToLeave | \nWaiting to leave: {0} | {0} = RegolithText.List(s.Pending) |
| RegolithPrecastAirWaitsHot | \nA batch waits: the air here is {0:0.##} kPa and the molten sulphur would sublime away. It needs at least {1:0.##} kPa. | {0} = s.AirKPa; {1} = s.AirNeedKPa |
| RegolithPrecastAirWaitsWet | \nA batch waits: the air here is {0:0.##} kPa and the water would boil off. It needs at least {1:0.##} kPa. | {0} = s.AirKPa; {1} = s.AirNeedKPa |
| RegolithPrecastFeedBinRefused | \nIn the feed bin: {0}, not taken ({1}). Take it out to feed something else. | {0} = s.RefusedName; {1} = s.RefusedWhy ?? Loc.T("RegolithPrecastRefuseCannotUse", "it cannot ... |
| RegolithPrecastRefuseCannotUse | it cannot be used | none |
| RegolithPrecastProductSlab | Slab (wall panel) | none |
| RegolithPrecastProductRamp | Ramp | none |
| RegolithPrecastProductBlock | Block (1x1 foundation) | none |
| RegolithPrecastProductFoundation | Foundation {0} | {0} = id.Substring(6) |
| RegolithPrecastSulphurMol | Sulphur (mol) | none |
| RegolithPrecastWaterMol | Water (mol) | none |

## Patches/RegolithText.cs

| key | English | placeholders |
|---|---|---|
| RegolithTrommelWaitingToLeave | Waiting to leave: {0} | {0} = leaving |
| RegolithTrommelEmpty | Empty. Feed it soil cans or soil bags: sand leaves by the front outlet, gravel and the rest by the rear one. | none |
| RegolithTrommelBackedUp | \nOutputs backed up: it takes no more until they clear. | none |

## Patches/SeparatorDialPatches.cs

| key | English | placeholders |
|---|---|---|
| RegolithSepDialField | Field {0:0} %: {1} | {0} = now; {1} = MagneticSeparator.Describe(now) |
| RegolithSepDialName | Field strength | none |

## Patches/SiloControls.cs

| key | English | placeholders |
|---|---|---|
| RegolithSiloDischarge | Discharge | none |
| RegolithSiloNothingToDischarge | Empty: there is nothing to discharge | none |
| RegolithSiloSendsStack | Sends one stack ({0}) out of the outlet | {0} = Mathf.Min(stack, Mathf.RoundToInt(items)) |
| RegolithSiloButtonName | Discharge button | none |

## Patches/SiloPatches.cs

| key | English | placeholders |
|---|---|---|
| RegolithSiloName | Silo | none |
| RegolithHopperName | Bulk Hopper | none |
| RegolithSiloEmpty | {0}: empty (capacity {1:0} items). Feed cement, plaster, pozzolan, magnesia, alumina, sand, gravel, quicklime or clinker; it keeps to the first one until it is empty. | {0} = name; {1} = cap |
| RegolithSiloHolds | {0}: {1}, {2:0.#} / {3:0} items ({4:0} % full, about {5:0.#} kg). It takes only {1} until it is empty. | {0} = name; {1} = RegolithText.NameOf(s.Material); {2} = s.Items; {3} = cap; {4} = s.Items / cap * 100f; {5} = s.Items * 100f / 1000f |
| RegolithSiloDischarging | \nDischarging: {0:0.#} items still to send. | {0} = s.Request |
| RegolithCommonSwitchedOffLine | \nSwitched off. | none |
| RegolithSiloRefuseNotAccepted | a silo takes only cement, plaster, pozzolan, magnesia, alumina, sand, gravel, quicklime or clinker | none |
| RegolithSiloRefusedHolds | {0} (it holds {1}) | {0} = occupant.DisplayName; {1} = RegolithText.NameOf(s.Material) |
| RegolithSiloRefuseHoldsOther | it holds {0} and takes only that until it is empty | {0} = RegolithText.NameOf(s.Material) |
| RegolithSiloRefuseFull | it is full | none |

## Patches/SpoilTipPatches.cs

| key | English | placeholders |
|---|---|---|
| RegolithSpoilTipTripped | TRIPPED: the heap has reached the outlet. Dig it away, then unlock the tip. | none |
| RegolithSpoilTipItemsPerVoxel | {0:0} items fill one voxel | {0} = Spoil.ItemsPerVoxel |

## Patches/VeinRenderPatches.cs

| key | English | placeholders |
|---|---|---|
| RegolithNativeSulphurVein | Native Sulphur | none |

## Patches/PaddleDryerPatches.cs

| key | English | placeholders |
|---|---|---|
| RegolithDryerRefuseNotWet | it is not a wet precipitate or a filter cake | none |
| RegolithDryerRefuseFull | the dryer is full | none |
| RegolithDryerStore | Store {0:0.#} / {1:0} items | {0}, {1} |
| RegolithDryerDrying | \nTo dry: {0} | {0} |
| RegolithDryerEmpty | \nEmpty. Feed wet precipitate or filter cake on the chute or in the bin. | none |
| RegolithDryerWaitingToLeave | \nWaiting to leave: {0} | {0} |
| RegolithDryerElementOn | \nElement on ({0:0.#} kW at most) | {0} |
| RegolithDryerElementOff | \nElement off | none |
| RegolithDryerHeat | \nHeat: gas pipe {0:0.#} kW, liquid pipe {1:0.#} kW, element {2:0.#} kW | {0}, {1}, {2} |
| RegolithDryerVented | \nNo vapour pipe: the steam goes into the surroundings. | none |
| RegolithDryerVapourFull | \nThe vapour pipe is over {0:0} kPa: nothing dries until it is let out. | {0} |
| RegolithDryerNoHeat | \nNo heat: put something hotter than {0:0} K on a heat port, or switch the element on. | {0} |
| RegolithDryerElementSwitchOff | Element off | none |
| RegolithDryerElementSwitchOn | Element on | none |
| RegolithDryerElementIsOn | The element is on: it dries when the heat pipes give too little ({0:0.#} kW at most) | {0} |
| RegolithDryerElementIsOff | The element is off: only the heat pipes dry | none |
| RegolithDryerElementName | Element button | none |
| RegolithTraderMinerals1 | Rock Bottom Prices | none |
| RegolithTraderMinerals2 | Regolith Rovers | none |
| RegolithTraderMinerals3 | Gneiss to See You | none |
| RegolithTraderMinerals4 | Schist Happens | none |
| RegolithTraderChemicals1 | Orbital Oxides | none |
| RegolithTraderChemicals2 | Cosmic Catalysts | none |
| RegolithTraderChemicals3 | Precipitate Partners | none |
| RegolithTraderChemicals4 | Na Na Na Supplies | none |
| RegolithTraderMetals1 | Titanium Traders | none |
| RegolithTraderMetals2 | Light Metal Logistics | none |
| RegolithTraderMetals3 | Kroll With It | none |
| RegolithTraderMetals4 | Alumi-Nation | none |
