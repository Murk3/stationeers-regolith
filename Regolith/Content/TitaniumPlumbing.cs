using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using UnityEngine;

namespace Murk.Regolith.Content
{
    /// <summary>
    /// Titanium high-pressure plumbing: titanium copies of the game's gas and liquid pipes (standard and insulated), in-line tanks, small and large tanks, smart canisters and portable tanks, the same size and
    /// connections as the vanilla pieces, rated at three times their pressure (a titanium alloy's yield strength is about three times a carbon steel's: from memory, not yet
    /// source-checked), made at the Pipe Bender (tier two) from titanium ingots: the vanilla recipe's iron and steel count in titanium ingots (a 50 g titanium ingot has about
    /// the volume of a 100 g iron one), its copper and silicon as they are, twice the time and energy (GameData/pipebender.xml, Patches/AutolatheExtras.cs).
    /// A copy is named after the vanilla one with "RegolithTitanium" after its prefix (StructureRegolithTitaniumPipeStraight, ItemRegolithTitaniumGasCanisterSmart,
    /// DynamicRegolithTitaniumGasTankAdvanced); its model is Art/Structures/Titanium + the vanilla name without the prefix (list in Art/review/titanium_plumbing_list.md):
    /// a whole mesh, or "_vessel" for tanks and portable tanks, where the vanilla mesh's legs and fittings are kept and only the vessel is replaced. Each kit is a copy of the vanilla
    /// kit offering the copies of whatever the vanilla kit offers. The ratings: Patches/TitaniumPressure.cs (pipes and in-line tanks, tanks) and the canister's own limit set here.
    /// </summary>
    internal static class TitaniumPlumbing
    {
        public const float PressureFactor = 3f;

        /// <summary>Hashes of every titanium pipe, in-line tank and tank (read by the rating patches).</summary>
        public static readonly HashSet<int> Pipes = new HashSet<int>();

        public static bool Rated(Thing t) => t != null && Pipes.Contains(t.PrefabHash);

        /// <summary>The vanilla kits that offer pipes and tanks, and the name of ours: ItemKitRegolithTitanium + the vanilla name without "ItemKit".</summary>
        private static readonly string[] StructureKits =
        {
            "ItemKitPipe", "ItemKitPipeLiquid", "ItemKitInsulatedPipe", "ItemKitInsulatedLiquidPipe",
            "ItemKitTank", "ItemKitTankInsulated", "ItemKitLiquidTank", "ItemKitLiquidTankInsulated",
            // the in-line tanks come from the utility kits, which also offer pieces we make no titanium copy of (valves, pumps and so on): those are left out
            "ItemKitPipeUtility", "ItemKitPipeUtilityLiquid", "ItemKitInsulatedPipeUtility", "ItemKitInsulatedPipeUtilityLiquid",
        };

        /// <summary>The smart canisters and the plain ones (items, whole meshes unless the art is a vessel).</summary>
        private static readonly string[] SmartCanisters = { "ItemGasCanisterSmart", "ItemLiquidCanisterSmart", "ItemGasCanisterEmpty", "ItemLiquidCanisterEmpty" };

        /// <summary>The portable tanks (dynamic things) and the vanilla kit that builds each; the model is a vessel.</summary>
        private static readonly (string Tank, string Kit)[] Portables =
        {
            ("DynamicGasCanisterEmpty", "ItemKitDynamicCanister"),
            ("DynamicLiquidCanisterEmpty", "ItemKitDynamicLiquidCanister"),
            ("DynamicMKIILiquidCanisterEmpty", "ItemKitDynamicMKIILiquidCanister"),
            ("DynamicGasTankAdvanced", "ItemKitDynamicGasTankAdvanced"),
        };

        public static string KitName(string vanillaKit) => "ItemKitRegolithTitanium" + vanillaKit.Substring("ItemKit".Length);

        private static readonly string[] Prefixes = { "Structure", "Item", "Dynamic" };

        private static string Prefix(string vanilla) => Prefixes.First(p => vanilla.StartsWith(p, StringComparison.Ordinal));
        private static string Stem(string vanilla) => vanilla.Substring(Prefix(vanilla).Length);
        public static string NameOf(string vanilla) => Prefix(vanilla) + "RegolithTitanium" + Stem(vanilla);
        private static string ModelOf(string vanilla) => (vanilla == "ItemGasCanisterEmpty" || vanilla == "ItemLiquidCanisterEmpty" ? "TitaniumItem" : "Titanium") + Stem(vanilla);   // the portable tanks already own "TitaniumGasCanisterEmpty_vessel"

