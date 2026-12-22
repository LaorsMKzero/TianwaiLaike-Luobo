using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.Sound;

namespace TWLK
{
    // Continuous automatic-fire sound. One looping sustainer replaces the
    // per-shot one-shots that exhaust RimWorld's 32-source world pool.
    internal static class TWLK_WeaponSustainedSound
    {
        // Game-time grace keeps the loop continuous through a burst and its
        // short inter-burst cooldown without leaving a long audible tail at 3x.
        private const int GraceTicks = 20;

        private sealed class Entry
        {
            public Verb Verb;
            public Sustainer Sustainer;
            public int LastShotTick;
        }

        private static readonly List<Entry> Entries = new List<Entry>();

        internal static void MarkShot(Verb verb)
        {
            if (verb == null || verb.CasterPawn == null || !verb.CasterPawn.Spawned ||
                verb.CasterPawn.Destroyed || verb.CasterPawn.Dead ||
                verb.verbProps == null ||
                (!(verb is Verb_TWLK_SuppressiveSingleShot) &&
                 !(verb is Verb_TWLK_AutocannonSuppressive) &&
                 verb.verbProps.burstShotCount <= 1))
            {
                return;
            }
            if (!(verb is Verb_TWLK_AutomaticSingleShot) &&
                !(verb is Verb_TWLK_SuppressiveSingleShot) &&
                !(verb is Verb_TWLK_Autocannon))
            {
                return;
            }
            if (!HasAmmo(verb))
            {
                return;
            }

            SoundDef loop = LoopSoundFor(verb);
            if (loop == null)
            {
                return;
            }

            Entry entry = FindEntry(verb);
            if (entry == null)
            {
                SoundInfo info = SoundInfo.InMap(new TargetInfo(verb.caster), MaintenanceType.None);
                info.volumeFactor = TWLK_Mod.WeaponVolume;
                Sustainer sustainer = loop.TrySpawnSustainer(info);
                if (sustainer == null)
                {
                    return;
                }
                entry = new Entry { Verb = verb, Sustainer = sustainer };
                Entries.Add(entry);
            }
            entry.LastShotTick = Find.TickManager?.TicksGame ?? 0;
        }

        internal static bool IsActive(Verb verb)
        {
            Entry entry = FindEntry(verb);
            return entry != null && !entry.Sustainer.Ended;
        }

        internal static void Stop(Verb verb)
        {
            Entry entry = FindEntry(verb);
            if (entry == null)
            {
                return;
            }
            Entries.Remove(entry);
            if (!entry.Sustainer.Ended) entry.Sustainer.End();
        }

        internal static void StopAll()
        {
            for (int i = Entries.Count - 1; i >= 0; i--)
            {
                Entry entry = Entries[i];
                if (entry.Sustainer != null && !entry.Sustainer.Ended) entry.Sustainer.End();
            }
            Entries.Clear();
        }

        internal static void StopForPawn(Pawn pawn)
        {
            if (pawn == null) return;
            for (int i = Entries.Count - 1; i >= 0; i--)
            {
                Entry entry = Entries[i];
                if (entry.Verb == null || entry.Verb.caster != pawn) continue;
                Entries.RemoveAt(i);
                if (!entry.Sustainer.Ended) entry.Sustainer.End();
            }
        }

        internal static void Update()
        {
            if (Entries.Count == 0) return;
            bool paused = Find.TickManager != null && Find.TickManager.Paused;
            int now = Find.TickManager?.TicksGame ?? 0;
            for (int i = Entries.Count - 1; i >= 0; i--)
            {
                Entry entry = Entries[i];
                Thing caster = entry.Verb?.caster;
                bool invalid = entry.Verb == null || caster == null || caster.Destroyed ||
                    !caster.Spawned || entry.Verb.CasterPawn == null ||
                    entry.Verb.CasterPawn.Dead;
                if (paused || invalid || now - entry.LastShotTick > GraceTicks)
                {
                    Entries.RemoveAt(i);
                    if (!entry.Sustainer.Ended) entry.Sustainer.End();
                }
            }
        }

        private static Entry FindEntry(Verb verb)
        {
            for (int i = 0; i < Entries.Count; i++)
                if (ReferenceEquals(Entries[i].Verb, verb)) return Entries[i];
            return null;
        }

        private static bool HasAmmo(Verb verb)
        {
            if (verb is Verb_TWLK_Autocannon)
            {
                Comp_TWLK_Autocannon cannon = verb.EquipmentSource?
                    .TryGetComp<Comp_TWLK_Autocannon>();
                return cannon == null || cannon.HasAmmoForNextShot();
            }
            Comp_TWLK_SingleShotFireModes rifle = verb.EquipmentSource?
                .TryGetComp<Comp_TWLK_SingleShotFireModes>();
            return rifle == null || rifle.AmmoCount > 0;
        }

        private static SoundDef LoopSoundFor(Verb verb)
        {
            SoundDef shot = verb.verbProps?.soundCast;
            if (shot == null) return null;

            Comp_TWLK_SingleShotFireModes rifle = verb.EquipmentSource?
                .TryGetComp<Comp_TWLK_SingleShotFireModes>();
            if (rifle != null)
            {
                shot = rifle.ResolveShotSound(shot);
            }

            const string prefix = "TWLK_Shot_";
            if (shot == null || !shot.defName.StartsWith(prefix, StringComparison.Ordinal))
            {
                return null;
            }
            return DefDatabase<SoundDef>.GetNamedSilentFail(
                "TWLK_Sustain_" + shot.defName.Substring(prefix.Length));
        }
    }

    [HarmonyPatch(typeof(Verb), nameof(Verb.Reset))]
    internal static class Patch_TWLK_WeaponSustainReset
    {
        private static void Postfix(Verb __instance) => TWLK_WeaponSustainedSound.Stop(__instance);
    }

    [HarmonyPatch(typeof(Verb), nameof(Verb.Notify_EquipmentLost))]
    internal static class Patch_TWLK_WeaponSustainEquipmentLost
    {
        private static void Postfix(Verb __instance) => TWLK_WeaponSustainedSound.Stop(__instance);
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    internal static class Patch_TWLK_WeaponSustainPawnKilled
    {
        private static void Prefix(Pawn __instance) => TWLK_WeaponSustainedSound.StopForPawn(__instance);
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.DeSpawn))]
    internal static class Patch_TWLK_WeaponSustainPawnDespawned
    {
        private static void Prefix(Pawn __instance) => TWLK_WeaponSustainedSound.StopForPawn(__instance);
    }
}
