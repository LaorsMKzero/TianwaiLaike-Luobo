using System;

namespace TWLK
{
    // Only called by the existing seven ordinary training-floor profiles during
    // first initialization. Stable salts keep training and enthusiasm independent
    // and leave Verse.Rand untouched. Existing higher values remain in the caller.
    internal static class TWLK_OrdinaryRoleDistribution
    {
        internal static int TrainingFloor(int pawnId, string profile, string skill,
            int minimum, int maximum)
        {
            if (maximum < minimum) return minimum;
            return minimum + (int)(Sample(pawnId, profile, skill, 0x42673231u)
                % (uint)(maximum - minimum + 1));
        }

        internal static int PassionFloor(int pawnId, string profile, string skill,
            int authored, float minorChance, float majorChance)
        {
            if (minorChance < 0f || majorChance < 0f) return authored;
            double roll = Sample(pawnId, profile, skill, 0x42673232u) / 4294967296.0;
            return roll < majorChance ? 2 : roll < majorChance + minorChance ? 1 : 0;
        }

        internal static int BackgroundPassionFloor(int pawnId, string background, string skill)
        {
            // Each chosen experience independently suggests enthusiasm; native and
            // other-background enthusiasm are combined with max, never overwritten.
            double roll = Sample(pawnId, background, skill, 0x42674869u) / 4294967296.0;
            return roll < .10 ? 2 : roll < .40 ? 1 : 0;
        }

        private static uint Sample(int pawnId, string profile, string skill, uint salt)
        {
            uint hash = unchecked((uint)pawnId) ^ salt;
            foreach (char value in profile ?? string.Empty)
                hash = unchecked((hash ^ value) * 16777619u);
            hash = unchecked((hash ^ 0xFFu) * 16777619u);
            foreach (char value in skill ?? string.Empty)
                hash = unchecked((hash ^ value) * 16777619u);
            hash ^= hash >> 16;
            hash = unchecked(hash * 0x7feb352du);
            hash ^= hash >> 15;
            hash = unchecked(hash * 0x846ca68bu);
            return hash ^ (hash >> 16);
        }
    }
}
