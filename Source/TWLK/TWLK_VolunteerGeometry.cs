using System.Collections.Generic;
using UnityEngine;

namespace TWLK
{
    public static partial class TWLK_VolunteerAttachments
    {
        private static readonly Dictionary<string, Vector2[]> Geometry = new Dictionary<string, Vector2[]>
        {
            ["VolunteerRookiePDW"] = new[] { new Vector2(887.8529f, 382.222222f), new Vector2(868.541254f, 382.222222f), new Vector2(945.787836f, 382.222222f), new Vector2(975.720886f, 382.222222f), new Vector2(396.371523f, 442.666667f) },
            ["VolunteerRookieRifle"] = new[] { new Vector2(883.957323f, 459.243243f), new Vector2(861.610087f, 459.243243f), new Vector2(948.516004f, 459.243243f), new Vector2(883.957323f, 459.243243f), new Vector2(336.201746f, 454.918919f) },
            ["VolunteerStandardRifle"] = new[] { new Vector2(884.025206f, 411.675676f), new Vector2(876.579738f, 411.675676f), new Vector2(941.107126f, 411.675676f), new Vector2(981.809016f, 411.675676f), new Vector2(548.979157f, 406.486486f) },
            ["VolunteerAdvancedRifle"] = new[] { new Vector2(941.176471f, 393.5f), new Vector2(922.352941f, 393.5f), new Vector2(1000.78431f, 393.5f), new Vector2(1007.05882f, 393.5f), new Vector2(528.941176f, 406.5f) },
        };
    }
}
