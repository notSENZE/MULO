using System.Collections.Generic;
using Comfort.Common;
using Systems.Effects;
using UnityEngine;

namespace Senze.Mulo.Client
{
    internal static class MuloSmokeVisual
    {
        private sealed class Cloud
        {
            public GrenadeEmission Effect;
            public GameObject Anchor;
            public float StopAt;
            public float ReleaseAt;
            public bool Stopped;
            public Vector3[] OriginalScales;
            public ParticleSystemScalingMode[] OriginalScalingModes;
        }

        private static readonly List<Cloud> Clouds = new List<Cloud>();

        public static GrenadeEmission Acquire()
        {
            if (!Singleton<Effects>.Instantiated) return null;
            return Singleton<Effects>.Instance.GetEmissionEffect(MuloSmokePolicy.EffectKey);
        }

        public static void Start(GrenadeEmission effect, Vector3 position, Vector3 direction)
        {
            var anchor = new GameObject("Mulo RDG-2B smoke anchor");
            anchor.transform.position = position;
            if (direction.sqrMagnitude > 0.01f) anchor.transform.rotation = Quaternion.LookRotation(direction);
            effect.AttachTo(anchor.transform, Vector3.zero);
            var cloud = new Cloud { Effect = effect, Anchor = anchor, StopAt = Time.time + 6f, ReleaseAt = Time.time + 12f };
            cloud.OriginalScales = new Vector3[effect._crucialSystems.Length];
            cloud.OriginalScalingModes = new ParticleSystemScalingMode[effect._crucialSystems.Length];
            for (var index = 0; index < effect._crucialSystems.Length; index++)
            {
                var system = effect._crucialSystems[index];
                var main = system.main;
                cloud.OriginalScales[index] = system.transform.localScale;
                cloud.OriginalScalingModes[index] = main.scalingMode;
                main.scalingMode = ParticleSystemScalingMode.Local;
                system.transform.localScale = Vector3.Scale(cloud.OriginalScales[index], new Vector3(1.6f, 1.2f, 1.35f));
            }
            effect.SetFillParams(20f, 12f);
            effect.StartEmission(20f);
            effect.Precaution();
            Clouds.Add(cloud);
            var count = 0;
            foreach (var system in effect._crucialSystems) count += system.particleCount;
            Plugin.LogEncounter("Mulo emergency RDG-2B visual started: prewarmed particles=" + count + ".");
        }

        public static void Update()
        {
            for (var index = Clouds.Count - 1; index >= 0; index--)
            {
                var cloud = Clouds[index];
                if (cloud.Effect == null || Time.time >= cloud.ReleaseAt)
                {
                    RestoreScale(cloud);
                    Release(cloud.Effect);
                    Object.Destroy(cloud.Anchor);
                    Clouds.RemoveAt(index);
                    continue;
                }
                if (!cloud.Stopped && Time.time >= cloud.StopAt)
                {
                    cloud.Stopped = true;
                    cloud.Effect.StopEmission(null);
                    foreach (var system in cloud.Effect.GetComponentsInChildren<ParticleSystem>())
                    {
                        var particles = new ParticleSystem.Particle[system.particleCount];
                        var count = system.GetParticles(particles);
                        for (var particle = 0; particle < count; particle++)
                            particles[particle].remainingLifetime = Mathf.Min(particles[particle].remainingLifetime, 4f);
                        system.SetParticles(particles, count);
                    }
                }
            }
        }

        private static void RestoreScale(Cloud cloud)
        {
            if (cloud.Effect == null) return;
            for (var index = 0; index < cloud.Effect._crucialSystems.Length; index++)
            {
                var system = cloud.Effect._crucialSystems[index];
                if (system == null) continue;
                system.transform.localScale = cloud.OriginalScales[index];
                var main = system.main;
                main.scalingMode = cloud.OriginalScalingModes[index];
            }
        }

        public static void Release(GrenadeEmission effect, bool started = true)
        {
            if (effect == null) return;
            effect.StopAllCoroutines();
            effect.ReleaseSoundSource();
            foreach (var system in effect.GetComponentsInChildren<ParticleSystem>())
                system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (started) effect.OnRemove?.Invoke();
            effect.EnableRenderers(true);
            if (Singleton<Effects>.Instantiated) Singleton<Effects>.Instance.DisposeEmissionEffect(effect);
            else
            {
                effect.Clear();
                Object.Destroy(effect.gameObject);
            }
        }

        public static void Clear()
        {
            foreach (var cloud in Clouds)
            {
                RestoreScale(cloud);
                Release(cloud.Effect);
                Object.Destroy(cloud.Anchor);
            }
            Clouds.Clear();
        }
    }
}
