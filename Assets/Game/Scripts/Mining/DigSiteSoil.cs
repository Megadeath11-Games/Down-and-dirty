using System.Collections.Generic;
using UnityEngine;

namespace FPSBase.Mining
{
    /// <summary>
    /// How the soil itself behaves (another part of DigSite):
    ///  - swell: ground dug out of the bank takes up more room loose than it did in place (packing brings it back down),
    ///  - wet ground: below the water table a hole seeps; wet dirt stands at a flatter slope and wet walls give way
    ///    sooner, and it dries out slowly once it's above the water again,
    ///  - what each soil takes to cut (a blade or bucket pushing through clay works harder than through sand).
    /// The figures are this game's own, roughly after the usual earthmoving handbook values.
    /// </summary>
    public partial class DigSite
    {
        /// <summary>Tests: off = the old way (loose dirt takes the same room as the bank it came from; no wet ground).</summary>
        public static bool SoilSwell = true, WetGround = true;

        [Tooltip("Depth below the original ground where water seeps in (m): a hole dug deeper than this has wet walls and floor.")]
        public float waterTableDepth = 3f;
        [Tooltip("Seconds wet dirt above the water takes to dry out.")]
        public float dryTime = 240f;

        /// <summary>How much bigger a cubic metre of this soil is once it's dug out (0.25 = a quarter more).</summary>
        public static float SwellOf(SoilKind k) => k switch
        {
            SoilKind.Sand => 0.12f, SoilKind.Gravel => 0.15f, SoilKind.PayGravel => 0.16f, SoilKind.Clay => 0.3f, _ => 0.25f,
        };

        /// <summary>Energy it takes to break a cubic metre of this ground out of the bank (J).</summary>
        public static float CutEnergyOf(SoilKind k) => k switch
        {
            SoilKind.Sand => 35000f, SoilKind.Gravel => 80000f, SoilKind.PayGravel => 90000f, SoilKind.Clay => 110000f, _ => 45000f,
        };

        /// <summary>All the energy that's gone into cutting native ground so far (J), and the bank it came out of (m3): a machine reads what its own cut took.</summary>
        public static double CutEnergyJ, CutBankM3;

        float[,] wet;
        readonly List<int> wetCells = new();
        readonly HashSet<int> wetSet = new();
        float dryTimer;

        /// <summary>How wet the ground is at a cell, 0..1.</summary>
        float WetAt(int x, int z) => wet != null ? wet[z, x] : 0f;
        /// <summary>How wet the ground is at a point, 0..1.</summary>
        public float WetnessAt(Vector3 world)
        {
            if (wet == null) return 0f;
            Vector3 p = world - origin;
            int x = Mathf.Clamp(Mathf.RoundToInt(p.x / cell), 0, res - 1), z = Mathf.Clamp(Mathf.RoundToInt(p.z / cell), 0, res - 1);
            return wet[z, x];
        }
        /// <summary>For the tests: squares of wet ground.</summary>
        public int WetCells => wetCells.Count;

        /// <summary>A cut reached below the water table here: this square and the ones round it are soaked.</summary>
        void Soak(int x, int z)
        {
            if (!WetGround) return;
            wet ??= new float[res, res];
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int ax = x + dx, az = z + dz;
                    if (ax < 1 || az < 1 || ax > res - 2 || az > res - 2) continue;
                    if (wet[az, ax] < 0.99f) { wet[az, ax] = 1f; Queue(ax, az); } // (wet now: its slope may be too steep)
                    int i = az * res + ax;
                    if (wetSet.Add(i)) wetCells.Add(i);
                }
        }

        /// <summary>Native ground dug out within `radius` of a point (m3, the bank it was: for the tests).</summary>
        public float ExcavatedVolume(Vector3 at, float radius)
        {
            Range(at, radius, out int x0, out int z0, out int x1, out int z1);
            float v = 0f;
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) v += Mathf.Max(0f, orig[z, x] - native[z, x]) * cellArea;
            return v;
        }

        /// <summary>Soak the ground within `radius` of a point (water poured on it, a test).</summary>
        public void Soak(Vector3 at, float radius)
        {
            Range(at, radius, out int x0, out int z0, out int x1, out int z1);
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) Soak(x, z);
        }

        /// <summary>Wet ground above the water dries a little (a few times a second, a slice of the wet squares each time).</summary>
        void DryOut(float dt)
        {
            if (wetCells.Count == 0 || (dryTimer += dt) < 0.5f) return;
            float step = dryTimer / Mathf.Max(1f, dryTime);
            dryTimer = 0f;
            for (int k = wetCells.Count - 1; k >= 0; k--)
            {
                int i = wetCells[k], x = i % res, z = i / res;
                // still down in the water (the floor or foot of a deep hole): it stays soaked
                if (orig[z, x] - Surf(x, z) > waterTableDepth - 0.05f) { wet[z, x] = 1f; continue; }
                wet[z, x] -= step;
                if (wet[z, x] <= 0f) { wet[z, x] = 0f; wetSet.Remove(i); wetCells[k] = wetCells[wetCells.Count - 1]; wetCells.RemoveAt(wetCells.Count - 1); }
            }
        }

        /// <summary>Degrees flatter loose dirt of this make-up stands when soaked (clay slumps most, gravel hardly).</summary>
        static float WetSlump(float sandF, float gravelF, float clayF) => Mathf.Max(2f, 9f + clayF * 7f - gravelF * 6f - sandF * 2f);
    }
}
