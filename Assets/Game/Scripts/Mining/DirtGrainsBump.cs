using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace FPSBase.Mining
{
    /// <summary>
    /// Clods in a heap pushing each other apart (see DirtGrains.CollideClods), compiled by Burst: the same steps in
    /// the same order as the C# version, so the heaps behave the same, several times quicker. The clods' places,
    /// speeds and sizes are copied into it and back each frame.
    /// </summary>
    [BurstCompile]
    struct ClodBumpJob : IJob
    {
        public int count, live;
        public float small, maxR, inv, soft;
        [ReadOnly] public NativeArray<byte> active;
        [ReadOnly] public NativeArray<float> r;
        public NativeArray<Vector3> p, v;
        public NativeArray<byte> onClod;
        public NativeArray<int> slotStart, gSlot, sIdx, sX, sY, sZ;
        public NativeArray<long> sK;
        public NativeArray<float> sPx, sPy, sPz, sR;
        public NativeArray<BigClod> bigs;

        public struct BigClod : System.IComparable<BigClod>
        {
            public float key; public int at;
            public int CompareTo(BigClod o) => key.CompareTo(o.key);
        }

        const int TableSize = DirtGrains.BumpTableSize;
        static long Key(int x, int y, int z) => ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (long)(z & 0x1FFFFF);
        static int Slot(int x, int y, int z) => (int)(((uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(z * 83492791)) & (TableSize - 1));
        static int Floor(float f) => (int)Mathf.Floor(f);

        public void Execute()
        {
            // the 13 cells "ahead" of a cell (as in the C# version)
            var fwdX = new FixedList64Bytes<int> { 1, -1, 0, 1, -1, 0, 1, -1, 0, 1, 1, 0, -1 };
            var fwdY = new FixedList64Bytes<int> { 0, 1, 1, 1, -1, -1, -1, 0, 0, 0, 1, 1, 1 };
            var fwdZ = new FixedList64Bytes<int> { 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1 };
            for (int s = 0; s <= TableSize; s++) slotStart[s] = 0;
            for (int i = 0; i < count; i++)
            {
                if (active[i] == 0) { gSlot[i] = -1; continue; }
                Vector3 q = p[i];
                int sl = Slot(Floor(q.x * inv), Floor(q.y * inv), Floor(q.z * inv));
                gSlot[i] = sl;
                slotStart[sl + 1]++;
            }
            for (int s = 0; s < TableSize; s++) slotStart[s + 1] += slotStart[s];
            for (int i = 0; i < count; i++)
            {
                int sl = gSlot[i];
                if (sl < 0) continue;
                int at = slotStart[sl]++;
                Vector3 q = p[i];
                sIdx[at] = i; sPx[at] = q.x; sPy[at] = q.y; sPz[at] = q.z; sR[at] = r[i];
                int x = Floor(q.x * inv), y = Floor(q.y * inv), z = Floor(q.z * inv);
                sX[at] = x; sY[at] = y; sZ[at] = z; sK[at] = Key(x, y, z);
            }
            for (int s = TableSize; s > 0; s--) slotStart[s] = slotStart[s - 1];
            slotStart[0] = 0;

            int nb = 0;
            for (int a = 0; a < live; a++)
            {
                float ar = sR[a];
                int cx = sX[a], cy = sY[a], cz = sZ[a];
                if (ar <= small)
                {
                    for (int c = -1; c < 13; c++)
                    {
                        int tx = cx, ty = cy, tz = cz;
                        if (c >= 0) { tx += fwdX[c]; ty += fwdY[c]; tz += fwdZ[c]; }
                        int sl = Slot(tx, ty, tz);
                        long key = Key(tx, ty, tz);
                        int e = slotStart[sl + 1];
                        for (int b = c < 0 ? a + 1 : slotStart[sl]; b < e; b++)
                        {
                            if (sK[b] != key) continue;
                            float rb = sR[b];
                            if (rb > small) continue;
                            float rr = (ar + rb) * 0.82f, dx = sPx[a] - sPx[b], dy = sPy[a] - sPy[b], dz = sPz[a] - sPz[b];
                            if (dx * dx + dy * dy + dz * dz >= rr * rr) continue;
                            Touch(a, b, ar + rb);
                        }
                    }
                }
                else
                {
                    bigs[nb++] = new BigClod { key = sPx[a], at = a };
                    int k = Mathf.Min(4, (int)Mathf.Ceil((ar + small) * 0.82f * inv));
                    for (int oz = -k; oz <= k; oz++)
                        for (int oy = -k; oy <= k; oy++)
                            for (int ox = -k; ox <= k; ox++)
                            {
                                int tx = cx + ox, ty = cy + oy, tz = cz + oz;
                                int sl = Slot(tx, ty, tz);
                                long key = Key(tx, ty, tz);
                                int e = slotStart[sl + 1];
                                for (int b = slotStart[sl]; b < e; b++)
                                {
                                    if (sK[b] != key) continue;
                                    if (sR[b] > small) continue;
                                    Touch(a, b, ar + sR[b]);
                                }
                            }
                }
            }
            if (nb > 1)
            {
                var sub = bigs.GetSubArray(0, nb);
                sub.Sort();
                for (int i = 0; i < nb; i++)
                {
                    int a = sub[i].at;
                    float ar = sR[a], reach = (ar + maxR) * 0.82f, x0 = sub[i].key;
                    for (int j = i + 1; j < nb && sub[j].key - x0 < reach; j++) Touch(a, sub[j].at, ar + sR[sub[j].at]);
                }
            }
            for (int s = 0; s < live; s++) p[sIdx[s]] = new Vector3(sPx[s], sPy[s], sPz[s]);
        }

        void Touch(int a, int b, float rsum)
        {
            float rr = rsum * 0.82f;
            float dx = sPx[a] - sPx[b], dy = sPy[a] - sPy[b], dz = sPz[a] - sPz[b];
            float d2 = dx * dx + dy * dy + dz * dz;
            if (d2 >= rr * rr || d2 < 1e-10f) return;
            float dist = Mathf.Sqrt(d2), id = 1f / dist;
            float nx = dx * id, ny = dy * id, nz = dz * id;
            float push = (rr - dist) * 0.5f * soft;
            sPx[a] += nx * push; sPy[a] += ny * push; sPz[a] += nz * push;
            sPx[b] -= nx * push; sPy[b] -= ny * push; sPz[b] -= nz * push;
            int ia = sIdx[a], ib = sIdx[b];
            Vector3 va = v[ia], vb = v[ib];
            float vx = va.x - vb.x, vy = va.y - vb.y, vz = va.z - vb.z;
            float vn = vx * nx + vy * ny + vz * nz;
            if (vn < 0f)
            {
                float h = vn * 0.5f;
                va.x -= nx * h; va.y -= ny * h; va.z -= nz * h;
                vb.x += nx * h; vb.y += ny * h; vb.z += nz * h;
            }
            float tx = (vx - nx * vn) * 0.12f, ty = (vy - ny * vn) * 0.12f, tz = (vz - nz * vn) * 0.12f;
            va.x -= tx; va.y -= ty; va.z -= tz;
            vb.x += tx; vb.y += ty; vb.z += tz;
            v[ia] = va; v[ib] = vb;
            if (ny > 0.45f) onClod[ia] = 1; else if (ny < -0.45f) onClod[ib] = 1;
        }
    }

    public partial class DirtGrains
    {
        public const int BumpTableSize = 8192;
        /// <summary>(tests) false: the clods bump each other with the plain C# version.</summary>
        public static bool BurstBump = true;
        /// <summary>
        /// (Dec 9 2026, "continue optimizations ... espically ground drawing and big dozer pushes") true: the clods' bumping is worked out on
        /// another core while the rest of the frame goes on (drawing them, the ground, the machines), and what it moved is put in at the start
        /// of the next step, the next frame: the frame no longer waits for it (3-4 ms with the 4000 clods of a big push). Each clod gets the
        /// change the bumping made to it, so one taken into a bucket or a truck meanwhile is simply left out. false: the frame waits (as before).
        /// </summary>
        public static bool BumpBehind = System.Environment.GetEnvironmentVariable("OLD_CLODS") != "1";
        JobHandle bumpJob; bool bumpPending; int bumpN;
        readonly uint[] bumpTid = new uint[MaxGrains];
        readonly Vector3[] bumpP0 = new Vector3[MaxGrains], bumpV0 = new Vector3[MaxGrains];
        /// <summary>(tests) ms the steps waited for the bumping still being worked out on another core.</summary>
        public static double BumpWaitMs;

        /// <summary>The bumping worked out since the last step, put in (each clod still there gets what it was moved by).</summary>
        void BumpFinish()
        {
            if (!bumpPending) return;
            bumpPending = false;
            long w0 = System.Diagnostics.Stopwatch.GetTimestamp();
            bumpJob.Complete();
            BumpWaitMs += (System.Diagnostics.Stopwatch.GetTimestamp() - w0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            int n = Mathf.Min(bumpN, count);
            for (int i = 0; i < n; i++)
            {
                if (nbActive[i] == 0) continue;
                ref Grain q = ref g[i];
                if (q.tid == 0 || q.tid != bumpTid[i]) continue; // (gone since, another in its place)
                q.p += nbP[i] - bumpP0[i]; q.v += nbV[i] - bumpV0[i]; q.onClod = nbOnClod[i] != 0;
            }
        }
        /// <summary>
        /// How much of their overlap two clods are pushed apart by in one frame. (Dec 2026, "fix the issue with the vibrating clods")
        /// All of it at once, a heap the blade squeezes jumped: each clod pushed out its whole overlap, into the next, which pushed it back,
        /// 4 to 9 cm a frame as drawn. A share a frame and they ease apart over a few, and roll. (tests: 1 = as before)
        /// </summary>
        public static float BumpSoft = 0.35f;

        NativeArray<byte> nbActive, nbOnClod;
        NativeArray<float> nbR, nbSPx, nbSPy, nbSPz, nbSR;
        NativeArray<Vector3> nbP, nbV;
        NativeArray<int> nbSlotStart, nbGSlot, nbSIdx, nbSX, nbSY, nbSZ;
        NativeArray<long> nbSK;
        NativeArray<ClodBumpJob.BigClod> nbBigs;

        void BumpAlloc()
        {
            if (nbActive.IsCreated) return;
            var a = Allocator.Persistent;
            nbActive = new NativeArray<byte>(MaxGrains, a); nbOnClod = new NativeArray<byte>(MaxGrains, a);
            nbR = new NativeArray<float>(MaxGrains, a); nbSPx = new NativeArray<float>(MaxGrains, a); nbSPy = new NativeArray<float>(MaxGrains, a);
            nbSPz = new NativeArray<float>(MaxGrains, a); nbSR = new NativeArray<float>(MaxGrains, a);
            nbP = new NativeArray<Vector3>(MaxGrains, a); nbV = new NativeArray<Vector3>(MaxGrains, a);
            nbSlotStart = new NativeArray<int>(BumpTableSize + 1, a); nbGSlot = new NativeArray<int>(MaxGrains, a);
            nbSIdx = new NativeArray<int>(MaxGrains, a); nbSX = new NativeArray<int>(MaxGrains, a); nbSY = new NativeArray<int>(MaxGrains, a); nbSZ = new NativeArray<int>(MaxGrains, a);
            nbSK = new NativeArray<long>(MaxGrains, a);
            nbBigs = new NativeArray<ClodBumpJob.BigClod>(MaxGrains, a);
        }

        void BumpFree()
        {
            if (!nbActive.IsCreated) return;
            if (bumpPending) { bumpJob.Complete(); bumpPending = false; }
            nbActive.Dispose(); nbOnClod.Dispose(); nbR.Dispose(); nbSPx.Dispose(); nbSPy.Dispose(); nbSPz.Dispose(); nbSR.Dispose();
            nbP.Dispose(); nbV.Dispose(); nbSlotStart.Dispose(); nbGSlot.Dispose(); nbSIdx.Dispose(); nbSX.Dispose(); nbSY.Dispose(); nbSZ.Dispose();
            nbSK.Dispose(); nbBigs.Dispose();
        }

        /// <summary>CollideClods, Burst-compiled.</summary>
        void CollideClodsBurst()
        {
            BumpFinish();
            BumpAlloc();
            bool behind = BumpBehind;
            int live = 0;
            float sumR = 0f, maxR = 0f;
            for (int i = 0; i < count; i++)
            {
                ref Grain q = ref g[i];
                q.onClod = false;
                bool on = !((!q.pushed && q.age < 0.25f) || q.sinkT > 0f);
                nbActive[i] = on ? (byte)1 : (byte)0;
                nbOnClod[i] = 0;
                if (!on) continue;
                nbP[i] = q.p; nbV[i] = q.v; nbR[i] = q.r;
                if (behind) { bumpTid[i] = q.tid; bumpP0[i] = q.p; bumpV0[i] = q.v; }
                live++; sumR += q.r;
                if (q.r > maxR) maxR = q.r;
            }
            if (live < 2) return;
            float small = Mathf.Clamp(sumR / live * 1.6f, 0.05f, 0.3f);
            var job = new ClodBumpJob
            {
                count = count, live = live, small = small, maxR = maxR, inv = 1f / (1.64f * small), soft = Mathf.Clamp01(BumpSoft),
                active = nbActive, r = nbR, p = nbP, v = nbV, onClod = nbOnClod,
                slotStart = nbSlotStart, gSlot = nbGSlot, sIdx = nbSIdx, sX = nbSX, sY = nbSY, sZ = nbSZ, sK = nbSK,
                sPx = nbSPx, sPy = nbSPy, sPz = nbSPz, sR = nbSR, bigs = nbBigs,
            };
            if (behind) { bumpJob = job.Schedule(); bumpPending = true; bumpN = count; JobHandle.ScheduleBatchedJobs(); return; }
            job.Run();
            for (int i = 0; i < count; i++)
            {
                if (nbActive[i] == 0) continue;
                ref Grain q = ref g[i];
                q.p = nbP[i]; q.v = nbV[i]; q.onClod = nbOnClod[i] != 0;
            }
        }
    }
}
