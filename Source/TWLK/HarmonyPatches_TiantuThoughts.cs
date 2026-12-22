namespace TWLK
{
    // =========================================================
    // 旧版天菟裸体心情 Harmony Patch 已停用。
    //
    // 原因：
    // 不同 RimWorld 版本里，原版裸体 ThoughtWorker 的类型名或方法名可能不同。
    // 如果继续用 Harmony 动态寻找原版裸体 ThoughtWorker，很容易在启动扫描时找不到目标方法。
    //
    // 现在天菟裸体心情由独立 ThoughtWorker 处理：
    // ThoughtWorker_TiantuNakedExcited
    //
    // 这个文件保留为空壳，只用于说明旧方案已经废弃。
    // =========================================================
    public static class TWLK_DisabledOldTiantuNudityPatch
    {
    }
}
