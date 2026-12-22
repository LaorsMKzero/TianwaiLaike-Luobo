using System.Collections.Generic;
using HarmonyLib;
using Verse;
namespace TWLK
{
    internal static class TWLK_CoreLifeLoadValidation
    {
        private static readonly HashSet<Pawn> Pending = new HashSet<Pawn>();
        private static Game owner;
        private static bool scheduled;
        internal static void Register(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn)) return;
            lock (Pending)
            {
                if (owner != Current.Game) { Pending.Clear(); owner = Current.Game; scheduled = false; }
                Pending.Add(pawn);
            }
            // Loading can run on a long-event worker: only register there, never schedule or inspect health.
            if (UnityData.IsInMainThread) Schedule();
        }
        internal static void Schedule()
        {
            // Native Game.FinalizeInit/LoadedGame can still be on the load worker.
            // Enqueue through the same native post-long-event facility used by Game.LoadGame;
            // the callback itself must pass the explicit main-thread/inactive/Playing gate.
            Game game = Current.Game;
            lock (Pending)
            {
                if (owner != game || scheduled || Pending.Count == 0) return;
                scheduled = true;
            }
            LongEventHandler.ExecuteWhenFinished(() =>
            {
                lock (Pending)
                {
                    if (Current.Game != game || owner != game) return;
                    scheduled = false;
                }
                TWLK_PersonalityCoreLifeUtility.ProcessPendingDeaths();
            });
        }
        internal static void Drain()
        {
            if (!UnityData.IsInMainThread || Scribe.mode != LoadSaveMode.Inactive
                || Current.ProgramState != ProgramState.Playing) return;
            Pawn[] pawns;
            lock (Pending)
            {
                if (owner != Current.Game) { Pending.Clear(); owner = Current.Game; scheduled = false; }
                if (Pending.Count == 0) return;
                pawns = new Pawn[Pending.Count]; Pending.CopyTo(pawns); Pending.Clear();
            }
            foreach (Pawn pawn in pawns)
                if (pawn != null && !pawn.Destroyed)
                    TWLK_PersonalityCoreLifeUtility.QueueDeathIfPersonalityCoreMissing(pawn);
        }
        internal static void Clear() { lock (Pending) { Pending.Clear(); scheduled = false; owner = null; } }
    }
    // Native load lifecycle: all Scribe work precedes FinalizeInit; effects stay in deferred callback.
    public sealed class TWLK_CoreLifeGameComponent : GameComponent
    {
        public TWLK_CoreLifeGameComponent(Game game) { }
        public override void FinalizeInit() { TWLK_CoreLifeLoadValidation.Schedule(); }
        public override void LoadedGame() { TWLK_CoreLifeLoadValidation.Schedule(); }
    }
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.SpawnSetup))]
    internal static class TWLK_Patch_CoreLifeSpawn
    {
        private static void Postfix(Pawn __instance) { TWLK_CoreLifeLoadValidation.Register(__instance); }
    }
}
