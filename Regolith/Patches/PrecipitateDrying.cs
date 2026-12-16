using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Murk.Regolith.Content;
using Murk.Regolith.Mining;
using UnityEngine;

namespace Murk.Regolith.Patches
{
    /// <summary>
    /// Drying in the open (DESIGN-NOTES-BELT-FILTER.md): a component on every generated "Wet X" and "X Filter Cake" item, mirroring the
    /// game's PureIce.HandleIceMelting and our NativeSulphurMelt. On the server, about every 1.5 to 2.5 seconds, an item lying loose in the world samples the outdoor air at
    /// its cell; above <see cref="DryingKelvin"/> one item of the stack dries: a dry product item appears beside it and the water it held goes into that air as vapour. A
    /// cake gives the product and Precipitate.CakeWaterMol of vapour; Wet X gives Crude X (its mother liquor's salts dried into it) and the water that liquor carried, or the product when
    /// the liquor leaves nothing else.
    /// The same one threshold in a vacuum (real wet cake loses its water there, only slower when cold). No latent heat is taken from the air. An item in a pack, a slot, a
    /// chute or a machine does not dry, and in a kiln the kiln's own generated recipe dries it (Mining/Precipitates.cs).
    /// </summary>
    internal class PrecipitateDrying : MonoBehaviour
    {
        /// <summary>One threshold: a warm room dries it, a cold room does not, Venus and a hot Mars noon do.</summary>
        public const float DryingKelvin = 323f;
        private Stackable _item;
        private Precipitate _precipitate;
        private bool _wet;
        private float _next;
        private float _owed;   // part of a dried item not yet made, carried from one item of this stack to the next

        private void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + 1.5f + Random.value;
            if (!Assets.Scripts.GameManager.RunSimulation) return;
            if (_item == null) _item = GetComponent<Stackable>();
            if (_item == null || _item.ReferenceId == 0L || _item.Quantity <= 0) return;
            try
            {
                if (_precipitate == null)
                {
                    if (Precipitates.TryGetWet(_item.PrefabHash, out _precipitate)) _wet = true;
                    else if (!Precipitates.TryGetCake(_item.PrefabHash, out _precipitate)) return;
                }
                if (_item.ParentSlot?.Parent != null) return; // in a pack, a slot, a chute or a machine: not in the open
                var atmosphere = AtmosphericsController.World?.SampleGlobalAtmosphere(_item.WorldGrid);
                if (atmosphere == null) return;
                float kelvin = atmosphere.Temperature.ToFloat();
                if (!(kelvin > DryingKelvin)) return;
                // A cake gives one product item. A wet item gives CrudePerWet items of Crude X (of the product when it has no Crude X): whole items now, the part carried to the stack's
                // next item. What is still owed after the last item is dropped, never rounded up: rounding up would make matter, and re-wetting Crude X would hand it back as product.
                bool crude = _wet && _precipitate.HasCrude;
                var dried = Prefab.Find<Ore>(crude ? Animator.StringToHash(_precipitate.CrudeItem) : _precipitate.ProductHash);
                if (dried == null) return;
                float vapour = _wet ? _precipitate.WetWaterMol : _precipitate.CakeWaterMol;
                _owed += _wet ? _precipitate.CrudePerWet : 1f;
                int whole = Mathf.FloorToInt(_owed + 1e-4f);
                _owed = Mathf.Max(0f, _owed - whole);

                // Out of the stack: one item becomes the dry item(s); the water goes into the air.
                if (whole > 0) Spawn(dried, _item.ThingTransform.position + Vector3.up * 0.05f, whole);
                if (vapour > 0f) Gases.QueueAddSteam(atmosphere, vapour, kelvin, _item.WorldGrid);
                if (_item.Quantity <= 1) OnServer.Destroy(_item); else _item.SetQuantity(_item.Quantity - 1);
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Regolith] Precipitate drying failed: " + e.Message); }
        }

        private static void Spawn(DynamicThing prefab, Vector3 position, int count)
        {
            count -= GroundStacks.TopUp(prefab.PrefabHash, position, count);
            if (count <= 0) return;
            var made = Thing.Create<DynamicThing>(prefab, position, Quaternion.identity, 0L);
            if (made is Stackable s) s.SetQuantity(count);
            GroundStacks.Remember(made, prefab.PrefabHash, position);
        }
    }
}
