using System;
using Verse;
namespace TWLK
{
    // Optional dependency module owns relation rules; manufacturing owns the saved transaction.
    public static class TWLK_AssemblyHostBinding
    {
        public static Func<Pawn, string> HostBlockedReason;
        public static Func<Pawn, bool> RebindEligible;
        public static Func<Pawn, bool> BeginRebind;
        public static Func<Pawn, bool> RebindPaused;
        public static Action<Pawn> CancelRebind;
        public static Func<Pawn, Pawn, bool> Bind;
        public static Func<Pawn, Pawn, bool> IsBoundPair;
    }
}
