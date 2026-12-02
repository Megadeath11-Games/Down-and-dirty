using FPSBase.Mining;
using UnityEngine;

namespace FPSBase.World
{
    /// <summary>
    /// (Dec 2026, "make sure the erosion has particles") What the water's washing off and carrying, to see: bits of dirt kicked up where
    /// it's cutting, and bits going along in it, under the top and on it, with the current, as thick as the silt it's carrying. Drawn
    /// only near you. One shared particle system (as PourFx's).
    /// </summary>
    public static class SiltFx
    {
        static ParticleSystem ps;
        static float carry;
        static int frame = -1, madeThisFrame;
        const int PerFrame = 30;
        /// <summary>(tests) bits made so far.</summary>
        public static int Made;

        static ParticleSystem System
        {
            get
            {
                if (ps != null) return ps;
                var go = new GameObject("SiltParticles");
                ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.loop = false;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = 1.6f;
                main.startSpeed = 0f;
                main.gravityModifier = 0f;
                main.maxParticles = 2500;
                main.startRotation3D = true;
                var emission = ps.emission; emission.enabled = false;
                var shape = ps.shape; shape.enabled = false;
                // (they shrink away as they go: settled out, or too fine to see)
                var size = ps.sizeOverLifetime; size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.2f, 1f), new Keyframe(1f, 0f)));
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Mesh;
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                r.mesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                Object.Destroy(tmp);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (DigSite.Instance != null && DigSite.Instance.pileMaterial != null) r.sharedMaterial = DigSite.Instance.pileMaterial;
                ps.Play();
                return ps;
            }
        }

        static bool Near(Vector3 p)
        {
            var cam = TuftRenderer.ActiveCamera();
            return cam != null && (cam.transform.position - p).sqrMagnitude < 70f * 70f;
        }

        static bool Room()
        {
            if (frame != Time.frameCount) { frame = Time.frameCount; madeThisFrame = 0; }
            return madeThisFrame < PerFrame;
        }

        static void One(Vector3 at, Vector3 vel, float size)
        {
            madeThisFrame++; Made++;
            System.Emit(new ParticleSystem.EmitParams
            {
                position = at,
                velocity = vel,
                startSize = size,
                startLifetime = Random.Range(0.9f, 1.8f),
                rotation3D = Random.insideUnitSphere * 180f,
            }, 1);
        }

        /// <summary>The water cut `volume` m3 off at `top` (its surface there), running at `flow`: a few bits kicked up.</summary>
        public static void Burst(Vector3 top, Vector3 flow, float volume)
        {
            if (!Near(top)) return;
            int n = Mathf.Clamp(Mathf.CeilToInt(volume * 4000f), 1, 6);
            for (int i = 0; i < n && Room(); i++)
                One(top + new Vector3(Random.Range(-0.2f, 0.2f), Random.Range(-0.08f, 0.01f), Random.Range(-0.2f, 0.2f)),
                    flow * Random.Range(0.6f, 1f) + Vector3.up * Random.Range(0f, 0.15f), Random.Range(0.03f, 0.07f));
        }

        /// <summary>A lump of silt carrying `volume` m3 under `top` (the water's surface there, `depth` deep) with the current `flow`,
        /// for `dt` s: bits going along with it, as many as it's carrying.</summary>
        public static void Carry(Vector3 top, Vector3 flow, float depth, float volume, float dt)
        {
            if (!Near(top)) return;
            carry += Mathf.Min(volume * 2500f, 40f) * dt;
            while (carry >= 1f && Room())
            {
                carry -= 1f;
                float down = Random.Range(0f, Mathf.Min(0.12f, depth * 0.6f));
                One(top + new Vector3(Random.Range(-0.25f, 0.25f), -down, Random.Range(-0.25f, 0.25f)),
                    flow * Random.Range(0.85f, 1.05f), Random.Range(0.015f, 0.045f));
            }
            if (carry > 4f) carry = 4f;
        }
    }
}
