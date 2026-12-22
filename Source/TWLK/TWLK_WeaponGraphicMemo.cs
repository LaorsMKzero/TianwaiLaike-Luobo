using System.Runtime.CompilerServices;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Weapon fields are public and may change outside our install job. Compare the
    // six slots on every lookup; never retain a stale graphic after such a change.
    internal static class TWLK_WeaponGraphicMemo
    {
        internal sealed class Entry
        {
            internal TWLK_LoadoutKey Key;
            internal string Profile;
            internal Graphic Ground, Equipped;
            internal Texture2D Icon;
        }
        private static readonly ConditionalWeakTable<ThingComp, Entry> Entries =
            new ConditionalWeakTable<ThingComp, Entry>();
        internal static Entry For(ThingComp comp, TWLK_LoadoutKey key, string profile)
        {
            Entry entry = Entries.GetOrCreateValue(comp);
            if (!entry.Key.Matches(key) || entry.Profile != profile)
            {
                entry.Key = key;
                entry.Profile = profile;
                entry.Ground = entry.Equipped = null;
                entry.Icon = null;
            }
            return entry;
        }
    }
}
