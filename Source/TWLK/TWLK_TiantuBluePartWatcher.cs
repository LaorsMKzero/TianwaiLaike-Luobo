using Verse;

namespace TWLK
{
    /*
     * 重要修正：
     *
     * 这个组件以前会持续扫描天菟的蓝字机械部件状态。
     * 它的问题是：
     *
     * 1. 检测到 TWLK_BionicPowerArm / Leg / Hand / Foot 消失后，
     *    会登记对应身体部位“应该保持缺失”。
     *
     * 2. 如果玩家之后用控制台 RestorePart 恢复身体部位，
     *    它又会在 GameComponentTick 里发现 MissingBodyPart 被移除了，
     *    然后重新补回 MissingBodyPart。
     *
     * 这正是你遇到的：
     *
     *   “我恢复腿部，但代码强制又删除双腿”
     *
     * 正确逻辑应该是：
     *
     *   拆除机械肢体的瞬间 -> 对应身体部位变 MissingBodyPart
     *
     * 而不是：
     *
     *   只要没有机械肢体 Hediff -> 永久强制身体部位缺失
     *
     * 因此这个 watcher 必须彻底禁用。
     *
     * 现在这个类保留为空 GameComponent，只是为了兼容旧存档中已经存在的
     * TWLK_TiantuBluePartWatcher 组件记录，避免删除类后旧存档反序列化出问题。
     */
    public class TWLK_TiantuBluePartWatcher : GameComponent
    {
        public TWLK_TiantuBluePartWatcher(Game game)
        {
        }

        public override void GameComponentTick()
        {
            /*
             * 故意留空。
             *
             * 不再扫描天菟。
             * 不再登记“应该缺失”的部位。
             * 不再自动补 MissingBodyPart。
             */
        }

        public override void ExposeData()
        {
            base.ExposeData();

            /*
             * 故意不再保存任何 watcher 状态。
             *
             * 旧存档里如果有这个组件以前保存的数据，会被自然忽略。
             */
        }
    }
}
