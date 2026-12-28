using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Murk.Regolith.Mining;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Logic (IC10, logic readers and writers) for the Regolith machines. Each machine is a copy of a vanilla body that already
    /// exposes the standard device readouts (power, on, error, import and export counts and so on); this adds the machine's own
    /// state using existing LogicType values, so no IC10 changes are needed:
    ///   Rock Crusher   Quantity = items waiting to leave, Reagents = gypsum/anhydrite additive held.
    ///   Trommel        Quantity = items waiting to leave.
    ///   Basic Kiln     Fuel, Combustion, Reagents, CompletionRatio, Stress (see KilnLogic).
    ///   Leach Tank     Reagents = items waiting to dissolve or hydrate, Quantity = products waiting to leave.
    ///   Belt Filter    Reagents = wet items waiting to be washed, Quantity = cakes waiting to leave.
    ///   Crystalliser   Quantity = salt waiting to drop, VolumeOfLiquid = brine held in litres.
    ///   Precast Plant  Setting (read/write) = product: 0 uses the fitted mould, 1.. picks a recipe in precast.json order (no mould
    ///                  needed); Reagents = ingredient items held, Quantity = kits waiting to leave, CompletionRatio and Progress = batch curing
    ///                  0..1, Idle = 1 when no batch is running.
    /// </summary>
    internal static class RegolithLogic
    {
        private static readonly HashSet<MethodBase> Patched = new HashSet<MethodBase>();

        public static void Install(Harmony harmony)
        {
            var bodies = new[] { typeof(Recycler), typeof(Sorter), typeof(WaterPurifier), typeof(EvaporationChamber), typeof(AdvancedFurnace), typeof(Furnace), typeof(ChuteOutlet) };
            foreach (var type in bodies)
            {
                Hook(harmony, type, "CanLogicRead", nameof(CanReadPostfix));
                Hook(harmony, type, "GetLogicValue", nameof(GetPostfix));
                Hook(harmony, type, "CanLogicWrite", nameof(CanWritePostfix));
                Hook(harmony, type, "SetLogicValue", nameof(SetPostfix));
                HookPrefix(harmony, type, "SetLogicValue", nameof(SetPrefix));
            }
            Plugin.Log.LogInfo($"[Regolith] Logic readouts installed on {Patched.Count} methods.");
        }

        /// <summary>Patch the nearest declaration of the method at or above the type (a body class may only inherit it).</summary>
        private static void Hook(Harmony harmony, Type type, string name, string postfix)
        {
            for (var t = type; t != null; t = t.BaseType)
            {
                var method = t.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (method == null) continue;
                if (Patched.Add(method))
                    harmony.Patch(method, postfix: new HarmonyMethod(typeof(RegolithLogic).GetMethod(postfix, BindingFlags.Static | BindingFlags.NonPublic)));
                return;
            }
        }

        private static void HookPrefix(Harmony harmony, Type type, string name, string prefix)
        {
            for (var t = type; t != null; t = t.BaseType)
            {
                var method = t.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (method == null) continue;
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(RegolithLogic).GetMethod(prefix, BindingFlags.Static | BindingFlags.NonPublic)));
                return;
            }
        }

        // ---- what each machine reports ----

        private static bool TryRead(object machine, LogicType type, out double value)
        {
            value = 0;
            var thing = machine as Thing;
            if (thing == null) return false;

            // Open: 1 while the machine is emptying itself (it goes back to 0 when empty). A Spoil Tip reads 1 while it is taking material
            // and 0 once the heap has reached the outlet and it has tripped.
            if (type == LogicType.Open)
            {
                if (SpoilTip.Is(thing)) { value = SpoilTip.For(thing).Tripped ? 0 : 1; return true; }
                // InteractOpen: a prefab has no lever yet (the Stationpedia asks prefabs), and IsOpen throws on one
                if (Emptiable(thing)) { value = RegolithPurge.IsOpen(thing) || (LeverStays(thing) && thing.InteractOpen != null && thing.IsOpen) ? 1 : 0; return true; }
            }

            // Vanilla logic notes (checked against the game's code): ImportQuantity and ExportQuantity are DEPRECATED there; the donor bodies report cumulative
            // ImportCount / ExportCount themselves (they keep working, since only the export tick is replaced) and slot contents are read with `ls`. What a machine
            // holds in a hidden buffer has no vanilla reading, so Reagents (stuff held for processing, as the Furnace does) and Quantity (waiting to leave) keep
            // the meanings below. CompletionRatio is the vanilla "how far the batch is".
            if (type == LogicType.CompletionRatio && PrecastPlant.Is(thing))
            {
                var ps = PrecastPlant.For(thing);
                lock (ps) value = ps.JobLeft > 0f && ps.JobSeconds > 0f ? Mathf.Clamp01(1f - ps.JobLeft / ps.JobSeconds) : 0f;
                return true;
            }

            if (RockCrusher.Is(thing))
            {
                switch (type)
                {
                    case LogicType.Quantity: value = RockCrusher.Backlog(thing); return true;
                    case LogicType.Reagents: value = RockCrusher.Gypsum(thing); return true;
                }
            }
            else if (Trommel.Is(thing))
            {
                if (type == LogicType.Quantity) { value = Trommel.Backlog(thing); return true; }
            }
            else if (Silo.Is(thing))
            {
                var ss = Silo.For(thing);
                lock (ss)
                {
                    switch (type)
                    {
                        case LogicType.Reagents:
                        case LogicType.Quantity: value = ss.Items; return true;
                        case LogicType.CompletionRatio: value = Mathf.Clamp01(ss.Items / Silo.Capacity(thing)); return true;
                        case LogicType.Setting: value = ss.Request; return true;
                        case LogicType.PrefabHash: value = ss.Material; return true;
                    }
                }
            }
            else if (MagneticSeparator.Is(thing))
            {
                if (type == LogicType.Quantity) { value = MagneticSeparator.Backlog(thing); return true; }
                if (type == LogicType.Setting) { value = MagneticSeparator.Field(thing); return true; }
            }
            else if (BeltFilter.Is(thing))
            {
                var s = BeltFilter.For(thing);
                lock (s)
                {
                    switch (type)
                    {
                        case LogicType.Reagents: value = s.Total; return true;
                        case LogicType.Quantity: value = s.Pending.Values.Sum(); return true;
                    }
                }
            }
            else if (LeachTank.Is(thing))
            {
                var s = LeachTank.For(thing);
                lock (s)
                {
                    switch (type)
                    {
                        case LogicType.Reagents: value = s.Total; return true;
                        case LogicType.Quantity: value = s.Pending.Values.Sum(); return true;
                    }
                }
            }
            else if (Crystalliser.Is(thing))
            {
                var s = Crystalliser.For(thing);
                lock (s)
                {
                    switch (type)
                    {
                        case LogicType.Quantity: value = s.Pending.Values.Sum(); return true;
                        case LogicType.VolumeOfLiquid: value = s.StoredLitres; return true;
                        case LogicType.RecipeHash:        // the salt being made: that of the brine held in the greatest amount (else the salt waiting), 0 when idle
                        {
                            string salt = null; float most = 1e-4f;
                            foreach (var b in Crystalliser.Brines) if (s.Stored.TryGetValue(b.Key, out var m) && m > most) { most = m; salt = b.Salt; }
                            if (salt == null) { int waiting = 0; float w = 1e-4f; foreach (var kv in s.Pending) if (kv.Value > w) { w = kv.Value; waiting = kv.Key; } value = waiting; return true; }
                            value = UnityEngine.Animator.StringToHash(salt); return true;
                        }
                        case LogicType.CompletionRatio:   // progress to the next salt item: the largest amount waiting, 1 once a whole item is ready
                        {
                            float best = 0f; foreach (var v in s.Pending.Values) if (v > best) best = v;
                            value = Mathf.Clamp01(best); return true;
                        }
                    }
                }
            }
            else if (PrecipitationTank.Is(thing))
            {
                var s = PrecipitationTank.For(thing);
                lock (s)
                {
                    switch (type)
                    {
                        case LogicType.Quantity: value = s.Pending.Values.Sum(); return true;                 // solids waiting to leave
                        case LogicType.VolumeOfLiquid: value = s.Litres; return true;                        // litres held
                        case LogicType.Temperature: value = s.Kelvin; return true;                           // the contents, kelvin (0 when empty)
                        case LogicType.Reagents: value = s.Stored.Values.Sum(); return true;                 // moles of liquid held
                        case LogicType.RecipeHash: value = s.Running != null ? UnityEngine.Animator.StringToHash(s.Running) : 0; return true;
                    }
                }
            }
            else if (Kiln.IsElectric(thing))
            {
                if (type == LogicType.TemperatureSetting)
                {
                    var k = Kiln.For(thing);
                    value = k.TargetKelvin > 0f ? k.TargetKelvin : KilnTuning.DefaultTarget(Kiln.Group(thing));
                    return true;
                }
            }
            else if (PrecastPlant.Is(thing))
            {
                var s = PrecastPlant.For(thing);
                lock (s)
                {
                    switch (type)
                    {
                        case LogicType.Setting: value = s.Selected; return true;
                        case LogicType.Reagents: value = s.Ingredients.Where(i => !i.Key.StartsWith("@")).Sum(i => i.Value); return true;
                        case LogicType.Quantity: value = s.PendingTotal; return true;
                        case LogicType.Idle: value = s.JobLeft > 0f ? 0 : 1; return true;
                        case LogicType.Progress:
                            value = s.JobLeft > 0f && s.JobSeconds > 0f ? Mathf.Clamp01(1f - s.JobLeft / s.JobSeconds) : 0f;
                            return true;
                    }
                }
            }
            return false;
        }

        internal static bool Emptiable(Thing t) => LeadAcid.Is(t) || Silo.Is(t) || RockCrusher.Is(t) || Trommel.Is(t) || LeachTank.Is(t) || BeltFilter.Is(t) || PaddleDryer.Is(t) || Crystalliser.Is(t) || PrecipitationTank.Is(t) || PrecastPlant.Is(t) || Kiln.Is(t);

        private static bool Ours(object machine) =>
            machine is Thing t && (LeadAcid.Is(t) || Silo.Is(t) || MagneticSeparator.Is(t) || SpoilTip.Is(t) || Kiln.Is(t) || RockCrusher.Is(t) || Trommel.Is(t) || LeachTank.Is(t) || BeltFilter.Is(t) || PaddleDryer.Is(t) || Crystalliser.Is(t) || PrecipitationTank.Is(t) || PrecastPlant.Is(t) || Kiln.IsElectric(t));

        private static void CanReadPostfix(object __instance, LogicType logicType, ref bool __result)
        {
            if (logicType == LogicType.Output && __instance is Thing tr && Trommel.Is(tr)) { __result = false; return; } // the Trommel routes by item, not by the Sorter's output selector
            if (__result || !Ours(__instance)) return;
            try { __result = TryRead(__instance, logicType, out _); }
            catch (Exception e) { ReadFailed(__instance as Thing, logicType, e); }
        }

        private static bool _readFailureLogged;

        /// <summary>A "can this be read" check must never throw: the Stationpedia asks every prefab, and one error stops its whole rebuild.</summary>
        internal static void ReadFailed(Thing thing, LogicType logicType, Exception e)
        {
            if (_readFailureLogged) return;
            _readFailureLogged = true;
            Plugin.Log.LogWarning($"[Regolith] Logic readout check failed for {thing?.PrefabName} {logicType} (further ones not logged): {e}");
        }

        private static void GetPostfix(object __instance, LogicType logicType, ref double __result)
        {
            if (!Ours(__instance)) return;
            if (!TryRead(__instance, logicType, out var value)) return;
            __result = value;
        }

        private static void CanWritePostfix(object __instance, LogicType logicType, ref bool __result)
        {
            if (logicType == LogicType.Output && __instance is Thing tw && Trommel.Is(tw)) { __result = false; return; }
            if (__result) return;
            if (!(__instance is Thing t)) return;
            if (logicType == LogicType.Open && (SpoilTip.Is(t) || Emptiable(t))) __result = true;
            else if ((PrecastPlant.Is(t) || MagneticSeparator.Is(t) || Silo.Is(t)) && logicType == LogicType.Setting) __result = true;
            else if (Kiln.IsElectric(t) && logicType == LogicType.TemperatureSetting) __result = true;
        }

        /// <summary>Writing Open is handled here and the vanilla door logic skipped: 1 empties the machine (or unlocks a tripped Spoil Tip).</summary>
        private static bool SetPrefix(object __instance, LogicType logicType, double value)
        {
            if (logicType != LogicType.Open || !(__instance is Thing t)) return true;
            if (SpoilTip.Is(t))
            {
                if (value >= 0.5 && SpoilTip.For(t).Tripped && t is ChuteOutlet outlet) { try { outlet.IsLocked = false; } catch { /* no lock on this body */ } }
                return false;
            }
            if (!Emptiable(t)) return true;
            if (value >= 0.5) RegolithPurge.Request(t);
            else
            {
                RegolithPurge.Cancel(t);
                if (LeverStays(t) && t.IsOpen) OnServer.Interact(t.InteractOpen, 0);
            }
            return false;
        }

        /// <summary>Machines whose lever stays over until it is put back (it pauses the boiling, or drains the tank).</summary>
        private static bool LeverStays(Thing t) => Crystalliser.Is(t) || PrecipitationTank.Is(t);

        private static void SetPostfix(object __instance, LogicType logicType, double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return;   // a circuit can write NaN (the square root of a negative): Mathf.Clamp passes it through
            if (__instance is Thing kt && Kiln.IsElectric(kt) && logicType == LogicType.TemperatureSetting)
            {
                var k = Kiln.For(kt);
                lock (k) k.TargetKelvin = Mathf.Clamp((float)value, 300f, 2300f);
                return;
            }
            if (__instance is Thing st2 && Silo.Is(st2) && logicType == LogicType.Setting)
            {
                if (__instance is Assets.Scripts.Objects.Electrical.Recycler pw && !(pw.OnOff && pw.Powered)) return;   // logic control is the one thing that needs power
                var ss = Silo.For(st2);
                lock (ss) ss.Request = ss.Material == 0 ? 0f : Mathf.Clamp((float)value, 0f, ss.Items); // replaces any earlier request; 0 cancels
                return;
            }
            if (__instance is Thing mt && MagneticSeparator.Is(mt) && logicType == LogicType.Setting) { MagneticSeparator.SetField(mt, (float)value); return; }
            if (!(__instance is Thing t) || !PrecastPlant.Is(t) || logicType != LogicType.Setting) return;
            var s = PrecastPlant.For(t);
            lock (s)
            {
                int count = PrecastRecipes.Ordered.Count;
                int pick = Mathf.Clamp(Mathf.RoundToInt((float)value), 0, count);
                if (pick == s.Selected) return;
                if (s.JobLeft > 0f) return; // a batch is curing: the change waits for the next logic write after it finishes
                s.Selected = pick;
                Plugin.Debug($"Precast Plant {t.ReferenceId}: logic selected product {pick}{(pick > 0 ? " (" + PrecastRecipes.Ordered[pick - 1].Id + ")" : " (by mould)")}.");
            }
        }
    }
}
