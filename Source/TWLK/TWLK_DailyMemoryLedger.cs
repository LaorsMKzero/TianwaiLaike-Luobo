using System.Collections.Generic;
using RimWorld;
using Verse;

namespace TWLK
{
    // Owned by the save's GameComponent; no cross-game static state.
    internal sealed class TWLK_DailyMemoryLedger : IExposable
    {
        private Dictionary<int, int> lastDayByPawn = new Dictionary<int, int>();

        public TWLK_DailyMemoryLedger() { }

        public void ExposeData()
        {
            Scribe_Collections.Look(ref lastDayByPawn, "lastDayByPawn", LookMode.Value, LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && lastDayByPawn == null)
                lastDayByPawn = new Dictionary<int, int>();
        }

        internal bool TryRecord(Pawn pawn, int currentTick)
        {
            int day = currentTick / GenDate.TicksPerDay;
            int pawnId = pawn.thingIDNumber;
            if (lastDayByPawn.TryGetValue(pawnId, out int lastDay))
            {
                if (lastDay == day) return false;
            }
            else
            {
                // Old saves retain memories but lack this ledger. An existing
                // memory gained/renewed today conservatively counts as today's event.
                var memories = pawn.needs?.mood?.thoughts?.memories?.Memories;
                if (memories != null)
                    for (int i = 0; i < memories.Count; i++)
                    {
                        var memory = memories[i];
                        if (memory.def?.defName == "TWLK_TreatedAsToolMemory" &&
                            memory.age >= 0 && memory.age <= currentTick &&
                            (currentTick - memory.age) / GenDate.TicksPerDay == day)
                        {
                            lastDayByPawn[pawnId] = day;
                            return false;
                        }
                    }
            }
            lastDayByPawn[pawnId] = day;
            return true;
        }
    }
}
