using RimWorld;
using Verse;

namespace TWLK
{
    public class Projectile_TWLK_API : Bullet
    {
        private const float IgniteChance = 0.10f;

        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            Map map = Map;
            IntVec3 impactCell = ExactPosition.ToIntVec3();
            if (map != null)
            {
                if (hitThing?.Spawned == true)
                {
                    impactCell = hitThing.Position;
                }
                else if (!impactCell.InBounds(map))
                {
                    impactCell = Position;
                }

                if (impactCell.InBounds(map) && Rand.Chance(IgniteChance))
                {
                    FireUtility.TryStartFireIn(impactCell, map, 0.5f, Launcher);
                }
            }

            base.Impact(hitThing, blockedByShield);
        }
    }
}
