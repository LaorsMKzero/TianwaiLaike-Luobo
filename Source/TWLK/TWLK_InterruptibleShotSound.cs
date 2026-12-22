using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Linq.Expressions;
using HarmonyLib;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace TWLK
{
    // The weak key is the weapon's own component, never the pawn or SoundDef.
    // Nothing here is serialized or polled by a game/world/map component.
    internal static class TWLK_InterruptibleShotSound
    {
        internal sealed class Owner
        {
            internal readonly List<SampleOneShot> Samples = new List<SampleOneShot>(1);
            internal SampleOneShotManager Manager;
        }

        internal sealed class Invocation
        {
            internal Owner Owner;
            internal SoundDef ExpectedSound;
            internal bool Started;
        }

        private static readonly ConditionalWeakTable<Comp_TWLK_SingleShotFireModes, Owner>
            owners = new ConditionalWeakTable<Comp_TWLK_SingleShotFireModes, Owner>();

        [ThreadStatic] private static Invocation current;

        internal static Invocation Begin(SoundDef soundDef)
        {
            Invocation previous = current;
            // Nested unrelated sounds must not inherit ownership of this shot.
            current = null;
            Verb verb = TWLK_Patch_Autocannon_ShotContext.ActiveVerb;
            if (!UnityData.IsInMainThread ||
                !(verb is Verb_TWLK_AmmoConsumingSingleShot) ||
                TWLK_Patch_Autocannon_ShotContext.MainSoundResolved ||
                soundDef == null || !ReferenceEquals(soundDef, verb.verbProps?.soundCast))
                return previous;

            Comp_TWLK_SingleShotFireModes comp = verb.EquipmentSource?
                .TryGetComp<Comp_TWLK_SingleShotFireModes>();
            if (!(comp?.props is CompProperties_TWLK_SingleShotFireModes properties) ||
                !properties.interruptPreviousShotSound)
                return previous;

            current = new Invocation
            {
                Owner = owners.GetValue(comp, CreateOwner),
                ExpectedSound = comp.ResolveShotSound(soundDef)
            };
            return previous;
        }

        private static Owner CreateOwner(Comp_TWLK_SingleShotFireModes comp) => new Owner();

        internal static void End(Invocation previous) => current = previous;

        internal static Invocation BeginSample(SubSoundDef def)
        {
            Invocation call = current;
            if (call == null || !ReferenceEquals(def?.parentDef, call.ExpectedSound))
                return null;
            if (!call.Started)
            {
                call.Started = true;
                StopPrevious(call.Owner, 0.03f);
                call.Owner.Manager = Find.SoundRoot.oneShotManager;
            }
            return call;
        }

        internal static void EndSample(Invocation call, SampleOneShot sample)
        {
            if (call != null && sample != null)
                call.Owner.Samples.Add(sample);
        }

        private static void StopPrevious(Owner owner, float fadeSeconds)
        {
            var playing = owner.Manager?.PlayingOneShots as List<SampleOneShot>;
            for (int i = 0; i < owner.Samples.Count; i++)
            {
                SampleOneShot sample = owner.Samples[i];
                // A sample may have naturally ended and its AudioSource may now
                // belong to something else. Never stop an untracked sample.
                if (playing == null || !playing.Remove(sample)) continue;
                Component source = TWLK_ShotAudioAccess.Source(sample);
                sample.SampleCleanup();
                if (source == null || !TWLK_ShotAudioAccess.IsPlaying(source) || SourceInUse(playing, source)) continue;
                if (fadeSeconds <= 0f)
                {
                    TWLK_ShotAudioAccess.Stop(source);
                    continue;
                }
                // Remove the old sample from the native updater before changing
                // volume, so that updater cannot undo the fade or touch a reused
                // source. The source stays busy in the pool until it stops.
                TWLK_InterruptedShotFade fade = source.gameObject.GetComponent<TWLK_InterruptedShotFade>();
                if (fade == null) fade = source.gameObject.AddComponent<TWLK_InterruptedShotFade>();
                fade.Begin(source, playing, fadeSeconds);
            }
            owner.Samples.Clear();
        }

        internal static bool SourceInUse(List<SampleOneShot> playing, Component source)
        {
            for (int i = 0; i < playing.Count; i++)
                if (ReferenceEquals(TWLK_ShotAudioAccess.Source(playing[i]), source)) return true;
            return false;
        }
    }

    // A pooled AudioSource receives this once, not a new object on every shot.
    // Only the interrupted old shot uses it; an ordinary single shot is native.
    internal sealed class TWLK_InterruptedShotFade : MonoBehaviour
    {
        private Component source;
        private List<SampleOneShot> nativeSamples;
        private float began;
        private float duration;
        private float initialVolume;

        internal void Begin(Component value, List<SampleOneShot> samples, float seconds)
        {
            source = value;
            nativeSamples = samples;
            initialVolume = TWLK_ShotAudioAccess.Volume(value);
            began = Time.realtimeSinceStartup;
            duration = Mathf.Max(0.001f, seconds);
            enabled = true;
        }

        private void Update()
        {
            if (source == null || !TWLK_ShotAudioAccess.IsPlaying(source) ||
                nativeSamples == null || TWLK_InterruptibleShotSound.SourceInUse(nativeSamples, source))
            {
                // If the pool has reused a naturally finished source, leave its
                // new owner completely untouched, even when it is the same clip.
                Release();
                return;
            }
            float remaining = 1f - (Time.realtimeSinceStartup - began) / duration;
            TWLK_ShotAudioAccess.SetVolume(source, initialVolume * Mathf.Clamp01(remaining));
            if (remaining <= 0f)
            {
                TWLK_ShotAudioAccess.Stop(source);
                Release();
            }
        }

        private void Release()
        {
            enabled = false;
            source = null;
            nativeSamples = null;
        }
    }

    // Bind native audio access once at runtime. The retained compile references
    // intentionally omit AudioModule; no old Unity audio DLL is deployed or bound.
    internal static class TWLK_ShotAudioAccess
    {
        private static readonly System.Reflection.FieldInfo sourceField = AccessTools.Field(typeof(Sample), "source");
        private static readonly Type sourceType = sourceField.FieldType;
        internal static readonly Func<Sample, Component> Source = BindSource();
        internal static readonly Func<Component, bool> IsPlaying = BindPlaying();
        internal static readonly Func<Component, float> Volume = BindVolume();
        internal static readonly Action<Component, float> SetVolume = BindVolumeSetter();
        internal static readonly Action<Component> Stop = BindStop();
        private static Func<Sample, Component> BindSource()
        {
            var p = Expression.Parameter(typeof(Sample), "sample");
            return Expression.Lambda<Func<Sample, Component>>(Expression.Convert(Expression.Field(p, sourceField), typeof(Component)), p).Compile();
        }
        private static Func<Component, bool> BindPlaying()
        {
            var p = Expression.Parameter(typeof(Component), "source");
            return Expression.Lambda<Func<Component, bool>>(Expression.Property(Expression.Convert(p, sourceType), "isPlaying"), p).Compile();
        }
        private static Func<Component, float> BindVolume()
        {
            var p = Expression.Parameter(typeof(Component), "source");
            return Expression.Lambda<Func<Component, float>>(Expression.Property(Expression.Convert(p, sourceType), "volume"), p).Compile();
        }
        private static Action<Component, float> BindVolumeSetter()
        {
            var p = Expression.Parameter(typeof(Component), "source");
            var v = Expression.Parameter(typeof(float), "volume");
            return Expression.Lambda<Action<Component, float>>(Expression.Assign(Expression.Property(Expression.Convert(p, sourceType), "volume"), v), p, v).Compile();
        }
        private static Action<Component> BindStop()
        {
            var p = Expression.Parameter(typeof(Component), "source");
            return Expression.Lambda<Action<Component>>(Expression.Call(Expression.Convert(p, sourceType), "Stop", Type.EmptyTypes), p).Compile();
        }
    }

    [HarmonyPatch(typeof(SoundStarter), nameof(SoundStarter.PlayOneShot), typeof(SoundDef), typeof(SoundInfo))]
    internal static class TWLK_Patch_InterruptibleShotSound_Context
    {
        [HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static void Prefix(SoundDef soundDef, out TWLK_InterruptibleShotSound.Invocation __state)
            => __state = TWLK_InterruptibleShotSound.Begin(soundDef);

        [HarmonyFinalizer]
        private static void Finalizer(TWLK_InterruptibleShotSound.Invocation __state)
            => TWLK_InterruptibleShotSound.End(__state);
    }

    [HarmonyPatch(typeof(SampleOneShot), nameof(SampleOneShot.TryMakeAndPlay))]
    internal static class TWLK_Patch_InterruptibleShotSound_Capture
    {
        [HarmonyPrefix]
        private static void Prefix(SubSoundDef def, out TWLK_InterruptibleShotSound.Invocation __state)
            => __state = TWLK_InterruptibleShotSound.BeginSample(def);

        [HarmonyPostfix]
        private static void Postfix(SampleOneShot __result, TWLK_InterruptibleShotSound.Invocation __state)
            => TWLK_InterruptibleShotSound.EndSample(__state, __result);
    }
}
