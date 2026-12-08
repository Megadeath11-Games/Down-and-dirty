using System.Collections.Generic;
using System.Threading.Tasks;
using FPSBase.Grains;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Dec 2026, "i think its a issue between the old bucket model and the updated one. the hitbox isent correct because the back of
    /// the bucket always appears empty") The new models' buckets: their steel for the clods is thin plates lying in the steel as it's
    /// drawn (GrainPlateFit), and the room that counts as "in the bucket" is the room between those plates: from the back wall to the
    /// front, between the cheeks, down to the curved floor (not the bucket's whole box, which took in the hinge behind the back wall and
    /// the air under the belly). Worked out once for each bucket shape, off the main thread, as the machine arrives.
    /// </summary>
    public partial class MiniExcavator
    {
        /// <summary>(tests) false: a drawn bucket's steel is blocks on a grid over it, the way before.</summary>
        public static bool GrainFitPlates = true;
        /// <summary>(tests) false: no unseen plate standing up from the back wall's top (the way before). BackGuardRise: how high, a share of the heap over the rim.</summary>
        public static bool BackGuard = System.Environment.GetEnvironmentVariable("BACKGUARD") != "0"; public static float BackGuardRise = 0.9f;
        /// <summary>The most plates a bucket's steel is made of.</summary>
        public static int GrainPlateMax = 128;
        /// <summary>(tests) the room between the plates, level with the back wall's top (m3), how the last bucket was fitted, and how long the fitting took (ms).</summary>
        public float GrainCavityVolume { get; private set; }
        /// <summary>(tests) what the drawn bucket holds struck off level from the back wall's top to the teeth (m3).</summary>
        public float GrainStruckVolume { get; private set; }
        /// <summary>(tests) what the drawn bucket holds heaped, as buckets are rated: struck off, and a heap on that at one in one (m3).</summary>
        public float GrainHeapedVolume { get; private set; }
        /// <summary>(Dec 2026, "make sure all the specs are updated to the new models") the bucket's size is what its drawn shape holds heaped,
        /// worked out with its steel. False (tests): the number the machine was built with.</summary>
        public static bool GrainFitCapacity = true;
        float cleanBuilt = -1f;
        void FitCapacity(float heaped)
        {
            if (!GrainFitCapacity || heaped < 0.01f) return;
            float v = Mathf.Max(0.01f, Mathf.Round(heaped * 100f) / 100f), old = bucketCapacity;
            // (Dec 2026) the clean-up bucket's mouth runs the length of its long flat floor, and a heap on that at one in one came to three times
            // what its shape holds (the 20 t's: 3.11 m3 against 1.03, wider but half as deep as its digging bucket). Its size stays near what it's built to
            if (CleanBucketOn) { if (cleanBuilt <= 0f) cleanBuilt = cleanCapacity > 0.01f ? cleanCapacity : old; v = Mathf.Clamp(v, cleanBuilt * 0.85f, cleanBuilt * 1.3f); }
            if (Mathf.Abs(old - v) < old * 0.06f + 0.006f) return;   // (within a rounding of the number it was built with: that one stands)
            bucketCapacity = v;
            if (old > 1e-4f) { digRate *= v / old; dumpRate *= v / old; }
            if (CleanBucketOn) cleanCapacity = v; else if (digKept) digCap = v;
        }
        /// <summary>(tests) The drawn bucket's mouth, from its back wall's top to its teeth, as a direction in the world (zero: not known).</summary>
        public Vector3 DrawnMouthLine()
        {
            if (bucketPivot == null) return Vector3.zero;
            var fit = PlateFitFor(gFrame, gScale, true);
            if (fit == null || !fit.hasLid) return Vector3.zero;
            return bucketPivot.rotation * gFrame * new Vector3(0f, fit.lid.z - fit.lid.w, fit.lid.y - fit.lid.x).normalized;
        }
        public string GrainFitNote { get; private set; } = "";
        public static float GrainFitMs;

        class PlateFit { public List<GrainTool.Box> boxes; public Vector3 capMin, capMax; public float heapAbove, rimY, volume, struck, heaped; public bool hasLid; public Vector4 lid; public float[] lidTab; public string note; public int earTris; }
        static readonly Dictionary<string, PlateFit> plateFits = new Dictionary<string, PlateFit>();
        static readonly Dictionary<string, Task<PlateFit>> plateJobs = new Dictionary<string, Task<PlateFit>>();
        static readonly object fitLock = new object();
        struct PlatePart { public Mesh mesh; public Matrix4x4 m; public bool ear; }
        static readonly List<PlatePart> plateParts = new List<PlatePart>();

        // (whole numbers: the same shape gives the same key whatever the last decimals of the pose it was read in)
        static void KeyV(System.Text.StringBuilder sb, Vector3 v, float q) => sb.Append(Mathf.RoundToInt(v.x * q)).Append(',').Append(Mathf.RoundToInt(v.y * q)).Append(',').Append(Mathf.RoundToInt(v.z * q)).Append(';');

        /// <summary>(tests) forget every bucket's fitted steel.</summary>
        public static void GrainFitForget() { plateFits.Clear(); plateJobs.Clear(); }

        /// <summary>The machine has arrived: its bucket's steel is worked out in the background, ready before it digs.</summary>
        void GrainFitWarm()
        {
            if (!GrainFitPlates || bucketPivot == null || bucketTip == null) return;
            try { PlateFitFor(GrainFrameOf(), bucketPivot.lossyScale, false); } catch (System.Exception e) { Debug.LogWarning("[GRAIN] bucket steel warm-up: " + e.Message); }
        }

        /// <summary>The fitted steel of the bucket that's on the hitch now. Null: not to be had (no readable mesh), or not ready yet and not waited for.</summary>
        PlateFit PlateFitFor(Quaternion frame, Vector3 scale, bool wait)
        {
            Transform ear = null;
            foreach (var t in bucketPivot.GetComponentsInChildren<Transform>(true)) if (t.name == "BucketEar") { ear = t; break; }
            var toLocal = bucketPivot.worldToLocalMatrix;
            var key = new System.Text.StringBuilder();
            KeyV(key, frame * Vector3.forward, 200f); KeyV(key, frame * Vector3.up, 200f); KeyV(key, scale, 500f);
            key.Append(Mathf.RoundToInt(sizeScale * 100f)).Append('/').Append(GrainPlateMax).Append('/').Append(Mathf.RoundToInt(GrainSim.GrainR * 1000f)).Append(SeamFill ? 's' : 'n');
            plateParts.Clear();
            foreach (var mf in bucketPivot.GetComponentsInChildren<MeshFilter>(true))
            {
                var t = mf.transform;
                if ((bucketLoadVisual != null && t.IsChildOf(bucketLoadVisual)) || t.name.Contains("Load") || t.name.Contains("dirt")) continue;
                // (something switched off under the pin isn't this bucket's steel)
                bool off = false;
                for (var p = t; p != null && p != bucketPivot; p = p.parent) if (!p.gameObject.activeSelf) { off = true; break; }
                var mr = mf.GetComponent<MeshRenderer>();
                if (off || (mr != null && !mr.enabled)) continue;
                var mesh = mf.sharedMesh;
                if (mesh == null) continue;
                if (!mesh.isReadable) return null;
                var m = toLocal * t.localToWorldMatrix;
                bool earPart = ear != null && GrainEarsOff && !(t.parent == bucketPivot && t.name == "Mesh");
                key.Append('|').Append(mesh.GetInstanceID()).Append(earPart ? 'e' : ':'); KeyV(key, m.GetColumn(3), 500f); KeyV(key, m.GetColumn(0), 100f); KeyV(key, m.GetColumn(1), 100f);
                plateParts.Add(new PlatePart { mesh = mesh, m = m, ear = earPart });
            }
            if (plateParts.Count == 0) return null;
            if (ear != null) { key.Append("|ear"); KeyV(key, toLocal.MultiplyPoint3x4(ear.position), 500f); }
            string ks = key.ToString();
            if (plateFits.TryGetValue(ks, out var fit)) return fit;
            if (!plateJobs.TryGetValue(ks, out var job))
            {
                // the faces, in the tool's frame (read here: meshes are the main thread's), then the fitting on a thread of its own
                var inv = Quaternion.Inverse(frame);
                var tri = new List<Vector3>(90000); int earTris = 0;
                Vector3 earD = ear != null ? Vector3.Scale(scale, toLocal.MultiplyPoint3x4(ear.position)) : Vector3.zero; float earL = earD.magnitude;
                foreach (var part in plateParts)
                {
                    var v = part.mesh.vertices; var ix = part.mesh.triangles; var m = part.m;
                    for (int i = 0; i + 2 < ix.Length; i += 3)
                    {
                        Vector3 a = Vector3.Scale(scale, m.MultiplyPoint3x4(v[ix[i]])), b = Vector3.Scale(scale, m.MultiplyPoint3x4(v[ix[i + 1]])), c = Vector3.Scale(scale, m.MultiplyPoint3x4(v[ix[i + 2]]));
                        if (part.ear && earL > 1e-4f)
                        {
                            // the ears: near the line from the pin to the ear marker, and near the middle of the bucket's width
                            Vector3 w = (a + b + c) / 3f;
                            float u = Mathf.Clamp01(Vector3.Dot(w, earD) / (earL * earL));
                            Vector3 offw = w - earD * u;
                            if (Mathf.Abs(offw.x) < 0.55f * earL && new Vector2(offw.y, offw.z).magnitude < 0.6f * earL) { earTris++; continue; }
                        }
                        tri.Add(inv * a); tri.Add(inv * b); tri.Add(inv * c);
                    }
                }
                if (tri.Count < 60) { plateFits[ks] = null; return null; }
                float k = Mathf.Max(0.4f, sizeScale / 2.37f), r = GrainSim.GrainR; int max = GrainPlateMax; string who = displayName;
                job = Task.Run(() => BuildPlateFit(tri, earTris, k, r, max, who));
                plateJobs[ks] = job;
            }
            if (!wait && !job.IsCompleted) return null;
            try { fit = job.Result; } catch (System.Exception e) { Debug.LogWarning("[GRAIN] bucket steel fit failed: " + e.GetBaseException().Message); fit = null; }
            if (plateFits.Count > 64) plateFits.Clear();
            plateFits[ks] = fit; plateJobs.Remove(ks);
            return fit;
        }

        /// <summary>The bucket's steel from its drawn faces. False if it can't be done (no readable mesh): the caller falls back on the grid.</summary>
        /// <summary>(tests) true: strips of steel closing the seam where a side meets the floor. OFF: on the 50 t they stopped clods
        /// falling out at the corner in the bucket test (1-2 a dig to none), but in the long drag 16 clods were left inside the steel.</summary>
        public static bool SeamFill = false;
        /// <summary>(tests) the strips the last bucket fitted got.</summary>
        public static int SeamStrips;

        bool GrainFitBoxes()
        {
            var fit = PlateFitFor(gFrame, gScale, true);
            if (fit == null || fit.boxes == null || fit.boxes.Count < 8) return false;
            gSteelBoxes = fit.boxes; GrainBoxCount = fit.boxes.Count; GrainEarPoints = fit.earTris; GrainCavityVolume = fit.volume; GrainStruckVolume = fit.struck; GrainHeapedVolume = fit.heaped; GrainFitNote = fit.note;
            FitCapacity(fit.heaped);
            if (gTool == null) return true;
            // (Dec 7 2026, "the back of the digging bucket still leaks dirt espeically if i just curl in and out a few times the dirt makes its way
            // out the back") a real bucket's back plate runs on up to its hinge; the drawn one's back wall stops low, and what was heaped over
            // it rolled off the back as it curled. An unseen plate in the back wall, standing up past its top as high as a heap reaches
            if (BackGuard && fit.hasLid && gSteelBoxes == fit.boxes)
            {
                float wide = fit.capMax.x - fit.capMin.x, th = Mathf.Max(0.04f, 0.035f * wide), rise = Mathf.Max(0.1f, fit.heapAbove * BackGuardRise);
                float yR = fit.lid.w, zB = fit.lid.x;
                var guard = new GrainTool.Box { c = new Vector3(0.5f * (fit.capMin.x + fit.capMax.x), yR - 0.5f * rise + 0.03f, zB - 0.5f * th), h = new Vector3(0.5f * wide + th, 0.5f * rise + 0.03f, 0.5f * th), q = Quaternion.identity };
                gSteelBoxes = new List<GrainTool.Box>(fit.boxes) { guard }; GrainBoxCount = gSteelBoxes.Count;
            }
            gTool.SetBoxes(gSteelBoxes);
            gTool.capMin = fit.capMin; gTool.capMax = fit.capMax; gTool.heapAbove = fit.heapAbove;
            gTool.hasLid = fit.hasLid; gTool.lid = fit.lid; gTool.lidTab = fit.hasLid ? fit.lidTab : null;
            // (the rim isn't level in this frame, the back wall's top is its low side: what's heaped over it counts whole, up to the teeth)
            gTool.mound = false; gTool.rimY = fit.rimY;
            gTool.carry = true;
            return true;
        }

        static PlateFit BuildPlateFit(List<Vector3> tri, int earTris, float k, float r, int maxBoxes, string who)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var fit = new PlateFit { earTris = earTris };
            List<GrainTool.Box> boxes;
            lock (fitLock)
            {
                boxes = GrainPlateFit.Fit(tri, k, maxBoxes);
                fit.note = $"{boxes.Count} plates from {GrainPlateFit.LastTris} triangles ({GrainPlateFit.LastClusters} flat patches, {GrainPlateFit.LastPaired} of them the second face of a plate; grid {GrainPlateFit.LastCell * 100f:0} cm; {earTris} triangles left out as the ears)";
            }
            fit.boxes = boxes;
            Vector3 lo = tri[0], hi = tri[0];
            for (int i = 1; i < tri.Count; i++) { lo = Vector3.Min(lo, tri[i]); hi = Vector3.Max(hi, tri[i]); }
            Vector3 size = hi - lo;
            // (the way before, if the room can't be found: the bucket's box)
            fit.capMin = new Vector3(lo.x + 2f * r, lo.y, lo.z + 2f * r); fit.capMax = new Vector3(hi.x - 2f * r, hi.y - 2f * r, hi.z - 2f * r);
            fit.heapAbove = 0.45f * size.y; fit.rimY = lo.y;
            if (boxes.Count >= 8) FindRoom(fit, boxes, lo, hi, k, r);
            float ms = (float)sw.Elapsed.TotalMilliseconds; GrainFitMs = ms;
            fit.note += $"; fitted in {ms:0} ms";
            Debug.Log("[GRAIN] bucket steel of the " + who + ": " + fit.note);
            return fit;
        }

        /// <summary>The room between the plates: down the middle of the bucket's width, every spot with steel behind it (toward the pin),
        /// in front of it (toward the teeth) and under it (the floor), and a cheek well off to each side.</summary>
        static void FindRoom(PlateFit fit, List<GrainTool.Box> boxes, Vector3 lo, Vector3 hi, float k, float r)
        {
            Vector3 size = hi - lo;
            var binv = new Quaternion[boxes.Count]; for (int i = 0; i < boxes.Count; i++) binv[i] = Quaternion.Inverse(boxes[i].q);
            float step = Mathf.Max(0.04f, 0.03f * k), far = size.magnitude + 1f, xc = 0.5f * (lo.x + hi.x);
            float zMin = float.MaxValue, zMax = float.MinValue, yBot = float.MinValue, yRim = float.MaxValue, xL = float.MaxValue, xR = float.MinValue, vol = 0f; int cells = 0;
            var colZ = new List<float>(); var colY = new List<float>();
            for (float z = lo.z + step * 0.5f; z < hi.z; z += step)
            {
                float colBot = float.MinValue;
                for (float y = lo.y + step * 0.5f; y < hi.y; y += step)
                {
                    var p = new Vector3(xc, y, z);
                    float tb = GrainPlateFit.Ray(boxes, binv, p, Vector3.back, far); if (tb >= far || tb <= 0f) continue;
                    float tf = GrainPlateFit.Ray(boxes, binv, p, Vector3.forward, far); if (tf >= far || tf <= 0f) continue;
                    float td = GrainPlateFit.Ray(boxes, binv, p, Vector3.up, far); if (td >= far || td <= 0f) continue;
                    float tl = GrainPlateFit.Ray(boxes, binv, p, Vector3.left, far), tr = GrainPlateFit.Ray(boxes, binv, p, Vector3.right, far);
                    if (tl >= far || tr >= far || tl + tr < 0.55f * size.x || Mathf.Min(tl, tr) < 0.2f * size.x) continue; // (between the hinge ears isn't the bucket's room)
                    cells++; vol += step * step * (tl + tr);
                    zMin = Mathf.Min(zMin, z - tb); zMax = Mathf.Max(zMax, z + tf); yBot = Mathf.Max(yBot, y + td); yRim = Mathf.Min(yRim, y - step * 0.5f);
                    xL = Mathf.Min(xL, xc - tl); xR = Mathf.Max(xR, xc + tr);
                    colBot = Mathf.Max(colBot, y + td);
                }
                if (colBot > float.MinValue) { colZ.Add(z); colY.Add(colBot); }
            }
            if (cells < 12) { fit.note += "; the room between them not found, the bucket's box used"; return; }
            // (on out to the teeth: the front of the floor runs up past the level of the back wall's top, and what lies on it there is in the bucket)
            fit.capMin = new Vector3(xL, yRim, zMin); fit.capMax = new Vector3(xR, yBot, Mathf.Max(zMax, hi.z - r));
            fit.rimY = yRim; fit.heapAbove = (yRim - lo.y) + 0.3f * (yBot - yRim);
            fit.volume = vol;
            // the floor from the back wall to the teeth, looked down on from out of the mouth; and what the bucket holds struck off level
            // from the back wall's top to the teeth (its real mouth: this frame's is tilted to it)
            colZ.Clear(); colY.Clear(); float struck = 0f, wide = xR - xL, yTop = lo.y - 0.1f;
            for (float z = zMin + step * 0.5f; z < hi.z; z += step)
            {
                float t = GrainPlateFit.Ray(boxes, binv, new Vector3(xc, yTop, z), Vector3.up, far);
                if (t >= far) continue;
                float yF = yTop + t;
                if (yF < yRim + 2.5f * step && z < zMin + 0.25f * (hi.z - zMin)) continue;   // (the top of the back wall itself)
                float yMouth = Mathf.Lerp(yRim, lo.y, Mathf.Clamp01((z - zMin) / Mathf.Max(1e-3f, hi.z - zMin)));
                if (yF > yMouth)
                {
                    var pm = new Vector3(xc, 0.5f * (yF + yMouth), z);
                    float tl = GrainPlateFit.Ray(boxes, binv, pm, Vector3.left, far), tr = GrainPlateFit.Ray(boxes, binv, pm, Vector3.right, far);
                    struck += step * (yF - yMouth) * (tl < far && tr < far ? tl + tr : wide);
                }
            }
            fit.struck = struck;
            // (and heaped, as buckets are rated: a heap at one in one on the struck load, hipped at its ends)
            { float len = Mathf.Sqrt((hi.z - zMin) * (hi.z - zMin) + (yRim - lo.y) * (yRim - lo.y)), a = Mathf.Min(wide, len), b = Mathf.Max(wide, len); fit.heaped = struck + a * a * (3f * b - a) / 12f; }
            // the floor from the back wall to the teeth, as a table of its depths (24 of them, joined by straight lines): what's
            // outside the steel under the belly isn't in the bucket
            {
                const int NT = GrainTool.LidN; var tab = new float[NT]; var ok = new bool[NT]; float z0 = zMin, z1 = hi.z; int good = 0;
                for (int i = 0; i < NT; i++)
                {
                    float z = Mathf.Lerp(z0, z1, i / (NT - 1f));
                    float t = GrainPlateFit.Ray(boxes, binv, new Vector3(xc, yTop, Mathf.Min(z, z1 - 0.3f * step)), Vector3.up, far);
                    if (t >= far) continue;
                    float yF = yTop + t;
                    if (yF < yRim + 2.5f * step && z < zMin + 0.25f * (hi.z - zMin)) continue;   // (the top of the back wall itself)
                    tab[i] = yF + 0.5f * r; ok[i] = true; good++;
                }
                if (good >= NT / 2)
                {
                    // (where nothing was found: as deep as the nearest place that was)
                    for (int i = 0; i < NT; i++)
                    {
                        if (ok[i]) continue;
                        int best = -1; for (int j = 0; j < NT; j++) if (ok[j] && (best < 0 || Mathf.Abs(j - i) < Mathf.Abs(best - i))) best = j;
                        tab[i] = tab[best];
                    }
                    fit.hasLid = true; fit.lid = new Vector4(z0, z1, lo.y, yRim); fit.lidTab = tab;   // (z, w: the mouth's line, from the back wall's top at z0 up to the teeth at z1)
                    // (Dec 4 2026, "MAKE SURE 100% that the clods do not phase through ... Or fall through the buckets onto the ground") where a
                    // side meets the floor, the fitted floor can stop short of the side plate (the 50 t's: its floor plates 1.44 m across, the
                    // room between its sides 1.66): a strip with no steel under it, and now and then a clod rolled to the corner in a curl and
                    // fell out there. Wherever the steel a little in from a side is missing or lower than the floor's middle, a strip of plate
                    // flush with the floor, from well in to the side plate (none of it stands up into the bucket's room)
                    if (SeamFill)
                    {
                        int added = 0; float th = 0.03f, w = Mathf.Max(0.15f, 4f * r); var strips = new List<GrainTool.Box>();
                        for (int s = -1; s <= 1; s += 2)
                        {
                            float xIn = s < 0 ? xL : xR;
                            for (int i = 0; i < NT - 1; i++)
                            {
                                float za = Mathf.Lerp(z0, z1, i / (NT - 1f)), zb = Mathf.Lerp(z0, z1, (i + 1) / (NT - 1f));
                                float ya = tab[i] - 0.5f * r, yb = tab[i + 1] - 0.5f * r, zm = 0.5f * (za + zb), ym = 0.5f * (ya + yb);
                                float t = GrainPlateFit.Ray(boxes, binv, new Vector3(xIn - s * 1.5f * r, yTop, zm), Vector3.up, far);
                                if (t < far && yTop + t <= ym + r) continue;   // (steel there, as high as the floor: no gap)
                                Vector3 dir = new Vector3(0f, yb - ya, zb - za); if (dir.sqrMagnitude < 1e-8f) continue;
                                var q = Quaternion.LookRotation(dir.normalized, Vector3.up);
                                Vector3 n = q * Vector3.up;
                                var c = new Vector3(xIn + s * (0.04f - 0.5f * (w + 0.04f)), ym, zm) + n * th;
                                strips.Add(new GrainTool.Box { c = c, h = new Vector3(0.5f * (w + 0.04f), th, 0.5f * dir.magnitude + 0.02f), q = q });
                                added++;
                            }
                        }
                        boxes.AddRange(strips);
                        if (added > 0) fit.note += $"; {added} strips closing where a side meets the floor";
                        SeamStrips = added;
                    }
                }
            }
            fit.note += $"; its room {vol:0.00} m3 level with the back wall's top, {struck:0.00} m3 struck off from there to the teeth, {fit.heaped:0.00} heaped; counted in {fit.capMin:0.00} .. {fit.capMax:0.00} and {fit.heapAbove:0.00} m of heap over it{(fit.hasLid ? ", its floor known from the back wall to the teeth" : ", its floor not found")}";
        }
    }
}
