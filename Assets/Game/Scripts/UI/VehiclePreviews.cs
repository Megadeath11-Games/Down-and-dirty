using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FPSBase.UI
{
    /// <summary>
    /// Shop pictures of the machines: each one is set up on its own high above the map (its scripts and physics
    /// taken off: just the model), photographed by a camera that only sees it, and the picture kept for the shop.
    /// Pictures are saved to disk per build, so this only happens the first time a build opens the shop.
    /// </summary>
    public class VehiclePreviews : MonoBehaviour
    {
        public const int Width = 512, Height = 320;
        public static readonly Color Background = new(0.16f, 0.115f, 0.075f, 1f);

        static VehiclePreviews inst;
        static readonly Dictionary<GameObject, Texture2D> done = new();
        static readonly HashSet<GameObject> queued = new();
        static readonly Queue<(GameObject prefab, string name)> todo = new();
        const int Layer = 30; // nothing else in the game uses it: the preview camera sees only this

        /// <summary>The machine's picture, or null while it's being made (it's queued the first time you ask).</summary>
        public static Texture2D Get(GameObject prefab, string name)
        {
            if (prefab == null) return null;
            if (done.TryGetValue(prefab, out var t)) return t;
            if (queued.Contains(prefab)) return null;
            queued.Add(prefab);
            if (TryLoad(name, out t)) { done[prefab] = t; return t; }
            if (Application.isBatchMode && SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return null;
            if (inst == null)
            {
                var go = new GameObject("Vehicle Previews");
                DontDestroyOnLoad(go);
                inst = go.AddComponent<VehiclePreviews>();
            }
            todo.Enqueue((prefab, name));
            return null;
        }

        /// <summary>Pictures still to make.</summary>
        public static int Pending => todo.Count;

        // ------------------------------------------------------------------ the map's pictures, from straight above

        /// <summary>The map's pictures: square, this many pixels a side.</summary>
        public const int TopRes = 192;
        /// <summary>How much more than the machine's length (or width) a map picture covers, as the map draws its icons.</summary>
        public const float TopMargin = 1.15f;
        static readonly Dictionary<string, Texture2D> tops = new();
        static readonly Dictionary<string, float> topScale = new();
        static readonly HashSet<string> topQueued = new();
        static readonly Queue<(Component src, string key)> topTodo = new();
        static readonly Dictionary<Component, string> topKeys = new();
        /// <summary>(tests) map pictures made, and still to make.</summary>
        public static int TopsMade;
        public static int TopsPending => topTodo.Count;

        /// <summary>
        /// (Dec 4 2026, "update map quality and vehicle models to the new models to show colours") The map's picture of this machine
        /// or trailer: the model itself in its own paint, seen from straight above with its front at the top, the background clear,
        /// covering <see cref="TopMargin"/> times its length. Null while it's being made (queued the first time you ask); one for each
        /// model and paint, made from the first one of them asked for.
        /// </summary>
        public static Texture2D Top(Component c, string name) => Top(c, name, out _);
        /// <summary>The same, and how many times bigger than its length to draw it (more than 1 when its middle isn't where it stands).</summary>
        public static Texture2D Top(Component c, string name, out float scale)
        {
            scale = 1f;
            if (c == null) return null;
            if (Application.isBatchMode && SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return null;
            if (!topKeys.TryGetValue(c, out var key)) { key = TopKey(c, name); topKeys[c] = key; if (topKeys.Count > 400) topKeys.Clear(); }
            if (tops.TryGetValue(key, out var t)) { scale = topScale.TryGetValue(key, out float k) ? k : 1f; return t; }
            if (!topQueued.Add(key)) return null;
            if (inst == null)
            {
                var go = new GameObject("Vehicle Previews");
                DontDestroyOnLoad(go);
                inst = go.AddComponent<VehiclePreviews>();
            }
            topTodo.Enqueue((c, key));
            return null;
        }

        /// <summary>The model and its paint: the name, and the colour of each of its materials.</summary>
        static string TopKey(Component c, string name)
        {
            var sb = new System.Text.StringBuilder(name ?? c.name);
            var seen = new HashSet<Material>();
            foreach (var r in c.GetComponentsInChildren<MeshRenderer>(true))
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || !seen.Add(m)) continue;
                    Color col = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.color : Color.white;
                    sb.Append('|').Append(m.name.Replace(" (Instance)", "")).Append(':').Append(ColorUtility.ToHtmlStringRGB(col));
                }
            return sb.ToString();
        }

        Camera topCam;
        RenderTexture topRt;
        HDAdditionalCameraData topHd;
        bool topRunning;

        void TopSetup()
        {
            Setup(); // (the look: the steady exposure, no fog)
            if (topCam != null) return;
            topRt = new RenderTexture(TopRes, TopRes, 24, RenderTextureFormat.ARGB32) { name = "Map picture", antiAliasing = 1 };
            var go = new GameObject("Map Picture Camera");
            go.transform.SetParent(transform, false);
            topCam = go.AddComponent<Camera>();
            topCam.cullingMask = 1 << Layer;
            topCam.orthographic = true;
            topCam.targetTexture = topRt;
            topCam.enabled = false;
            topHd = go.AddComponent<HDAdditionalCameraData>();
            topHd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
            topHd.backgroundColorHDR = Color.black;
            topHd.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            topHd.volumeLayerMask = ~0;
        }

        IEnumerator TopWork()
        {
            topRunning = true;
            TopSetup();
            int index = 0;
            while (topTodo.Count > 0)
            {
                var (src, key) = topTodo.Dequeue();
                GameObject holder = null;
                try { if (src != null) holder = Stage(src.gameObject, 0, true); }
                catch (System.Exception e) { Debug.LogWarning($"[Previews] map picture of {key}: {e.Message}"); }
                if (holder == null) { topQueued.Remove(key); continue; }
                holder.transform.position = new Vector3(index % 6 * 80f - 200f, 2400f, 2400f + index / 6 % 6 * 80f); index++;
                float scale = FrameTop(holder);
                // against black, then against white: what's the background shows how clear each pixel is
                topHd.backgroundColorHDR = Color.black;
                topCam.enabled = true;
                for (int i = 0; i < 3; i++) yield return null;
                yield return new WaitForEndOfFrame();
                var dark = Read(topRt);
                topHd.backgroundColorHDR = Color.white;
                for (int i = 0; i < 2; i++) yield return null;
                yield return new WaitForEndOfFrame();
                var light = Read(topRt);
                topCam.enabled = false;
                Destroy(holder);
                var t = Cutout(dark, light, key);
                if (t != null) { tops[key] = t; topScale[key] = scale; TopsMade++; }
                yield return null;
            }
            topRunning = false;
        }

        /// <summary>
        /// Straight down on it, its front at the top, centred where it stands, covering <see cref="TopMargin"/> times its length or width
        /// (more, if its middle is off where it stands: how many times more is returned).
        /// </summary>
        float FrameTop(GameObject holder)
        {
            // (its size as the map measures it: the model's own box, from its root)
            var root = holder.transform.GetChild(0);
            bool any = false; var lb = new Bounds();
            foreach (var r in holder.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || !(r is MeshRenderer)) continue; // (as the map measures it)
                var b = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var l = root.InverseTransformPoint(corner);
                    if (!any) { lb = new Bounds(l, Vector3.zero); any = true; } else lb.Encapsulate(l);
                }
            }
            if (!any) lb = new Bounds(Vector3.zero, Vector3.one * 4f);
            float len = Mathf.Max(lb.size.x, lb.size.z, 1f);
            // (the map puts the icon's middle where the machine stands: the picture is centred there, wide enough for the far end)
            float reach = Mathf.Max(Mathf.Max(-lb.min.x, lb.max.x), Mathf.Max(-lb.min.z, lb.max.z)) * 2f;
            float span = Mathf.Max(len, reach);
            Vector3 c = root.position;
            topCam.orthographicSize = span * TopMargin * 0.5f;
            topCam.transform.position = c + Vector3.up * (lb.max.y + 20f);
            topCam.transform.rotation = Quaternion.LookRotation(Vector3.down, root.forward);
            topCam.nearClipPlane = 1f; topCam.farClipPlane = lb.size.y + 60f;
            return span / len;
        }

        static Color32[] Read(RenderTexture rt)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            t.Apply(false);
            RenderTexture.active = prev;
            var px = t.GetPixels32();
            Destroy(t);
            return px;
        }

        /// <summary>The machine on a clear background (from the same picture against black and against white), outlined dark.</summary>
        static Texture2D Cutout(Color32[] dark, Color32[] light, string name)
        {
            int n = TopRes;
            // (what the black and the white backgrounds came out as, from a corner)
            float bd = (dark[0].r + dark[0].g + dark[0].b) / 765f, bl = (light[0].r + light[0].g + light[0].b) / 765f;
            float gap = bl - bd;
            var o = new Color32[n * n];
            int solid = 0;
            for (int i = 0; i < o.Length; i++)
            {
                float a;
                if (gap > 0.15f)
                {
                    float d = (dark[i].r + dark[i].g + dark[i].b) / 765f, l = (light[i].r + light[i].g + light[i].b) / 765f;
                    a = Mathf.Clamp01(1f - (l - d) / gap);
                }
                else a = dark[i].r + dark[i].g + dark[i].b > 9 ? 1f : 0f; // (the white didn't show: whatever isn't black)
                if (a < 0.04f) { o[i] = new Color32(0, 0, 0, 0); continue; }
                solid++;
                // (seen against black, a part-clear pixel is its colour times how solid it is)
                float k = 1f / Mathf.Max(a, 0.05f);
                o[i] = new Color32((byte)Mathf.Min(255f, (dark[i].r - bd * 255f * (1f - a)) * k), (byte)Mathf.Min(255f, (dark[i].g - bd * 255f * (1f - a)) * k), (byte)Mathf.Min(255f, (dark[i].b - bd * 255f * (1f - a)) * k), (byte)(a * 255f));
            }
            if (solid < 20) return null;
            // a dark edge round it (two pixels) so it reads on any ground
            var outline = new Color32(16, 12, 10, 255);
            for (int pass = 0; pass < 2; pass++)
            {
                var src = (Color32[])o.Clone();
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        int i = y * n + x;
                        if (src[i].a > 128) continue;
                        byte m = 0;
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int xx = x + dx, yy = y + dy;
                                if (xx >= 0 && yy >= 0 && xx < n && yy < n && src[yy * n + xx].a > m) m = src[yy * n + xx].a;
                            }
                        if (m <= 128) continue;
                        var e = Color32.Lerp(outline, src[i], src[i].a / 255f);
                        o[i] = new Color32(e.r, e.g, e.b, (byte)Mathf.Max(src[i].a, pass == 0 ? 230 : 150));
                    }
            }
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Map picture " + name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 2 };
            t.SetPixels32(o); t.Apply(true, true);
            return t;
        }

        static string Folder => Path.Combine(Application.persistentDataPath, "Previews", Application.isEditor ? "editor" : Application.buildGUID);
        static string FileFor(string name)
        {
            var safe = new System.Text.StringBuilder();
            foreach (char c in name) safe.Append(char.IsLetterOrDigit(c) ? c : '_');
            return Path.Combine(Folder, safe + ".png");
        }

        static bool TryLoad(string name, out Texture2D t)
        {
            t = null;
            if (Application.isEditor) return false; // the editor rebuilds the machines: always fresh pictures
            try
            {
                string f = FileFor(name);
                if (!File.Exists(f)) return false;
                t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = name };
                if (!t.LoadImage(File.ReadAllBytes(f))) { Destroy(t); t = null; return false; }
                return true;
            }
            catch { return false; }
        }

        Camera cam;
        RenderTexture rt;
        bool running;

        void Update()
        {
            if (!running && todo.Count > 0) StartCoroutine(Work());
            if (!topRunning && topTodo.Count > 0) StartCoroutine(TopWork());
        }

        IEnumerator Work()
        {
            running = true;
            Setup();
            int index = 0;
            while (todo.Count > 0)
            {
                var (prefab, name) = todo.Dequeue();
                Texture2D tex = null;
                GameObject holder = null;
                try { holder = Stage(prefab, index++); }
                catch (System.Exception e) { Debug.LogWarning($"[Previews] {name}: {e.Message}"); }
                if (holder != null)
                {
                    Frame(holder);
                    cam.enabled = true;
                    // a few frames so the lighting and the tracks settle
                    for (int i = 0; i < 4; i++) yield return null;
                    yield return new WaitForEndOfFrame();
                    tex = Grab(name);
                    cam.enabled = false;
                    Destroy(holder);
                }
                if (tex != null)
                {
                    done[prefab] = tex;
                    try { Directory.CreateDirectory(Folder); File.WriteAllBytes(FileFor(name), tex.EncodeToPNG()); }
                    catch (System.Exception e) { Debug.LogWarning($"[Previews] couldn't save {name}: {e.Message}"); }
                }
                yield return null;
            }
            running = false;
        }

        void Setup()
        {
            if (cam != null) return;
            rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "Vehicle preview", antiAliasing = 1 };
            var go = new GameObject("Preview Camera");
            go.transform.SetParent(transform, false);
            cam = go.AddComponent<Camera>();
            cam.cullingMask = 1 << Layer;
            cam.fieldOfView = 26f;
            cam.nearClipPlane = 0.3f; cam.farClipPlane = 400f;
            cam.targetTexture = rt;
            cam.enabled = false;
            var hd = go.AddComponent<HDAdditionalCameraData>();
            hd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
            hd.backgroundColorHDR = Background.linear;
            hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            hd.volumeLayerMask = ~0;

            // its own look: steady exposure (the dark backdrop would fool the auto exposure), no clouds or fog
            var vgo = new GameObject("Preview Volume") { layer = Layer };
            vgo.transform.SetParent(transform, false);
            var vol = vgo.AddComponent<Volume>();
            vol.isGlobal = true; vol.priority = 100f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var ex = profile.Add<Exposure>(true);
            ex.mode.value = ExposureMode.Fixed; ex.fixedExposure.value = 13.2f;
            profile.Add<VolumetricClouds>(true).enable.value = false;
            profile.Add<Fog>(true).enabled.value = false;
            profile.Add<Bloom>(true).intensity.value = 0f; // (the map's pictures are cut out by their edges: no glow round them)
            vol.sharedProfile = profile;
        }

        /// <summary>A copy of the machine with only what you see: no scripts (except the track belts), no physics.</summary>
        GameObject Stage(GameObject prefab, int index, bool asIs = false)
        {
            var holder = new GameObject("Preview of " + prefab.name);
            holder.SetActive(false);
            holder.transform.SetParent(transform, false);
            holder.transform.position = new Vector3(index % 8 * 60f - 210f, 2400f, -2000f - index / 8 * 60f);
            var m = Instantiate(prefab, holder.transform);
            m.transform.localPosition = Vector3.zero; m.transform.localRotation = Quaternion.identity;
            if (asIs) m.SetActive(true); // (a copy of one in the world, arms and all as they are now: the holder keeps it asleep)
            foreach (var mb in m.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb is FPSBase.Vehicles.TrackAnimator ta) { ta.drawDistance = 1e6f; continue; }
                // (the trucks stand their tyres up from the wheel's pose every frame, a quarter turn about the axle's
                // length: with the script gone the picture showed them lying sideways)
                if (mb is FPSBase.Vehicles.DumpPickup dp && dp.wheelVisuals != null)
                    foreach (var wv in dp.wheelVisuals) if (wv != null) wv.rotation = m.transform.rotation * Quaternion.Euler(0f, 0f, 90f);
                DestroyImmediate(mb);
            }
            foreach (var j in m.GetComponentsInChildren<Joint>(true)) DestroyImmediate(j);
            foreach (var w in m.GetComponentsInChildren<WheelCollider>(true)) DestroyImmediate(w);
            foreach (var c in m.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
            foreach (var r in m.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(r);
            foreach (var c in m.GetComponentsInChildren<Camera>(true)) DestroyImmediate(c);
            foreach (var l in m.GetComponentsInChildren<Light>(true)) DestroyImmediate(l);
            foreach (var a in m.GetComponentsInChildren<AudioSource>(true)) DestroyImmediate(a);
            foreach (var a in m.GetComponentsInChildren<AudioListener>(true)) DestroyImmediate(a);
            foreach (var l in m.GetComponentsInChildren<LineRenderer>(true)) l.enabled = false;
            foreach (var t in m.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            holder.SetActive(true);
            return holder;
        }

        /// <summary>A three-quarter view from the front right, a little above, the whole machine in frame.</summary>
        void Frame(GameObject holder)
        {
            bool any = false; var b = new Bounds();
            foreach (var r in holder.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is LineRenderer || r is ParticleSystemRenderer) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            if (!any) b = new Bounds(holder.transform.position, Vector3.one * 4f);
            Vector3 dir = new Vector3(0.78f, 0.42f, 1f).normalized; // front (+z) right, above
            float aspect = (float)Width / Height;
            float halfV = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
            float halfH = Mathf.Atan(Mathf.Tan(halfV) * aspect);
            float radius = b.extents.magnitude;
            float dist = radius / Mathf.Sin(Mathf.Min(halfV, halfH)) * 0.92f;
            cam.transform.position = b.center + dir * dist;
            cam.transform.rotation = Quaternion.LookRotation(b.center - cam.transform.position);
        }

        Texture2D Grab(string name)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(Width, Height, TextureFormat.RGBA32, false) { name = name };
            t.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            return t;
        }
    }
}
