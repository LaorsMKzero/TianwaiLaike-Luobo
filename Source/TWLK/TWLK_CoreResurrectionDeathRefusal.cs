using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace TWLK
{
    internal static class TWLK_CoreResurrectionDeathRefusal
    {
        private static bool lateCleanupPatched;
        private static readonly FieldInfo Resurrecting = AccessTools.Field(typeof(Hediff_DeathRefusal), "resurrecting");
        private static readonly MethodInfo LateCallback = AccessTools.Method(typeof(Hediff_DeathRefusal), "Resurrect", Type.EmptyTypes);
        private static bool Invalid(Hediff_DeathRefusal hediff) => TWLK_CoreResurrectionPolicy.Refuse(hediff.pawn);
        private static void CleanExistingWarmup(Hediff_DeathRefusal hediff)
        {
            if (Resurrecting == null || Resurrecting.FieldType != typeof(bool) || LateCallback == null)
                throw new InvalidOperationException("[TWLK] DeathRefusal native cleanup shape unavailable");
            if (!(bool)Resurrecting.GetValue(hediff)) return;
            if (!lateCleanupPatched) throw new InvalidOperationException("[TWLK] DeathRefusal guarded late cleanup was not patched");
            // Read the private state only; native callback performs its own three cleanup operations.
            LateCallback.Invoke(hediff, Array.Empty<object>());
        }
        [HarmonyPatch(typeof(Hediff_DeathRefusal), "Use", new Type[0])]
        private static class Use
        {
            private static bool Prefix(Hediff_DeathRefusal __instance)
            {
                if (!TWLK_TiantuUtility.IsTiantuPawn(__instance.pawn)) return true;
                if (Scribe.mode != LoadSaveMode.Inactive || !UnityData.IsInMainThread) return false;
                if (!Invalid(__instance)) return true;
                CleanExistingWarmup(__instance);
                TWLK_CoreResurrectionPolicy.Feedback(__instance.pawn.Corpse);
                return false;
            }
        }
        [HarmonyPatch(typeof(Hediff_DeathRefusal), "TryTriggerAIWarmupResurrection", new Type[0])]
        private static class AIWarmup
        {
            private static bool Prefix(Hediff_DeathRefusal __instance)
            {
                if (!TWLK_TiantuUtility.IsTiantuPawn(__instance.pawn)) return true;
                if (Scribe.mode != LoadSaveMode.Inactive)
                {
                    DeferredWarmup.Register(__instance);
                    return false;
                }
                return !Invalid(__instance);
            }
        }
        [HarmonyPatch(typeof(Hediff_DeathRefusal), "TryTriggerReadyEffect", new Type[0])]
        private static class ReadyEffect
        {
            private static bool Prefix(Hediff_DeathRefusal __instance) => !Invalid(__instance);
        }
        [HarmonyPatch(typeof(Hediff_DeathRefusal), nameof(Hediff_DeathRefusal.GetGizmos), new Type[0])]
        private static class Gizmos
        {
            private static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> values, Hediff_DeathRefusal __instance)
            {
                foreach (Gizmo gizmo in values)
                {
                    if (Invalid(__instance) && gizmo is Command_ActionWithLimitedUseCount command
                        && command.defaultLabel == "CommandSelfResurrect".Translate().ToString())
                        command.Disable(TWLK_CoreResurrectionPolicy.IneffectiveKey.Translate());
                    yield return gizmo;
                }
            }
        }
        [HarmonyPatch(typeof(Hediff_DeathRefusal), "Resurrect", new Type[0])]
        private static class LateResurrection
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
            {
                var code = instructions.ToList();
                MethodInfo animation = AccessTools.Method(typeof(PawnRenderer), nameof(PawnRenderer.SetAnimation), new[] { typeof(AnimationDef) });
                MethodInfo resurrection = AccessTools.Method(typeof(RimWorld.ResurrectionUtility), nameof(RimWorld.ResurrectionUtility.TryResurrect), new[] { typeof(Pawn), typeof(RimWorld.ResurrectionParams) });
                FieldInfo state = AccessTools.Field(typeof(Hediff_DeathRefusal), "resurrecting");
                int[] anchors = code.Select((c,i)=>c.Calls(animation)?i:-1).Where(i=>i>=0).ToArray();
                int[] resurrects = code.Select((c,i)=>c.Calls(resurrection)?i:-1).Where(i=>i>=0).ToArray();
                int[] writes = code.Select((c,i)=>c.opcode==OpCodes.Stfld && Equals(c.operand,state)?i:-1).Where(i=>i>=0).ToArray();
                int[] ends = code.Select((c,i)=>c.operand is MethodInfo m && m.DeclaringType==typeof(Verse.Sound.Sustainer) && m.Name=="End"?i:-1).Where(i=>i>=0).ToArray();
                if (animation==null || resurrection==null || state?.FieldType!=typeof(bool)
                    || anchors.Length!=1 || resurrects.Length!=1 || writes.Length!=1 || ends.Length!=1
                    || !(ends[0]<writes[0] && writes[0]<anchors[0] && anchors[0]<resurrects[0])
                    || code.Any(c=>c.blocks.Count!=0) || anchors[0]+1>=code.Count || code[anchors[0]+1].labels.Count!=0)
                    throw new InvalidOperationException("[TWLK] DeathRefusal.Resurrect native cleanup/cost shape changed; guarded patch refused");
                Label resume=generator.DefineLabel();code[anchors[0]+1].labels.Add(resume);
                code.InsertRange(anchors[0]+1,new[]{new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(TWLK_CoreResurrectionDeathRefusal),nameof(Invalid))),
                    new CodeInstruction(OpCodes.Brfalse,resume),new CodeInstruction(OpCodes.Ret)});
                lateCleanupPatched=true;
                return code;
            }
        }
        internal static class DeferredWarmup
        {
            private static readonly HashSet<Hediff_DeathRefusal> Pending = new HashSet<Hediff_DeathRefusal>();
            private static Game owner;
            private static bool scheduled;
            private static readonly MethodInfo Trigger = AccessTools.Method(typeof(Hediff_DeathRefusal), "TryTriggerAIWarmupResurrection", Type.EmptyTypes);
            internal static void Register(Hediff_DeathRefusal hediff)
            {
                lock(Pending)
                {
                    if(owner!=Current.Game){Pending.Clear();owner=Current.Game;scheduled=false;}
                    Pending.Add(hediff);
                }
                if(UnityData.IsInMainThread)Schedule();
            }
            internal static void Schedule()
            {
                if(!UnityData.IsInMainThread)return;
                Game game=Current.Game;
                lock(Pending)
                {
                    if(owner!=game||scheduled||Pending.Count==0)return;
                    scheduled=true;
                }
                LongEventHandler.ExecuteWhenFinished(()=>
                {
                    lock(Pending){if(Current.Game!=game||owner!=game)return;scheduled=false;}
                    Drain();
                });
            }
            internal static void Drain()
            {
                if(!UnityData.IsInMainThread||Scribe.mode!=LoadSaveMode.Inactive||Current.ProgramState!=ProgramState.Playing)return;
                Hediff_DeathRefusal[] work;
                lock(Pending)
                {
                    if(owner!=Current.Game){Pending.Clear();owner=Current.Game;scheduled=false;}
                    if(Pending.Count==0)return;
                    work=new Hediff_DeathRefusal[Pending.Count];Pending.CopyTo(work);Pending.Clear();
                }
                if(Trigger==null||Trigger.ReturnType!=typeof(void)||Trigger.GetParameters().Length!=0)
                    throw new InvalidOperationException("[TWLK] Native DeathRefusal AI warmup signature changed");
                foreach(var hediff in work)
                {
                    Pawn pawn=hediff?.pawn;
                    if(pawn==null||pawn.Destroyed||!pawn.Dead||pawn.health?.hediffSet?.hediffs==null)continue;
                    bool registered=false;
                    foreach(var actual in pawn.health.hediffSet.hediffs)if(ReferenceEquals(actual,hediff)){registered=true;break;}
                    if(registered)Trigger.Invoke(hediff,Array.Empty<object>());
                }
            }
            internal static void Clear(){lock(Pending){Pending.Clear();owner=null;scheduled=false;}}
        }
    }
}

namespace TWLK
{
    public sealed class TWLK_CoreDeathRefusalGameComponent : GameComponent
    {
        public TWLK_CoreDeathRefusalGameComponent(Game game) { TWLK_CoreResurrectionDeathRefusal.DeferredWarmup.Clear(); }
        public override void FinalizeInit(){TWLK_CoreResurrectionDeathRefusal.DeferredWarmup.Schedule();}
        public override void LoadedGame(){TWLK_CoreResurrectionDeathRefusal.DeferredWarmup.Schedule();}
        public override void GameComponentUpdate(){TWLK_CoreResurrectionDeathRefusal.DeferredWarmup.Drain();}
    }
}