        private const string Texture = "tex_pipe_titanium";

        /// <summary>Where a vessel replaces the vanilla body: the vanilla triangles kept are the ones wholly below <c>Below</c> (and, for a portable tank, wholly above <c>Above</c>).</summary>
        private static (float Below, float Above)? Cut(string vanilla)
        {
            if (vanilla.StartsWith("Dynamic", StringComparison.Ordinal)) return (-0.46f, 0.33f);
            if (vanilla == "ItemGasCanisterEmpty") return (float.NegativeInfinity, -0.022f);   // the plain canisters keep what lies wholly above the cut
            if (vanilla == "ItemLiquidCanisterEmpty") return (float.NegativeInfinity, 0.035f);
            if (vanilla.IndexOf("TankSmall", StringComparison.Ordinal) >= 0 || vanilla.IndexOf("TankBig", StringComparison.Ordinal) >= 0)
            {
                // the heights are per piece (Art/review/titanium_plumbing_list.md, "wiring"): the vanilla triangles wholly below them are kept
                bool big = vanilla.IndexOf("TankBig", StringComparison.Ordinal) >= 0, insulated = vanilla.IndexOf("Insulated", StringComparison.Ordinal) >= 0;
                if (big) return (insulated ? (vanilla.StartsWith("StructureLiquid", StringComparison.Ordinal) ? 0.826f : 0.689f) : 0.761f, float.PositiveInfinity);
                return (insulated && vanilla.IndexOf("InLine", StringComparison.Ordinal) < 0 ? 0.402f : -0.598f, float.PositiveInfinity);
            }
            return null;
        }

        public static void Register(List<Thing> sources, Material palette)
        {
            try
            {
                var finish = MetalWalls.Metallic(Texture, MetalWalls.Picture(Texture));
                if (finish == null) Plugin.Log.LogWarning("[Regolith] Titanium plumbing: no metallic finish (texture or the game's metal paint missing); the pieces keep the vanilla look.");
                int made = 0, skipped = 0;

                foreach (var vanillaKit in StructureKits)
                {
                    var source = sources.FirstOrDefault(p => p != null && p.PrefabName == vanillaKit) as MultiConstructor;
                    if (source == null) { Plugin.Log.LogWarning($"[Regolith] Titanium plumbing: no kit {vanillaKit}; not registered."); continue; }
                    var offered = new List<Structure>(source.Constructables ?? new List<Structure>());
                    var kit = ContentRegistry.Clone<MultiConstructor>(sources, vanillaKit, KitName(vanillaKit), k => k.Constructables = new List<Structure>());
                    if (kit == null) continue;
                    ItemArt.ApplyKit(kit, MetalWalls.Shiny(palette, KitName(vanillaKit)));
                    foreach (var vanilla in offered)
                    {
                        var piece = vanilla == null ? null : Structure(sources, vanilla, source, kit, finish, vanillaKit.IndexOf("Utility", StringComparison.Ordinal) >= 0);
                        if (piece != null) { kit.Constructables.Add(piece); Pipes.Add(piece.PrefabHash); made++; } else skipped++;
                    }
                    Plugin.Log.LogInfo($"[Regolith] {kit.PrefabName}: {kit.Constructables.Count} of the {offered.Count} pieces of {vanillaKit} ({string.Join(", ", offered.Where(o => o != null).Select(o => o.PrefabName))}).");
                }

                foreach (var name in SmartCanisters)
                    if (Canister(sources, name, finish)) made++; else skipped++;

                foreach (var (tank, kitName) in Portables)
                {
                    var thing = Canister(sources, tank, finish, vessel: true) ? sources.FirstOrDefault(p => p != null && p.PrefabName == NameOf(tank)) : null;
                    if (thing == null) { skipped++; continue; }
                    made++;
                    var vanillaKit = sources.FirstOrDefault(p => p != null && p.PrefabName == kitName) as DynamicThingConstructor;
                    if (vanillaKit == null) { Plugin.Log.LogWarning($"[Regolith] Titanium plumbing: no kit {kitName}; {thing.PrefabName} has no kit."); continue; }
                    if (vanillaKit.ConstructedPrefab == null || vanillaKit.ConstructedPrefab.PrefabName != tank)
                        Plugin.Log.LogWarning($"[Regolith] Titanium plumbing: the vanilla {kitName} builds {vanillaKit.ConstructedPrefab?.PrefabName ?? "nothing"}, not {tank}; the titanium kit builds {thing.PrefabName}.");
                    var kit = ContentRegistry.Clone<DynamicThingConstructor>(sources, kitName, KitName(kitName), k => k.ConstructedPrefab = thing as DynamicThing);
                    if (kit != null) ItemArt.ApplyKit(kit, MetalWalls.Shiny(palette, KitName(kitName)));
                }
                Plugin.Log.LogInfo($"[Regolith] Titanium plumbing: {made} pieces registered, {skipped} skipped; rated {PressureFactor:0.#} times the vanilla pressure.");
            }
            catch (Exception e) { Plugin.Log.LogError($"[Regolith] Titanium plumbing not registered: {e}"); }
        }

