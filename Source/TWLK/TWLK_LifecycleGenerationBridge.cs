using Verse;

namespace TWLK
{
    // Optional integration against generation-rescue v2; not in the standalone build.
    public static class TWLK_LifecycleGenerationBridge
    {
        public static bool InitializeNew(Pawn pawn)
        {
            TWLK_TiantuInitialAgeSource source;
            switch (TWLK_TiantuGeneration.CurrentOrigin)
            {
                case TWLK_TiantuGenerationOrigin.World:
                case TWLK_TiantuGenerationOrigin.Rescue:
                    source = TWLK_TiantuInitialAgeSource.World; break;
                case TWLK_TiantuGenerationOrigin.Factory:
                    // LC02: newly delivered factory units use 0-2 years.
                    // Manufactured (0) remains available to explicit callers.
                    source = TWLK_TiantuInitialAgeSource.Factory; break;
                case TWLK_TiantuGenerationOrigin.Conversion:
                    source = TWLK_TiantuInitialAgeSource.Converted; break;
                case TWLK_TiantuGenerationOrigin.Unique:
                    source = TWLK_TiantuInitialAgeSource.Unique; break;
                default:
                    source = TWLK_TiantuInitialAgeSource.Unknown; break;
            }
            return TWLK_TiantuLifecycleGeneration.InitializeNewFromSource(pawn, source,
                TWLK_TiantuGeneration.CurrentRequestedBiologicalTicks,
                TWLK_TiantuGeneration.CurrentRequestedChronologicalTicks);
        }
    }
}
