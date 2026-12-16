using System;
using System.Linq;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;

namespace Murk.Regolith.Patches
{
    /// <summary>The pipe network on one of our machines' own ports (the ports the game has no field for).</summary>
    internal static class PortPipes
    {
        /// <summary>
        /// Null when there is no pipe, and also while the machine cannot be asked: a placement ghost, a half-built machine, or one whose
        /// connections the game has not set up yet (it throws from inside the lookup then, which used to stop every machine after this one).
        /// </summary>
        public static Atmosphere Network(Thing t, string colliderName)
        {
            if (t == null || t.ReferenceId == 0L || !(t is SmallGrid grid) || grid.IsCursor || !grid.IsStructureCompleted) return null;
            var port = grid.OpenEnds?.FirstOrDefault(c => c != null && c.Collider != null && c.Collider.name == colliderName);
            if (port == null) return null;
            try { return port.GetPipe()?.PipeNetwork?.Atmosphere; }
            catch (NullReferenceException) { return null; }
        }
    }
}
