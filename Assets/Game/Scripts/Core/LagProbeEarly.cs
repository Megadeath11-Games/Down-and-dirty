using UnityEngine;

namespace FPSBase.Core
{
    /// <summary>
    /// The lag log's stopwatch at the very start of each physics step's scripts and each frame's scripts
    /// (runs before every other script). <see cref="LagProbeLate"/> stops it after all of them.
    /// </summary>
    [DefaultExecutionOrder(-32000)]
    public class LagProbeEarly : MonoBehaviour
    {
        void FixedUpdate() => LagTiming.FixedScriptsStart = LagTiming.Now;
        void Update() { double now = LagTiming.Now; LagTiming.Close(now); LagTiming.UpdateStart = now; }
    }

    /// <summary>What the lag log has timed this frame (ms), added up over its physics steps.</summary>
    public static class LagTiming
    {
        static readonly System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
        public static double Now => sw.Elapsed.TotalMilliseconds;
        public static double FixedScriptsStart, PhysicsStart, UpdateStart;
        /// <summary>This frame: the scripts' physics-step code, the physics engine itself, and the frame's own scripts.</summary>
        public static double FixedScriptsMs, PhysicsMs, UpdateMs;
        /// <summary>
        /// The last whole frame, start of one frame's scripts to the next (so: drawing the frame before, then the
        /// physics steps of this one): how long it took, and its parts.
        /// </summary>
        public static double LastMs, LastFixedScripts, LastPhysics, LastUpdate;
        static double frameStart;
        public static void Close(double now)
        {
            LastMs = frameStart > 0 ? now - frameStart : 0; frameStart = now;
            LastFixedScripts = FixedScriptsMs; LastPhysics = PhysicsMs; LastUpdate = UpdateMs;
            FixedScriptsMs = 0; PhysicsMs = 0; UpdateMs = 0;
        }
        /// <summary>What's left of the last frame: drawing it on the CPU and waiting for the graphics card / the screen.</summary>
        public static double LastRest => System.Math.Max(0, LastMs - LastFixedScripts - LastPhysics - LastUpdate);
    }
}
