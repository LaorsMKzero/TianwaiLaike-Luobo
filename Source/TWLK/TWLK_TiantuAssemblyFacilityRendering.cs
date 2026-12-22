using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    public partial class Building_TWLK_TiantuAssemblyFacility
    {
        private static Material glassMaterial;
        private static Material interiorMaterial;
        private static Material unfinishedMaterial;
        private static readonly Vector2 FacilityDrawSize = new Vector2(5f, 3.75f);
        private static readonly Vector2 SourceCanvas = new Vector2(1448f, 1086f);

        // The viewing pane's alpha centroid is x=1162.58 in the original canvas.
        public Vector3 ChamberPawnDrawPosition => PixelPosition(new Vector2(1163f,
            HeldPawn != null && !TWLK_TiantuUtility.IsTiantuPawn(HeldPawn) ? 673f : 718f), DrawPos.y + 0.02f);
        public bool HasUnfinishedAssembly => Assembly?.IsActive == true || billStack != null && billStack.Bills
            .OfType<Bill_ProductionWithUft>().Any(b => b.BoundUft != null);

        public Vector3 PixelPosition(Vector2 pixel, float altitude)
        {
            Vector3 center = DrawPos;
            return new Vector3(center.x + (pixel.x / SourceCanvas.x - 0.5f) * FacilityDrawSize.x,
                altitude, center.z + (0.5f - pixel.y / SourceCanvas.y) * FacilityDrawSize.y);
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            if (interiorMaterial == null)
            {
                interiorMaterial = MaterialPool.MatFrom("Things/Building/TiantuAssemblyFacility/Interior", ShaderDatabase.Transparent);
                glassMaterial = MaterialPool.MatFrom("Things/Building/TiantuAssemblyFacility/Glass", ShaderDatabase.Transparent);
                unfinishedMaterial = MaterialPool.MatFrom("Things/Pawn/Tiantu/Bodies/TusiYuanBody_south", ShaderDatabase.Cutout);
            }
            Vector3 rear = drawLoc; rear.y += 0.001f;
            Graphics.DrawMesh(MeshPool.GridPlane(FacilityDrawSize), rear, Quaternion.identity, interiorMaterial, 0);
            Pawn pawn = HeldPawn;
            if (pawn != null && !pawn.Dead && !pawn.Destroyed)
            {
                pawn.Drawer.renderer.EnsureGraphicsInitialized();
                PawnDrawParms parms = PawnDrawParms.DefaultFor(pawn);
                parms.facing = Rot4.South;
                parms.posture = PawnPosture.Standing;
                parms.rotDrawMode = RotDrawMode.Fresh;
                parms.flags |= PawnRenderFlags.NeverAimWeapon;
                // Keep the chamber projection proportional to its viewing window;
                // this matrix changes only this held pawn's current draw request.
                float chamberScale = TWLK_TiantuUtility.IsTiantuPawn(pawn) ? 5f / 6f : .55f;
                parms.matrix = Matrix4x4.TRS(ChamberPawnDrawPosition, Quaternion.identity,
                    new Vector3(chamberScale, 1f, chamberScale));
                pawn.Drawer.renderer.renderTree.ParallelPreDraw(parms);
                pawn.Drawer.renderer.renderTree.Draw(parms);
            }

            // Original shell is above the held pawn, so the opaque bottom hides its legs.
            Vector3 shell = drawLoc; shell.y += 0.16f;
            base.DrawAt(shell, flip);
            if (Assembly?.HasReadyPawn == true || Assembly?.ShowRebindPawnAsOutput == true)
            {
                Pawn output = Assembly.Output;
                output.Drawer.renderer.EnsureGraphicsInitialized();
                PawnDrawParms parms = PawnDrawParms.DefaultFor(output);
                parms.facing = Rot4.South; parms.posture = PawnPosture.Standing;
                parms.rotDrawMode = RotDrawMode.Fresh; parms.flags |= PawnRenderFlags.NeverAimWeapon;
                parms.matrix = Matrix4x4.TRS(PixelPosition(new Vector2(613.97f, 690f), drawLoc.y + .17f),
                    Quaternion.identity, new Vector3(5f / 6f, 1f, 5f / 6f));
                output.Drawer.renderer.renderTree.ParallelPreDraw(parms);
                output.Drawer.renderer.renderTree.Draw(parms);
            }
            else if (HasUnfinishedAssembly)
            {
                // Center the visible alpha bounds, rather than the 1024px canvas.
                Vector3 form = PixelPosition(new Vector2(613.35f, 567.54f), drawLoc.y + 0.17f);
                Graphics.DrawMesh(MeshPool.GridPlane(new Vector2(1.47f, 1.47f)), form,
                    Quaternion.identity, unfinishedMaterial, 0);
            }
            Vector3 glazing = drawLoc; glazing.y += 0.18f;
            Graphics.DrawMesh(MeshPool.GridPlane(FacilityDrawSize), glazing, Quaternion.identity, glassMaterial, 0);
        }
    }

    public sealed partial class Comp_TWLK_TiantuAssemblyFacility : IThingHolderWithDrawnPawn
    {
        public float HeldPawnDrawPos_Y => parent.DrawPos.y + 0.02f;
        public float HeldPawnBodyAngle => 0f;
        public PawnPosture HeldPawnPosture => PawnPosture.Standing;
    }

    public sealed class Graphic_TWLK_AssemblyUnfinished : Graphic_Single
    {
        public override void DrawWorker(Vector3 loc, Rot4 rot, ThingDef thingDef, Thing thing, float extraRotation)
        {
            // The bench renders its bound chassis at the left jig. A loose cancelled
            // project still has a normal world icon and can be hauled/rebound.
            if ((thing as UnfinishedThing)?.BoundBill?.billStack?.billGiver is Building_TWLK_TiantuAssemblyFacility)
                return;
            base.DrawWorker(loc, rot, thingDef, thing, extraRotation);
        }
    }

    // FA chooses its animation by JobDef name, even for a suspended pawn. Reuse
    // its ordinary sleep animation only while this facility actually holds a donor.
    [HarmonyPatch]
    internal static class TWLK_AssemblyDonorFacialRest
    {
        private static bool Prepare() => AccessTools.Method("FacialAnimation.FAHelper:GetJobName") != null;
        private static IEnumerable<MethodBase> TargetMethods()
        {
            MethodInfo method = AccessTools.Method("FacialAnimation.FAHelper:GetJobName");
            if (method != null) yield return method;
        }
        private static void Postfix(Pawn __0, ref string __result)
        {
            if (__0?.ParentHolder is Comp_TWLK_TiantuAssemblyFacility chamber && chamber.Donor == __0)
                __result = JobDefOf.LayDown.defName;
        }
    }

    [HarmonyPatch]
    internal static class TWLK_AssemblyDonorFacialStanding
    {
        private static bool Prepare() => AccessTools.Method("FacialAnimation.FAHelper:IsStanding") != null;
        private static IEnumerable<MethodBase> TargetMethods()
        {
            MethodInfo method = AccessTools.Method("FacialAnimation.FAHelper:IsStanding");
            if (method != null) yield return method;
        }
        private static void Postfix(Pawn __0, ref bool __result)
        {
            if (__0?.ParentHolder is Comp_TWLK_TiantuAssemblyFacility chamber && chamber.Donor == __0)
                __result = true;
        }
    }
}
