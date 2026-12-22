using System;
using System.Collections.Generic;

namespace TWLK
{
    // Keep the authored forward direction. Only legacy profile file names need
    // remapping; mirroring these shared models reversed the author's six optics.
    internal static class TWLK_SightOrientation
    {
        private static readonly HashSet<string> LegacyModelOrder = new HashSet<string>(StringComparer.Ordinal)
        {
            "TWLK_Field_Griffiths", "TWLK_Field_Lebel", "TWLK_Field_LeverRifle",
            "TWLK_Field_MauserRifle", "TWLK_Field_Onyx", "TWLK_Field_PistolCarbineKit",
            "TWLK_Field_SG552Rifle", "TWLK_Field_TopFedHeavyRifle"
        };
        internal static string SourceFile(string profile, string file)
        {
            if (!LegacyModelOrder.Contains(profile ?? "")) return file;
            return file == "new-sights/mid5" ? "new-sights/far5"
                : file == "new-sights/far5" ? "new-sights/mid5" : file;
        }
    }
}
