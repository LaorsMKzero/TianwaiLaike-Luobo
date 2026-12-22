using System;

namespace TWLK
{
    internal static class TWLK_StockMount
    {
        internal static readonly string[] FactoryOnly = { null };

        // Group only choices already allowed by the weapon's attachment catalog.
        internal static int Group(string id)
        {
            if (id == null) return 1;
            if (id.StartsWith("TWLK_Stock_Hinge", StringComparison.Ordinal)) return 2;
            if (id.StartsWith("TWLK_Stock_Direct", StringComparison.Ordinal)) return 3;
            if (id.StartsWith("TWLK_Stock_Folding", StringComparison.Ordinal)) return 4;
            if (id.StartsWith("TWLK_Stock_AK", StringComparison.Ordinal)) return 5;
            return 1;
        }

        // Keep the render entry point compatible with skin and icon providers.
        internal static TWLK_AttachmentVisualAdjustment Render(TWLK_AttachmentVisualAdjustment original, string stock)
        {
            if (stock == null) return original;
            var copy = original?.Clone() ?? new TWLK_AttachmentVisualAdjustment();
            copy.renderStock = stock;
            return copy;
        }

        // A saved selection identifies the entire interface / body pair.
        // Null is the factory assembly, including on saves predating this slot.
        internal static bool Valid(string profile, string id) =>
            id == null || (!string.IsNullOrEmpty(profile) && profile != "Autocannon" &&
                Array.IndexOf(TWLK_WeaponAttachmentProfiles.OptionsFor(profile, TWLK_BattleRifleAttachmentSlot.Stock), id) >= 0);
    }
}
