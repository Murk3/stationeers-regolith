using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Murk.Regolith.Patches;
using Newtonsoft.Json;
using Trading;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// The Regolith traders, and the game's per-item TradeValue on everything they price. Read from
    /// Regolith/Recipes/trade.json, which Tools/make_trade.py writes. Gases and liquids are not here: their prices are in the
    /// GasCore definitions, and GasCore builds its own traders from them.
    ///
    /// Each trader puts its listings into offersPerVisit random pools for buying and as many for selling; the game picks one
    /// listing from each pool when the trader arrives, so a visit shows a selection.
    /// </summary>
    internal static class Traders
    {
        private class File_
        {
            [JsonProperty("offersPerVisit")] public int OffersPerVisit = 15;
            [JsonProperty("slots")] public List<string> Slots = new List<string>();
            [JsonProperty("traders")] public List<TraderDef> All = new List<TraderDef>();
        }

        private class TraderDef
        {
            [JsonProperty("id")] public string Id;
            [JsonProperty("slots")] public List<string> Slots; // null: the file's slots
            [JsonProperty("weight")] public float Weight = 1f; // how often it is picked for a slot, against 1 for any other trader
            [JsonProperty("items")] public List<ItemDef> Items = new List<ItemDef>();
        }

        private class ItemDef
        {
            [JsonProperty("prefab")] public string Prefab;
            [JsonProperty("sell")] public float Sell;
            [JsonProperty("buy")] public float Buy;
            [JsonProperty("sells")] public bool Sells;
            [JsonProperty("min")] public int Min = 1;
            [JsonProperty("max")] public int Max = 1;
            [JsonProperty("bulk")] public bool Bulk;
            [JsonProperty("buys")] public bool Buys = true;
            [JsonProperty("pool")] public int? Pool; // for sale from a pool of its own, shared only with the items of the same number
            [JsonProperty("buyPool")] public int? BuyPool; // the same for what the trader buys
        }

        private const int BuyPools = 1000, SellPools = 2000, OwnSellPools = 3000, OwnBuyPools = 4000;

        /// <summary>Selection weights of the traders that have one, by id hash (Patches/TraderWeights.cs).</summary>
        internal static readonly Dictionary<int, float> Weights = new Dictionary<int, float>();
        private static string _path;

        public static void Arm(string modRoot)
        {
            _path = Path.Combine(modRoot, "Regolith", "Recipes", "trade.json");
            WorldManager.OnGameDataLoaded += Install;
        }

        /// <summary>The names a trader can arrive under; the game picks one at random, as it does for its own.</summary>
        private static string[] NamesOf(string id)
        {
            switch (id)
            {
                case "RegolithMineralsTrader": return new[]
                {
                    Loc.T("RegolithTraderMinerals1", "Rock Bottom Prices"),
                    Loc.T("RegolithTraderMinerals2", "Regolith Rovers"),
                    Loc.T("RegolithTraderMinerals3", "Gneiss to See You"),
                    Loc.T("RegolithTraderMinerals4", "Schist Happens"),
                };
                case "RegolithChemicalsTrader": return new[]
                {
                    Loc.T("RegolithTraderChemicals1", "Orbital Oxides"),
                    Loc.T("RegolithTraderChemicals2", "Cosmic Catalysts"),
                    Loc.T("RegolithTraderChemicals3", "Precipitate Partners"),
                    Loc.T("RegolithTraderChemicals4", "Na Na Na Supplies"),
                };
                case "RegolithMetalsTrader": return new[]
                {
                    Loc.T("RegolithTraderMetals1", "Titanium Traders"),
                    Loc.T("RegolithTraderMetals2", "Light Metal Logistics"),
                    Loc.T("RegolithTraderMetals3", "Kroll With It"),
                    Loc.T("RegolithTraderMetals4", "Alumi-Nation"),
                };
                case "RegolithExoticsTrader": return new[]
                {
                    Loc.T("RegolithTraderExotics1", "Periodically Posh"),
                    Loc.T("RegolithTraderExotics2", "Ti Another Day"),
                    Loc.T("RegolithTraderExotics3", "Vanadium & Vine"),
                    Loc.T("RegolithTraderExotics4", "Rare Earnest"),
                };
                case "RegolithConsumablesTrader": return new[]
                {
                    Loc.T("RegolithTraderConsumables1", "Salt of the Earth"),
                    Loc.T("RegolithTraderConsumables2", "NPK Express"),
                    Loc.T("RegolithTraderConsumables3", "Breathe Easy"),
                    Loc.T("RegolithTraderConsumables4", "The Refillery"),
                };
                case "RegolithAggregatesTrader": return new[]
                {
                    Loc.T("RegolithTraderAggregates1", "Take It for Granite"),
                    Loc.T("RegolithTraderAggregates2", "Sand and Deliver"),
                    Loc.T("RegolithTraderAggregates3", "Gravel Travel"),
                    Loc.T("RegolithTraderAggregates4", "Grit Expectations"),
                };
                default: return new[] { id };
            }
        }

        /// <summary>Puts the Stones that world mods add (a "stone" block in a profile) on the Aggregates trader, shared out over the offers the eight built-in ones use.</summary>
        private static void AddWorldStones(File_ file)
        {
            var aggregates = file.All.FirstOrDefault(t => t.Id == "RegolithAggregatesTrader");
            if (aggregates == null) return;
            var pays = new Dictionary<string, float>();
            foreach (var t in file.All) foreach (var i in t.Items) if (i.Buys && !pays.ContainsKey(i.Prefab)) pays[i.Prefab] = i.Buy;
            var added = Murk.Regolith.Mining.WorldStones.FromProfiles();
            for (int n = 0; n < added.Count; n++)
            {
                var stone = added[n];
                float workedOut = Murk.Regolith.Mining.WorldStones.WorkedOutPrice(stone.Profile.Default, item => pays.TryGetValue(item, out var v) ? v : (float?)null);
                float? asked = stone.Profile.Stone.Price;
                float price = asked.HasValue && asked.Value > 0f && !float.IsInfinity(asked.Value) ? asked.Value : workedOut;
                aggregates.Items.Add(new ItemDef { Prefab = stone.Item, Sell = price, Buy = (float)Math.Round(price * 0.8f, 2), Sells = true, Buys = true, Min = 200, Max = 200, Bulk = true, Pool = n % 4, BuyPool = n % 3 });
                Plugin.Log.LogInfo($"[Regolith] {stone.Profile.Stone.Name} ({stone.Item}, world '{stone.Profile.World}'): traders sell it at {price:0.##}; the price worked out from what it crushes into is {workedOut:0.##}.");
            }
        }

        private static void Install()
        {
            try
            {
                var file = JsonConvert.DeserializeObject<File_>(File.ReadAllText(_path));
                AddWorldStones(file);
                StoneImportPrice.Clear();
                var ids = new HashSet<string>(file.All.Select(t => t.Id));
                TraderData.AllTraderData.RemoveAll(t => t != null && ids.Contains(t.Id)); // game data can load more than once

                int added = 0, sells = 0, buys = 0;
                var valued = new HashSet<string>(); // an item can be listed by more than one trader
                var missing = new List<string>();
                foreach (var def in file.All)
                {
                    var trader = new TraderData { Id = def.Id };
                    if (def.Weight != 1f) Weights[UnityEngine.Animator.StringToHash(def.Id)] = def.Weight;
                    foreach (var name in NamesOf(def.Id)) trader.Names.Add(new LocalizedStringReference(name));
                    foreach (var slot in def.Slots ?? file.Slots) trader.SlotTypes.Add(new SlotIdReference { SlotId = slot });

                    var found = new List<ItemDef>();
                    foreach (var item in def.Items)
                    {
                        var prefab = Prefab.Find<DynamicThing>(item.Prefab);
                        if (prefab == null) { missing.Add(item.Prefab); continue; }
                        prefab.TradeValue = item.Sell; // vanilla trading does not read this; other mods' traders may
                        valued.Add(item.Prefab);
                        found.Add(item);
                    }
                    if (found.Count == 0) continue;

                    var wanted = found.Where(i => i.Buys).ToList();
                    var forSale = found.Where(i => i.Sells).OrderBy(i => i.Pool.HasValue).ToList(); // stable: the shared pools first, in file order
                    int shared = forSale.Count(i => !i.Pool.HasValue);
                    int buyPools = Math.Min(file.OffersPerVisit, wanted.Count), sellPools = Math.Min(file.OffersPerVisit, shared);
                    for (int i = 0; i < wanted.Count; i++)
                        trader.BuyData.Add(new BuyData
                        {
                            Value = wanted[i].Buy,
                            Required = new StockData { Min = wanted[i].Min, Max = wanted[i].Max, Bulk = wanted[i].Bulk },
                            BuyingItem = new BuyItem { PrefabName = wanted[i].Prefab },
                            ItemPoolData = new RandomPoolData { Index = wanted[i].BuyPool.HasValue ? OwnBuyPools + wanted[i].BuyPool.Value : BuyPools + i % buyPools },
                        });
                    for (int i = 0; i < forSale.Count; i++)
                    {
                        var listing = new SellData
                        {
                            Value = forSale[i].Sell,
                            Stock = new StockData { Min = forSale[i].Min, Max = forSale[i].Max, Bulk = forSale[i].Bulk },
                            SellingItem = new SellItem { PrefabName = forSale[i].Prefab },
                            ItemPoolData = new RandomPoolData { Index = forSale[i].Pool.HasValue ? OwnSellPools + forSale[i].Pool.Value : SellPools + i % sellPools },
                        };
                        trader.SellData.Add(listing);
                        StoneImportPrice.Note(listing, forSale[i].Prefab);
                    }

                    trader.Initialize(null);
                    trader.Validate(); // the game has already validated its own traders by now; this is what puts the buying listings into their pools
                    added++; buys += trader.BuyData.Count; sells += trader.SellData.Count;
                }
                Plugin.Log.LogInfo($"[Regolith] Traders: {added} added, {sells} listings for sale and {buys} they buy; trade value set on {valued.Count} items.");
                if (missing.Count > 0) Plugin.Log.LogWarning($"[Regolith] Traders: {missing.Count} priced items are not in the game and were left out: {string.Join(", ", missing)}");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("[Regolith] Traders not added: " + e);
            }
        }
    }
}
