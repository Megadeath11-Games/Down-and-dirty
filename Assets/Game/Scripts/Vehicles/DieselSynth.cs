using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// The excavator's voice from Groundbreak (our earthmoving game), made live instead of played from a recording:
    /// the diesel's firing note (a saw and a square an octave down, at the cylinders' firing rate) through a filter that
    /// opens as the engine takes load, combustion roughness (filtered noise) that grows with load, the turbo's whistle,
    /// the hydraulic pump's whine (its pitch climbs with the pressure and the revs) and the relief valve's squeal when
    /// the rams are held against something they can't move. The machine sets the targets each frame (Set); the sound
    /// glides to them. It plays through an AudioSource holding a clip of ones, so Unity's 3D distance and panning
    /// still apply (the filter multiplies the synthesised sound into what the source plays).
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class DieselSynth : MonoBehaviour
    {
        /// <summary>What the machine wants the sound to be (set from the game, read on the audio thread).</summary>
        public struct Targets
        {
            public float fireHz, lowpassHz, noise, turboHz, turbo, whineHz, whine, relief, level;
        }

        volatile bool live;
        Targets want;
        readonly Voice voice = new Voice();
        int rate = 48000;
        AudioSource src;
        static AudioClip ones;

        void Awake()
        {
            rate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
            src = GetComponent<AudioSource>();
            src.clip = Ones();
            src.loop = true;
            voice.Reset(rate);
        }

        public AudioSource Source => src;

        public void Set(in Targets t) { want = t; live = true; }

        void OnAudioFilterRead(float[] data, int channels)
        {
            if (!live) { System.Array.Clear(data, 0, data.Length); return; }
            voice.Render(data, channels, want, true);
        }

        static AudioClip Ones()
        {
            if (ones != null) return ones;
            const int n = 4410;
            var d = new float[n];
            for (int i = 0; i < n; i++) d[i] = 1f;
            ones = AudioClip.Create("SynthCarrier", n, 1, 44100, false);
            ones.SetData(d, 0);
            return ones;
        }

        /// <summary>(tests) render `seconds` of the voice at the given targets off the audio thread: its loudness (RMS) and the samples.</summary>
        public static float[] RenderOffline(Targets t, float seconds, int sampleRate, out float rms, Voice v = null)
        {
            v ??= new Voice();
            if (v.rate != sampleRate) v.Reset(sampleRate);
            int n = Mathf.Max(1, (int)(seconds * sampleRate));
            var d = new float[n];
            for (int i = 0; i < n; i++) d[i] = 1f;
            v.Render(d, 1, t, true);
            double s = 0; int from = n / 2; // (the second half: after the glide)
            for (int i = from; i < n; i++) s += d[i] * d[i];
            rms = Mathf.Sqrt((float)(s / Mathf.Max(1, n - from)));
            return d;
        }

        /// <summary>The synthesis itself (no Unity calls: it runs on the audio thread).</summary>
        public class Voice
        {
            public int rate;
            double ph1, ph2, phT, phW, phR;
            float lp1, lp2, lpOut1, lpOut2;          // engine lowpass (biquad state)
            float nb, nlp1;                          // noise: brown part, lowpass
            float bp1, bp2, bpOut1, bpOut2;          // relief bandpass state
            uint seed = 22222;
            // smoothed values
            float fire, lph, ng, th, tg, wh, wg, rg, lvl;
            bool primed;

            public void Reset(int sr) { rate = sr; primed = false; ph1 = ph2 = phT = phW = phR = 0; lp1 = lp2 = lpOut1 = lpOut2 = nb = nlp1 = bp1 = bp2 = bpOut1 = bpOut2 = 0f; }

            float Rand() { seed = seed * 1664525u + 1013904223u; return (seed >> 8) * (1f / 8388608f) - 1f; }

            static void Biquad(float f0, float q, int sr, bool band, out float b0, out float b1, out float b2, out float a1, out float a2)
            {
                f0 = Mathf.Clamp(f0, 20f, sr * 0.45f);
                float w = 2f * Mathf.PI * f0 / sr, cs = Mathf.Cos(w), al = Mathf.Sin(w) / (2f * q);
                float a0 = 1f + al;
                if (band) { b0 = al / a0; b1 = 0f; b2 = -al / a0; }
                else { b0 = (1f - cs) * 0.5f / a0; b1 = (1f - cs) / a0; b2 = b0; }
                a1 = -2f * cs / a0; a2 = (1f - al) / a0;
            }

            public void Render(float[] data, int channels, Targets t, bool multiply)
            {
                int frames = data.Length / Mathf.Max(1, channels);
                if (!primed) { fire = t.fireHz; lph = t.lowpassHz; ng = t.noise; th = t.turboHz; tg = t.turbo; wh = t.whineHz; wg = t.whine; rg = t.relief; lvl = t.level; primed = true; }
                // (glide like Groundbreak's setTargetAtTime: 80 ms, the relief valve 50 ms; coefficients once per block)
                float k = 1f - Mathf.Exp(-1f / (0.08f * rate)), kr = 1f - Mathf.Exp(-1f / (0.05f * rate));
                float blockK = 1f - Mathf.Pow(1f - k, frames), blockKr = 1f - Mathf.Pow(1f - kr, frames);
                float lphEnd = lph + (t.lowpassHz - lph) * blockK;
                Biquad(0.5f * (lph + lphEnd), 2f, rate, false, out float lb0, out float lb1, out float lb2, out float la1, out float la2);
                Biquad(1700f, 8f, rate, true, out float bb0, out float bb1, out float bb2, out float ba1, out float ba2);
                float nk = 1f - Mathf.Exp(-2f * Mathf.PI * 260f / rate); // noise lowpass, one pole at 260 Hz
                double inv = 1.0 / rate;
                for (int i = 0; i < frames; i++)
                {
                    fire += (t.fireHz - fire) * k; ng += (t.noise - ng) * k; th += (t.turboHz - th) * k; tg += (t.turbo - tg) * k;
                    wh += (t.whineHz - wh) * k; wg += (t.whine - wg) * k; lvl += (t.level - lvl) * k; rg += (t.relief - rg) * kr;
                    ph1 += fire * inv; if (ph1 >= 1.0) ph1 -= 1.0;
                    ph2 += fire * 0.5 * inv; if (ph2 >= 1.0) ph2 -= 1.0;
                    float saw = (float)(ph1 * 2.0 - 1.0), sq = ph2 < 0.5 ? 1f : -1f;
                    // firing note through the load filter
                    float x = saw * 0.5f + sq * 0.25f;
                    float y = lb0 * x + lb1 * lp1 + lb2 * lp2 - la1 * lpOut1 - la2 * lpOut2;
                    lp2 = lp1; lp1 = x; lpOut2 = lpOut1; lpOut1 = y;
                    // combustion roughness: white plus a brown rumble, lowpassed
                    float w = Rand(); nb = 0.97f * nb + 0.03f * w;
                    float nz = w * 0.5f + nb * 4f; nlp1 += (nz - nlp1) * nk;
                    // turbo whistle (sine), hydraulic whine (triangle), relief squeal (saw through a narrow band)
                    phT += th * inv; if (phT >= 1.0) phT -= 1.0;
                    phW += wh * inv; if (phW >= 1.0) phW -= 1.0;
                    phR += 1700.0 * inv; if (phR >= 1.0) phR -= 1.0;
                    float turbo = Mathf.Sin((float)(phT * 2.0 * Mathf.PI));
                    float tri = (float)(System.Math.Abs(phW - 0.5) * 4.0 - 1.0);
                    float rs = (float)(phR * 2.0 - 1.0);
                    float r = bb0 * rs + bb1 * bp1 + bb2 * bp2 - ba1 * bpOut1 - ba2 * bpOut2;
                    bp2 = bp1; bp1 = rs; bpOut2 = bpOut1; bpOut1 = r;
                    float s = y + nlp1 * ng + turbo * tg + tri * wg + r * rg;
                    s *= lvl;
                    // (Groundbreak ran it all through a compressor: a soft limit here)
                    s = s / (1f + Mathf.Abs(s));
                    for (int c = 0; c < channels; c++)
                    {
                        int j = i * channels + c;
                        data[j] = multiply ? data[j] * s : s;
                    }
                }
                lph = lphEnd;
            }
        }
    }
}
