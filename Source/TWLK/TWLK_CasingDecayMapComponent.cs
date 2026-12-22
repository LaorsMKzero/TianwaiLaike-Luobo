using System.Collections.Generic;
using Verse;

namespace TWLK
{
    // One replaceable entry per spawned pile. No per-cell or full-map scans.
    public sealed class TWLK_CasingDecayMapComponent : MapComponent
    {
        private sealed class Entry
        {
            internal Filth_TWLK_CasingPile pile;
            internal int tick;
        }
        private sealed class DueComparer : IComparer<Entry>
        {
            public int Compare(Entry a, Entry b)
            {
                int order = a.tick.CompareTo(b.tick);
                return order != 0 ? order : a.pile.thingIDNumber.CompareTo(b.pile.thingIDNumber);
            }
        }
        private readonly SortedSet<Entry> due = new SortedSet<Entry>(new DueComparer());
        private readonly Dictionary<Filth_TWLK_CasingPile, Entry> entries =
            new Dictionary<Filth_TWLK_CasingPile, Entry>();

        public TWLK_CasingDecayMapComponent(Map map) : base(map) { }

        internal void Schedule(Filth_TWLK_CasingPile pile, int tick)
        {
            Unschedule(pile);
            if (pile.Destroyed || !pile.Spawned || pile.Map != map) return;
            var entry = new Entry { pile = pile, tick = tick };
            entries.Add(pile, entry);
            due.Add(entry);
        }

        internal void Unschedule(Filth_TWLK_CasingPile pile)
        {
            if (!entries.TryGetValue(pile, out Entry entry)) return;
            entries.Remove(pile);
            due.Remove(entry);
        }

        public override void MapComponentTick()
        {
            int now = Find.TickManager.TicksGame;
            if (now % 60 != 0) return;
            for (int budget = 0; budget < 32 && due.Count > 0; budget++)
            {
                Entry entry = due.Min;
                if (entry.tick > now) return;
                Unschedule(entry.pile);
                if (!entry.pile.Destroyed && entry.pile.Spawned && entry.pile.Map == map)
                    entry.pile.DecayUntil(now);
            }
        }
    }
}
