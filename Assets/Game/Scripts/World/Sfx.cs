using FPSBase.Core;
using UnityEngine;

namespace FPSBase.World
{
    /// <summary>
    /// (Dec 2026, "just more particles and sound effects in general") One-shot sounds out in the world, made here (no audio files):
    /// a splash (you jumping in, a machine or a bucketful going into the water), the thud of a clod of dirt landing hard, and the
    /// knock of a stone. A handful of 3D sources reused for whichever is wanted; the same sound isn't played over and over at once.
    /// </summary>
    public static class Sfx
    {
        public enum Kind { SplashSmall, SplashBig, Thud, Knock }
        /// <summary>(tests) how many were asked for and played (batch mode plays nothing but still counts).</summary>
        public static int Asked, Played;
        public static readonly int[] AskedOf = new int[4];

        const int Sources = 10, Variants = 3;
        static AudioSource[] src;
        static float[] busyTill;
        static AudioClip[][] clips;
        static readonly float[] lastAt = new float[4];
        static GameObject host;

        /// <summary>A splash at `at`: `hard` 0..1 how hard it came in, `size` (m) how big what came in.</summary>
        public static void Splash(Vector3 at, float hard, float size)
        {
            float k = Mathf.Clamp01(size / 1.5f);
            Play(k > 0.45f ? Kind.SplashBig : Kind.SplashSmall, at, Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(hard)) * Mathf.Lerp(0.5f, 1f, k), Mathf.Lerp(1.25f, 0.8f, k), 0.06f);
        }

        /// <summary>A clod (`r` m) landing at `speed` m/s.</summary>
        public static void Thud(Vector3 at, float speed, float r)
        {
            float loud = Mathf.Clamp01((speed - 3f) / 7f) * Mathf.Clamp01(r / 0.12f + 0.2f);
            if (loud < 0.08f) return;
            Play(Kind.Thud, at, loud, Mathf.Lerp(1.3f, 0.75f, Mathf.Clamp01(r / 0.3f)), 0.05f);
        }

        /// <summary>A stone knocking on something at `speed` m/s.</summary>
        public static void Knock(Vector3 at, float speed, float size)
        {
            float loud = Mathf.Clamp01((speed - 1f) / 6f);
            if (loud < 0.08f) return;
            Play(Kind.Knock, at, loud, Mathf.Lerp(1.4f, 0.7f, Mathf.Clamp01(size / 0.8f)), 0.04f);
        }

        static void Play(Kind kind, Vector3 at, float volume, float pitch, float gap)
        {
            Asked++; AskedOf[(int)kind]++;
            float now = Time.time;
            if (now - lastAt[(int)kind] < gap) return; // (a shower of them at once is one sound)
            lastAt[(int)kind] = now;
            var cam = FPSBase.Mining.TuftRenderer.ActiveCamera();
            if (cam != null && (cam.transform.position - at).sqrMagnitude > 60f * 60f) return;
            Played++;
            if (Application.isBatchMode) return;
            if (src == null) Make();
            // the one that's free, else the one that finishes soonest
            int best = 0;
            for (int i = 1; i < Sources; i++) if (busyTill[i] < busyTill[best]) best = i;
            var s = src[best];
            var set = clips[(int)kind];
            var clip = set[Random.Range(0, set.Length)];
            s.transform.position = at;
            s.pitch = pitch * Random.Range(0.92f, 1.08f);
            s.volume = volume * GameSettings.EffectsVolume;
            s.clip = clip;
            s.Play();
            busyTill[best] = now + clip.length / Mathf.Max(0.3f, s.pitch);
        }

        static void Make()
        {
            host = new GameObject("World Sounds");
            Object.DontDestroyOnLoad(host);
            src = new AudioSource[Sources]; busyTill = new float[Sources];
            for (int i = 0; i < Sources; i++)
            {
                var go = new GameObject("Sound " + i);
                go.transform.SetParent(host.transform, false);
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false; s.spatialBlend = 1f; s.dopplerLevel = 0f;
                s.minDistance = 3f; s.maxDistance = 60f; s.rolloffMode = AudioRolloffMode.Linear;
                src[i] = s;
            }
            clips = new AudioClip[4][];
            for (int k = 0; k < 4; k++)
            {
                clips[k] = new AudioClip[Variants];
                for (int v = 0; v < Variants; v++) clips[k][v] = Build((Kind)k, v);
            }
        }

