using System;

namespace PSBatteryBank.Core
{
    // 反应堆是独立的储能设备。它不占机器电池槽，也不接受电表拖动直充。
    internal static class ReactorGrid
    {
        public static bool Active => Bank.Loaded && StartingPerk.IsMakeshiftReactor();

        public static bool Connected(GameItem item)
        {
            return ReactorHelper.IsReactor(item) && Active
                && GeneralHelper.IsItemEffectivelyOwned(item) && ReactorHelper.GetMaxEnergy(item) > 0;
        }

        public static void SetStored(GameItem reactor, int amount)
        {
            int target = Math.Max(0, Math.Min(amount, ReactorHelper.GetMaxEnergy(reactor)));
            reactor.ModifyTag(ReactorHelper.ENERGY_INT, state => state.Enable().SetInt(target));
        }

        public static void Refresh(GameItem reactor)
        {
            try { ReactorUpgradeWindow.RefreshIfOpen(reactor); }
            catch (Exception ex) { Shell.ModEntry.Log("刷新反应堆窗口失败 " + ex.Message); }
        }
    }
}
