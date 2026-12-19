namespace DressSort
{
    public partial class WardrobeService
    {
        /// <summary>通用纽扣余额。与旧星数、制作材料及其库存上限相互独立。</summary>
        public int ButtonBalance => data.buttonBalance;

        // 复合奖励在调用方统一存档，返回实际增加值供结算显示。
        int CreditButtons(int amount)
        {
            if (amount <= 0) return 0;
            int added = System.Math.Min(amount, int.MaxValue - data.buttonBalance);
            data.buttonBalance += added;
            return added;
        }

        public int AddButtons(int amount)
        {
            int added = CreditButtons(amount);
            if (added > 0) Save();
            return added;
        }

        public bool TrySpendButtons(int amount)
        {
            if (amount <= 0 || amount > data.buttonBalance) return false;
            data.buttonBalance -= amount;
            Save();
            return true;
        }
    }
}
