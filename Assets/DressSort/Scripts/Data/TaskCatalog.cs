namespace DressSort
{
    /// <summary>前四项对应存档中的固定槽位。通关全部主线后替换两个需要关卡的目标。</summary>
    public static class TaskCatalog
    {
        public enum Goal { Clear = 0, Pack = 1, Dress = 2, Tool = 3, CheckIn, Dispatch }
        public const int GoalCount = 4;
        public const int TierCount = 2;
        public static int Required(int tier) => (tier + 1) * 2;

        // 两档各限领一次，完成四项可累计获得八枚。
        public static int ButtonsFor(int tier) => tier == 0 ? 3 : tier == 1 ? 5 : 0;
    }
}
