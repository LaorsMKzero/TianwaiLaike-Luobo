using System.Collections.Generic;
using UnityEngine;

namespace TWLK
{
    public static partial class TWLK_ExtremeServiceAttachments
    {
        private static readonly Dictionary<string, Vector2[]> Geometry = new Dictionary<string, Vector2[]>
        {
            ["ExtremeStandardPDW"] = new[] { new Vector2(755.383148f, 471.111111f), new Vector2(711.970323f, 471.111111f), new Vector2(834.068892f, 471.111111f), new Vector2(869.884473f, 471.111111f), new Vector2(450.950715f, 523.555556f) },
            ["ExtremeStandardRifle"] = new[] { new Vector2(891.355274f, 374.237288f), new Vector2(845.988186f, 374.237288f), new Vector2(966.967089f, 374.237288f), new Vector2(978.200844f, 374.237288f), new Vector2(340.901266f, 475.118644f) },
            ["ExtremeAdvancedPDW"] = new[] { new Vector2(844.132174f, 448f), new Vector2(804.062609f, 448f), new Vector2(910.914783f, 448f), new Vector2(919.81913f, 448f), new Vector2(612.61913f, 437.508197f) },
            ["ExtremeAdvancedRifle"] = new[] { new Vector2(806.626431f, 407.43662f), new Vector2(761.340271f, 407.43662f), new Vector2(883.879292f, 407.43662f), new Vector2(879.084287f, 407.43662f), new Vector2(286.634755f, 407.43662f) },
        };
    }
}
