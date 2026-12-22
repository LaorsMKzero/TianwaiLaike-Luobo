using System.Collections.Generic;
using UnityEngine;

namespace TWLK
{
    public static partial class TWLK_FreedomAttachments
    {
        private static readonly Dictionary<string, Vector2[]> Geometry = new Dictionary<string, Vector2[]>
        {
            ["FreedomRookiePDW"] = new[] { new Vector2(809.299294f, 386.341463f), new Vector2(792.61271f, 386.341463f), new Vector2(887.170016f, 386.341463f), new Vector2(884.388919f, 386.341463f), new Vector2(431.62629f, 383.219512f) },
            ["FreedomRookieRifle"] = new[] { new Vector2(861.344713f, 370.162162f), new Vector2(861.344713f, 370.162162f), new Vector2(929.320057f, 370.162162f), new Vector2(971.076339f, 370.162162f), new Vector2(561.282124f, 437.621622f) },
            ["FreedomStandardPDW"] = new[] { new Vector2(865.745455f, 393.6f), new Vector2(855.88877f, 393.6f), new Vector2(945.146524f, 393.6f), new Vector2(987.858824f, 393.6f), new Vector2(446.836364f, 408.8f) },
            ["FreedomStandardRifle"] = new[] { new Vector2(873.534694f, 441.350649f), new Vector2(868.310204f, 441.350649f), new Vector2(941.453061f, 441.350649f), new Vector2(955.036735f, 441.350649f), new Vector2(499.461224f, 430.545455f) },
            ["FreedomAdvancedPDW"] = new[] { new Vector2(878.062917f, 398.702703f), new Vector2(871.229743f, 398.702703f), new Vector2(921.990467f, 398.702703f), new Vector2(981.536702f, 398.702703f), new Vector2(466.608198f, 424.648649f) },
            ["FreedomAdvancedRifle"] = new[] { new Vector2(891.19386973f, 420.72216216f), new Vector2(829.89118774f, 402.50810811f), new Vector2(1064.46957854f, 425.06378378f), new Vector2(891.19386973f, 420.72216216f), new Vector2(362.91187739f, 441.08108108f) },
        };
    }
}
