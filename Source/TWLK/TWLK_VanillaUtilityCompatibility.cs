using Verse;

namespace TWLK
{
    // Functional equipment shares the vanilla utility layer. Ordinary clothing
    // and armor retain the species restriction; the mechlord suit is an explicit
    // author-requested exception rather than an exemption for all power armor.
    public static class TWLK_VanillaUtilityCompatibility
    {
        public static bool AllowsApparel(ThingDef def)
        {
            if (def?.apparel == null) return false;
            if (def.defName == "Apparel_MechlordSuit") return true;

            var layers = def.apparel.layers;
            if (layers == null || layers.Count == 0) return false;
            for (int i = 0; i < layers.Count; i++)
            {
                if (layers[i]?.defName != "Belt") return false;
            }
            return true;
        }
    }
}
