using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// A machine's sound: the diesel (an idle loop and a working loop, crossfaded and pitched with the revs),
    /// the hydraulic pump whining while the rams move, a strained groan when they push hard (digging), the blade
    /// scraping the ground, and the tracks clanking. Bigger machines sound lower. Clips are in Resources/Audio/SFX
    /// (made for the game); if they're missing, a built-in diesel loop is used. Quiet when nobody is in the seat.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class EngineAudio : MonoBehaviour
    {
        public float basePitch = 1f;
        float rpm, hyd, strain, scrape, rpmWas;
        bool tracked;
        AudioSource src, high, whine, groan, scraper, clank;
        static AudioClip clip, idleC, highC, whineC, strainC, scrapeC, clankC;
        static bool loaded;

        public static EngineAudio Attach(VehicleBase v)
        {
            var e = v.gameObject.AddComponent<EngineAudio>();
            var rb = v.GetComponent<Rigidbody>();
            float t = rb != null ? rb.mass / 1000f : 5f;
            e.basePitch = Mathf.Clamp(1.35f - Mathf.Log10(Mathf.Max(1f, t)) * 0.38f, 0.6f, 1.35f);
            e.tracked = v.GetComponentInChildren<TrackAnimator>(true) != null;
            // the excavators sound like Groundbreak's: a live diesel and hydraulics that load up as they dig
            if (v is MiniExcavator) e.UseSynth();
            if (v.vehicleCamera != null && v.vehicleCamera.GetComponentInChildren<AudioListener>(true) == null)
                v.vehicleCamera.gameObject.AddComponent<AudioListener>();
            return e;
        }

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            idleC = Resources.Load<AudioClip>("Audio/SFX/diesel_idle");
            highC = Resources.Load<AudioClip>("Audio/SFX/diesel_high");
            whineC = Resources.Load<AudioClip>("Audio/SFX/hydraulic_whine");
            strainC = Resources.Load<AudioClip>("Audio/SFX/hydraulic_strain");
            scrapeC = Resources.Load<AudioClip>("Audio/SFX/dig_scrape");
            clankC = Resources.Load<AudioClip>("Audio/SFX/track_clank");
        }

        void Awake()
        {
            Load();
            src = GetComponent<AudioSource>();
            Setup(src, idleC != null ? idleC : Clip());
            if (highC != null) high = Layer("Engine (working)", highC);
            if (whineC != null) whine = Layer("Hydraulics", whineC);
            if (strainC != null) groan = Layer("Hydraulics (strain)", strainC);
            if (scrapeC != null) scraper = Layer("Blade scrape", scrapeC);
            if (clankC != null) clank = Layer("Tracks", clankC);
        }

        AudioSource Layer(string name, AudioClip c)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            Setup(s, c);
            return s;
        }

        /// <summary>
        /// How much of the sound comes from where the machine is (1) rather than straight in your ears (0). In the seat a
        /// little of it is all round you; any other machine is wholly out there, so it fades to nothing with distance.
        /// (It was 0.8 for every machine: a fifth of a friend's truck was heard as loud from right across the map.)
        /// </summary>
        public float Blend3D { get; private set; } = 1f;
        VehicleBase veh; AudioSource[] all;
        void Place3D()
        {
            if (veh == null) veh = GetComponent<VehicleBase>();
            float want = veh != null && veh.Occupied && !veh.NetRemote ? 0.8f : 1f;
            if (all != null && Mathf.Approximately(want, Blend3D)) return;
            Blend3D = want;
            all = GetComponentsInChildren<AudioSource>(true);
            foreach (var s in all) if (s != null) s.spatialBlend = want;
        }

        static void Setup(AudioSource s, AudioClip c)
        {
            s.clip = c;
            s.loop = true;
            s.playOnAwake = false;
            s.spatialBlend = 1f;
            s.minDistance = 5f;
            s.maxDistance = 90f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.dopplerLevel = 0f;
            s.volume = 0f;
            if (c != null) s.time = Random.Range(0f, c.length * 0.9f);
        }

        /// <summary>Called by the vehicle every frame. work 0..1, speed m/s.</summary>
        public void Drive(bool running, float work, float speed) => Drive(running, work, speed, 0f, 0f, 0f);

        /// <summary>
        /// hydraulic: how much the rams are moving (0..1). push: how hard they're working against the ground
        /// (digging, 0..1). blade: a blade or bucket edge scraping along the ground (0..1).
        /// </summary>
        public void Drive(bool running, float work, float speed, float hydraulic, float push, float blade)
        {
            float dt = Time.deltaTime;
            if (TestRunning) running = true;
            Place3D();
            // (a hard dig revs it up too: the pump wants the flow)
            float pw = UsingSynth && pIn > 0f ? pIn : 0f;
            float target = running ? Mathf.Clamp01(Mathf.Max(Mathf.Max(work, speed / 10f), pw)) : 0f;
            rpm = Mathf.MoveTowards(rpm, target, dt * (target > rpm ? 1.6f : 0.9f));
            // (a stab of the throttle: the revs climbing fast, a black puff out of the stack)
            if (dt > 0f) Kick = Mathf.Max(Kick - dt * 1.5f, Mathf.Clamp01((rpm - rpmWas) / dt * 0.35f));
            rpmWas = rpm;
            hyd = Mathf.MoveTowards(hyd, running ? Mathf.Clamp01(hydraulic) : 0f, dt * (hydraulic > hyd ? 6f : 3f));
            strain = Mathf.MoveTowards(strain, running ? Mathf.Clamp01(push) : 0f, dt * (push > strain ? 5f : 2f));
            scrape = Mathf.MoveTowards(scrape, running ? Mathf.Clamp01(blade) : 0f, dt * (blade > scrape ? 6f : 3f));
            float vol = FPSBase.Core.GameSettings.EngineVolume;
            float level = Mathf.Lerp(0.26f, 0.62f, rpm);
            Running = running;
            if (UsingSynth)
            {
                DriveSynth(running, dt, speed, hyd, strain, vol);
                Set(src, false, 0f, 1f); Set(high, false, 0f, 1f); Set(whine, false, 0f, 1f); Set(groan, false, 0f, 1f);
                Set(scraper, running, scrape * 0.4f * vol, Mathf.Lerp(0.8f, 1.1f, Mathf.Clamp01(speed / 3f)));
                float trs = tracked ? Mathf.Clamp01(speed / 2.2f) : 0f;
                Set(clank, running, trs * 0.32f * vol, Mathf.Lerp(0.55f, 1.6f, Mathf.Clamp01(speed / 4.5f)) * Mathf.Lerp(0.85f, 1.1f, basePitch - 0.6f));
                return;
            }
            // (the recorded engines: loaded by the revs and the push, for the smoke and the gauges)
            demandNow = running ? Mathf.Clamp01(rpm * 0.55f + strain * 0.6f + scrape * 0.15f) : 0f;
            load += (demandNow - load) * Mathf.Min(1f, dt * 4f);
            if (synth != null) { pIn = -1f; rIn = 0f; Set(synth.Source, false, 0f, 1f); }
            if (high != null)
            {
                // idle loop at low revs, the working loop as it revs up
                float x = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 0.8f, rpm));
                Set(src, running, level * (1f - x * 0.85f) * vol, basePitch * Mathf.Lerp(0.92f, 1.45f, rpm));
                Set(high, running, level * x * vol, basePitch * Mathf.Lerp(0.72f, 1.12f, rpm));
            }
            else Set(src, running, level * vol, basePitch * Mathf.Lerp(0.8f, 1.75f, rpm));
            float hp = Mathf.Lerp(0.65f, 1f, basePitch) * Mathf.Lerp(0.85f, 1.2f, rpm);
            Set(whine, running, hyd * 0.22f * vol, hp * Mathf.Lerp(0.95f, 1.08f, hyd));
            Set(groan, running, strain * Mathf.Max(hyd, 0.4f) * 0.2f * vol, hp * Mathf.Lerp(0.9f, 1.05f, strain));
            Set(scraper, running, scrape * 0.4f * vol, Mathf.Lerp(0.8f, 1.1f, Mathf.Clamp01(speed / 3f)));
            float tr = tracked ? Mathf.Clamp01(speed / 2.2f) : 0f;
            Set(clank, running, tr * 0.32f * vol, Mathf.Lerp(0.55f, 1.6f, Mathf.Clamp01(speed / 4.5f)) * Mathf.Lerp(0.85f, 1.1f, basePitch - 0.6f));
        }

        // ------------------------------------------------------------------ Groundbreak's excavator voice
        /// <summary>(tests, settings) false: the excavators play the recorded diesel and hydraulics, the old way.</summary>
        public static bool GroundbreakSound = true;
        /// <summary>(tests) every machine's engine runs, nobody in the seat.</summary>
        public static bool TestRunning;
        /// <summary>Overall loudness of the synthesised voice next to the other sounds.</summary>
        public static float SynthGain = 0.9f;
        DieselSynth synth;
        public int cylinders = 6;
        public float idleRpm = 950f, maxRpm = 1800f;
        float pIn = -1f, rIn, pressure, load, rpmNow = 950f, demandNow;
        /// <summary>The engine's revs (rpm) and how hard it's loaded (0..1): the smoke follows the load.</summary>
        public float Rpm => rpmNow;
        public float EngineLoad => load;
        /// <summary>The revs from idle (0) to flat out (1), and how sharply they're climbing just now (0..1).</summary>
        public float Revs01 => rpm;
        public float Kick { get; private set; }
        /// <summary>0..1: the hydraulic pressure the sound is at (the pump whine climbs with it).</summary>
        public float Pressure => pressure;
        public bool Running { get; private set; }
        public bool UsingSynth => synth != null && GroundbreakSound;
        public DieselSynth.Targets LastTargets { get; private set; }

        /// <summary>Use Groundbreak's live diesel and hydraulics instead of the recordings (the excavators).</summary>
        public void UseSynth()
        {
            if (synth != null) return;
            var go = new GameObject("Engine (Groundbreak)");
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            Setup(s, null);
            synth = go.AddComponent<DieselSynth>();
        }

        /// <summary>
        /// This frame's hydraulic pressure (0..1: 1 = the pump at full pressure, digging as hard as it can) and
        /// whether the relief valve is blowing (a ram held against something it can't move). Set before Drive.
        /// </summary>
        public void Hydraulics(float pressure01, float relief01) { pIn = pressure01; rIn = relief01; }

        void DriveSynth(bool running, float dt, float speed, float hydraulic, float push, float vol)
        {
            float p = pIn >= 0f ? pIn : push;
            float relief = rIn;
            pIn = -1f; rIn = 0f;
            if (!running) { p = 0f; relief = 0f; }
            // (the gauge needle: Groundbreak's 0.25 a hydraulic step at 60 Hz)
            pressure += (Mathf.Clamp01(p) - pressure) * Mathf.Min(1f, dt * 15f);
            float travel = Mathf.Clamp01(speed / 2f);
            float demand = Mathf.Clamp(hydraulic * 0.35f + pressure * 0.6f + travel * 0.2f, 0f, 1.2f);
            demandNow = running ? demand : 0f;
            load += (Mathf.Clamp01(demandNow) - load) * Mathf.Min(1f, dt * 4f);
            // the governor holds the revs the work asks for (auto idle when the levers are let go); the load drags them
            // down (the diesel lugs under a hard dig)
            float want = running ? idleRpm + (maxRpm - idleRpm) * rpm - 160f * Mathf.Clamp(demandNow, 0f, 1.3f) : idleRpm * 0.6f;
            rpmNow += (want - rpmNow) * Mathf.Min(1f, dt * 3f);
            // bigger machines sound lower: the 20 t is Groundbreak's (its pitch here is 0.86)
            float ps = basePitch / 0.86f, ph = Mathf.Sqrt(ps);
            var t = new DieselSynth.Targets
            {
                fireHz = rpmNow / 60f * (cylinders / 2f) * ps,
                lowpassHz = (180f + load * 900f + rpmNow * 0.15f) * ph,
                noise = 0.25f + load * 0.6f,
                turboHz = (1800f + rpmNow * 2.2f) * ph,
                turbo = 0.015f * load,
                // (the pump whine: louder than Groundbreak's, and loudest at full pressure, so you hear it load up)
                whineHz = (380f + pressure * 260f + rpmNow * 0.05f) * ph,
                whine = (0.03f + 0.05f * pressure) * Mathf.Min(1f, Mathf.Max(demandNow, hyd)),
                relief = relief > 0.5f ? 0.05f : 0f,
                level = (0.22f + load * 0.35f) * SynthGain,
            };
            LastTargets = t;
            synth.Set(t);
            var s = synth.Source;
            float v = running ? vol : Mathf.MoveTowards(s.volume, 0f, dt);
            if (v > 0.002f && !s.isPlaying) s.Play();
            s.volume = v;
            s.pitch = 1f;
            if (v <= 0.002f && s.isPlaying) s.Stop();
        }

        static void Set(AudioSource s, bool running, float volume, float pitch)
        {
            if (s == null) return;
            if (!running) volume = Mathf.MoveTowards(s.volume, 0f, Time.deltaTime);
            if (volume > 0.002f && !s.isPlaying) s.Play();
            s.volume = volume;
            s.pitch = pitch;
            if (volume <= 0.002f && s.isPlaying) s.Stop();
        }

        static AudioClip Clip()
        {
            if (clip != null) return clip;
            const int rate = 22050, n = rate; // 1 s, every frequency a whole number of Hz so it loops cleanly
            var d = new float[n];
            var rng = new System.Random(5);
            float lp = 0f, peak = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float s = 0f;
                for (int h = 1; h <= 7; h++) s += Mathf.Sin(2f * Mathf.PI * 32f * h * t + h * 1.3f) / h;
                float knock = Mathf.Pow(Mathf.Abs(Mathf.Sin(Mathf.PI * 64f * t)), 12f); // firing pulses
                lp += ((float)rng.NextDouble() * 2f - 1f - lp) * 0.08f;                  // low rumble noise
                d[i] = s * 0.45f + knock * 0.6f + lp * 0.9f;
                peak = Mathf.Max(peak, Mathf.Abs(d[i]));
            }
            for (int i = 0; i < n; i++) d[i] = d[i] / peak * 0.8f;
            // fade the noise seam
            for (int i = 0; i < 200; i++) { float f = i / 200f; d[n - 1 - i] = Mathf.Lerp(d[i], d[n - 1 - i], f); }
            clip = AudioClip.Create("DieselEngine", n, 1, rate, false);
            clip.SetData(d, 0);
            return clip;
        }
    }
}