        private static bool Has(string model) => File.Exists(Path.Combine(MetalWalls.Folder, model + ".obj"));

        private static void Picture(Thing t)
        {
            var png = Path.Combine(MetalWalls.Folder, t.PrefabName + ".png");
            if (File.Exists(png)) ItemArt.ApplyThumbnail(t, png);
        }

        /// <summary>The body of a prefab: the biggest mesh that is not a burst, wreck, outline or display one.</summary>
        private static MeshFilter Body(Thing t) => t.GetComponentsInChildren<MeshFilter>(true)
            .Where(f => f.sharedMesh != null && !IsOther(f.name) && !IsOther(f.sharedMesh.name))
            .OrderByDescending(f => f.sharedMesh.vertexCount).FirstOrDefault();

        private static bool IsOther(string n) => n.IndexOf("Ruptured", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Destroyed", StringComparison.OrdinalIgnoreCase) >= 0
            || n.IndexOf("Broken", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Blueprint", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Display", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>The mesh the clone's body gets: ours whole, or the vanilla one with its vessel swapped for ours. Null (and a warning) if it cannot be made.</summary>
        private static Mesh BodyMesh(string vanillaName, MeshFilter body, out bool vessel)
        {
            vessel = false;
            string model = ModelOf(vanillaName);
            if (Has(model) && !vanillaName.StartsWith("Dynamic", StringComparison.Ordinal)) return MetalWalls.Load(model, Vector3.zero);
            if (!Has(model + "_vessel")) return null;
            vessel = true;
            var cut = Cut(vanillaName);
            if (cut == null) { Plugin.Log.LogWarning($"[Regolith] {vanillaName}: no cut height for its vessel; not registered."); return null; }
            return Compose(body.sharedMesh, MetalWalls.Load(model + "_vessel", Vector3.zero), cut.Value.Below, cut.Value.Above, NameOf(vanillaName));
        }

        /// <summary>The vanilla mesh's triangles that lie wholly below (or wholly above) the cut, each in its own submesh, with the vessel added as one more submesh.</summary>
        private static Mesh Compose(Mesh vanilla, Mesh vessel, float below, float above, string name)
        {
            Vector3[] vv, vn = null; Vector2[] vu; int[][] subs; string why = "";
            if (vanilla.isReadable)
            {
                vv = vanilla.vertices; vu = vanilla.uv; vn = vanilla.normals;
                subs = new int[vanilla.subMeshCount][];
                for (int i = 0; i < subs.Length; i++) subs[i] = vanilla.GetTriangles(i);
            }
            else if (!StructureArt.TryReadFromGpu(vanilla, out vv, out vu, out vn, out subs, out why))
            {
                Plugin.Log.LogWarning($"[Regolith] {name}: the vanilla mesh could not be read ({why}); the vessel is added to nothing and the legs are lost.");
                vv = new Vector3[0]; vu = new Vector2[0]; subs = new int[0][];
            }
            var verts = new List<Vector3>(vv); var uvs = new List<Vector2>(vu.Length == vv.Length ? vu : new Vector2[vv.Length]);
            var norms = new List<Vector3>(vn != null && vn.Length == vv.Length ? vn : new Vector3[vv.Length]);
            var kept = new List<int[]>(); int keptTris = 0;
            foreach (var sub in subs)
            {
                var list = new List<int>();
                for (int k = 0; k + 2 < sub.Length; k += 3)
                {
                    float a = vv[sub[k]].y, b = vv[sub[k + 1]].y, c = vv[sub[k + 2]].y;
                    if ((a <= below && b <= below && c <= below) || (a >= above && b >= above && c >= above)) { list.Add(sub[k]); list.Add(sub[k + 1]); list.Add(sub[k + 2]); keptTris++; }
                }
                kept.Add(list.ToArray());
            }
            int offset = verts.Count;
            verts.AddRange(vessel.vertices); uvs.AddRange(vessel.uv); norms.AddRange(vessel.normals);
            var mesh = new Mesh { name = name + "_body", indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetNormals(norms);
            mesh.subMeshCount = kept.Count + 1;
            for (int i = 0; i < kept.Count; i++) mesh.SetTriangles(kept[i], i);
            mesh.SetTriangles(vessel.triangles.Select(t => t + offset).ToArray(), kept.Count);
            if (vn == null) mesh.RecalculateNormals();
            mesh.RecalculateBounds(); mesh.RecalculateTangents();
            Plugin.Log.LogInfo($"[Regolith] {name}: kept {keptTris} of the vanilla body's triangles, {vessel.triangles.Length / 3} in the vessel, {kept.Count} vanilla submeshes.");
            return mesh;
        }

        /// <summary>Put the new body on the clone, with its materials: the vanilla ones for the kept part, the metal finish for the rest (the whole mesh, a pipe, takes the finish alone).</summary>
        private static void Wear(MeshFilter body, Mesh mesh, bool vessel, Material finish)
        {
            body.sharedMesh = mesh;
            var renderer = body.GetComponent<MeshRenderer>();
            if (renderer == null || finish == null) return;
            if (!vessel) { renderer.sharedMaterials = new[] { finish }; return; }
            var mats = renderer.sharedMaterials.Where(m => m != null && m.name.IndexOf("Blueprint", StringComparison.OrdinalIgnoreCase) < 0).ToList();
            while (mats.Count < mesh.subMeshCount - 1) mats.Add(mats.LastOrDefault() ?? finish);
            if (mats.Count > mesh.subMeshCount - 1) mats = mats.Take(mesh.subMeshCount - 1).ToList();
            mats.Add(finish);
            renderer.sharedMaterials = mats.ToArray();
        }

        private static Structure Structure(List<Thing> sources, Structure vanilla, MultiConstructor vanillaKit, MultiConstructor kit, Material finish, bool utility = false)
        {
            string name = NameOf(vanilla.PrefabName), model = ModelOf(vanilla.PrefabName);
            if (!Has(model) && !Has(model + "_vessel"))
            {
                if (utility) return null;   // expected: a utility kit offers pieces that have no titanium copy
                Plugin.Log.LogWarning($"[Regolith] {name}: no model {model}; not registered.");
                return null;
            }
            return ContentRegistry.CloneStructure(sources, vanilla.PrefabName, name, st =>
            {
                var body = Body(st);
                if (body == null) { Plugin.Log.LogWarning($"[Regolith] {name}: no body mesh on the donor."); return; }
                var original = body.sharedMesh;
                var mesh = BodyMesh(vanilla.PrefabName, body, out bool vessel);
                if (mesh == null) { Plugin.Log.LogWarning($"[Regolith] {name}: model not made; the clone keeps the vanilla look."); return; }
                Wear(body, mesh, vessel, finish);
                StructureArt.ReplaceBlueprint(st, mesh, mesh.vertices, name);
                Picture(st);

                int burst = 0;
                var ruptured = Has(model + "_Ruptured") ? MetalWalls.Load(model + "_Ruptured", Vector3.zero) : null;
                // a burst pipe or in-line tank takes the mesh in Pipe.BurstMesh (read from Pipe.IsBurst in the game's code; the log showed no burst mesh in the build states)
                if (ruptured != null && st is Assets.Scripts.Objects.Pipes.Pipe pipe) { pipe.BurstMesh = ruptured; burst++; }
                var states = st.BuildStates;
                if (states != null)
                {
                    foreach (var state in states)
                    {
                        if (state == null) continue;
                        if (state.Tool != null && state.Tool.ToolEntry == vanillaKit) state.Tool.ToolEntry = kit;
                        if (state.StateMeshes == null) continue;
                        for (int i = 0; i < state.StateMeshes.Count; i++)
                        {
                            var m = state.StateMeshes[i];
                            if (m == null) continue;
                            if (m == original) state.StateMeshes[i] = mesh;
                            else if (ruptured != null && IsOther(m.name)) { state.StateMeshes[i] = ruptured; burst++; }
                        }
                    }
                }
                else Plugin.Log.LogWarning($"[Regolith] {name}: the donor has no build states to point at the kit.");
                if (ruptured != null && burst == 0) Plugin.Log.LogWarning($"[Regolith] {name}: has a burst model but is not a pipe and has no burst mesh in its build states; it will burst in the vanilla look.");
            });
        }

        /// <summary>The vanilla prefab stays whole; the titanium bands (root space, on our texture) are added as one more mesh child.</summary>
        private static void AddBands(Thing t, string model, Material finish)
        {
            var go = new GameObject("TitaniumBands");
            go.transform.SetParent(t.transform, false);
            go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one;
            go.layer = t.gameObject.layer;
            go.AddComponent<MeshFilter>().sharedMesh = MetalWalls.Load(model, Vector3.zero);
            var r = go.AddComponent<MeshRenderer>();
            if (finish != null) r.sharedMaterial = finish;
            Plugin.Log.LogInfo($"[Regolith] {t.PrefabName}: titanium bands added to the whole vanilla mesh.");
        }

        /// <summary>A canister: the smart ones whole, the portable ones with a vessel. Its own pressure limit is three times the vanilla one.</summary>
        private static bool Canister(List<Thing> sources, string vanillaName, Material finish, bool vessel = false)
        {
            string name = NameOf(vanillaName), model = ModelOf(vanillaName);
            // a portable tank keeps its whole vanilla mesh and every child; two thin titanium bands are added (a shell would mask the handles and buttons; the "_bands" models)
            bool bands = vanillaName.StartsWith("Dynamic", StringComparison.Ordinal);
            vessel = !bands && !Has(model) && Has(model + "_vessel");
            if (!Has(bands ? model + "_bands" : vessel ? model + "_vessel" : model)) { Plugin.Log.LogWarning($"[Regolith] {name}: no model {model}; not registered."); return false; }
            var clone = ContentRegistry.Clone<Thing>(sources, vanillaName, name, t =>
            {
                if (bands) AddBands(t, model + "_bands", finish);
                else
                {
                    var body = Body(t);
                    if (body == null) { Plugin.Log.LogWarning($"[Regolith] {name}: no body mesh on the donor."); return; }
                    var mesh = BodyMesh(vanillaName, body, out bool composed);
                    if (mesh == null) { Plugin.Log.LogWarning($"[Regolith] {name}: model not made; the clone keeps the vanilla look."); return; }
                    Wear(body, mesh, composed, finish);
                }
                Picture(t);
                // the portable tanks (DynamicGasCanister): they damage themselves when the pressure across their wall reaches MaxSetting, which is also the top of their output setting and their gauge
                // (read from DynamicGasCanister.OnAtmosphericTick; the portable tanks do burst in play)
                var portable = t.GetComponent<Assets.Scripts.Objects.DynamicGasCanister>();
                if (portable != null)
                {
                    float was = portable.MaxSetting;
                    portable.MaxSetting = was * PressureFactor;
                    Plugin.Log.LogInfo($"[Regolith] {name}: {portable.MaxSetting:0.#} kPa (vanilla {was:0.#}).");
                    return;
                }
                var canister = t.GetComponent<GasCanister>();
                var field = typeof(GasCanister).GetField("maxPressure", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (canister != null && field != null)
                {
                    float was = (float)field.GetValue(canister);
                    field.SetValue(canister, was * PressureFactor);
                    Plugin.Log.LogInfo($"[Regolith] {name}: {was * PressureFactor:0.#} kPa (vanilla {was:0.#}).");
                }
                else Plugin.Log.LogWarning($"[Regolith] {name}: no canister component or limit field ({canister != null}, {field != null}); it keeps the vanilla limit.");
            });
            return clone != null;
        }
    }
}