        // ---- the sounds, made up from noise and tones

        static AudioClip Build(Kind kind, int variant)
        {
            const int rate = 44100;
            var rng = new System.Random(variant * 977 + (int)kind * 31 + 11);
            float R() => (float)rng.NextDouble() * 2f - 1f;
            float len = kind switch { Kind.SplashBig => 1.1f, Kind.SplashSmall => 0.55f, Kind.Thud => 0.3f, _ => 0.14f };
            int n = (int)(rate * len);
            var d = new float[n];
            float lp = 0f, lp2 = 0f, hp = 0f, prev = 0f;
            // bubbles: little rising tones popping through a splash's tail
            int nb = kind == Kind.SplashBig ? 14 : kind == Kind.SplashSmall ? 7 : 0;
            var bAt = new float[nb]; var bHz = new float[nb];
            for (int b = 0; b < nb; b++) { bAt[b] = 0.05f + (float)rng.NextDouble() * len * 0.7f; bHz[b] = 500f + (float)rng.NextDouble() * 900f; }
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate, x = R(), y = 0f;
                switch (kind)
                {
                    case Kind.SplashSmall:
                    case Kind.SplashBig:
                    {
                        bool big = kind == Kind.SplashBig;
                        // the slap on the water, then the wash of it falling back
                        float slap = Mathf.Exp(-t * (big ? 18f : 30f)) * Mathf.Clamp01(t * 600f);
                        float wash = Mathf.Exp(-Mathf.Pow((t - (big ? 0.25f : 0.12f)) / (big ? 0.28f : 0.14f), 2f)) * 0.55f;
                        hp = 0.85f * (hp + x - prev); prev = x; // (hissy, not boomy)
                        lp += (hp - lp) * 0.35f;
                        y = lp * (slap + wash) * 0.9f;
                        for (int b = 0; b < nb; b++)
                        {
                            float bt = t - bAt[b];
                            if (bt < 0f || bt > 0.06f) continue;
                            y += Mathf.Sin(2f * Mathf.PI * bHz[b] * (1f + bt * 6f) * bt) * Mathf.Exp(-bt * 70f) * 0.22f;
                        }
                        break;
                    }
                    case Kind.Thud:
                    {
                        float hz = 62f + variant * 9f;
                        float body = Mathf.Sin(2f * Mathf.PI * hz * t * (1f - t * 0.6f)) * Mathf.Exp(-t * 22f);
                        lp += (x - lp) * 0.06f; lp2 += (lp - lp2) * 0.12f;
                        float crumble = lp2 * 3f * Mathf.Exp(-t * 14f) * Mathf.Clamp01(t * 300f);
                        y = (body * 0.8f + crumble * 0.7f) * Mathf.Clamp01(t * 900f);
                        break;
                    }
                    default:
                    {
                        // a stone: a couple of bright, quickly-dying tones and a click
                        float hz = 1400f + variant * 380f;
                        y = (Mathf.Sin(2f * Mathf.PI * hz * t) * 0.5f + Mathf.Sin(2f * Mathf.PI * hz * 1.71f * t) * 0.3f) * Mathf.Exp(-t * 55f)
                            + x * Mathf.Exp(-t * 400f) * 0.6f;
                        break;
                    }
                }
                d[i] = Mathf.Clamp(y, -1f, 1f);
            }
            // (no click at the end)
            for (int i = 0; i < 200 && i < n; i++) d[n - 1 - i] *= i / 200f;
            var c = AudioClip.Create($"{kind} {variant}", n, 1, rate, false);
            c.SetData(d, 0);
            return c;
        }
    }
}
