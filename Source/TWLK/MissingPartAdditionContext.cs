using System;
using HarmonyLib;
using Verse;

namespace TWLK
{
    /// <summary>
    /// 标记当前线程是否正在执行 Hediff_MissingPart.PostAdd。
    /// 在该流程中移除 AddedPart 时，不应再次添加 MissingBodyPart。
    /// </summary>
    [HarmonyPatch(typeof(Hediff_MissingPart), nameof(Hediff_MissingPart.PostAdd))]
    internal static class MissingPartAdditionContext
    {
        [ThreadStatic]
        private static int depth;

        internal static bool IsActive => depth > 0;

        [HarmonyPrefix]
        private static void Prefix()
        {
            depth++;
        }

        [HarmonyFinalizer]
        private static Exception Finalizer(Exception __exception)
        {
            if (depth > 0)
            {
                depth--;
            }

            return __exception;
        }
    }
}
