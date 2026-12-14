using System;
using HarmonyLib;
using PSBatteryBank.Core;
using PSBatteryBank.Shell;
using PSBatteryBank.Ui;

namespace PSBatteryBank.Patch
{
    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.ResetData))]
    internal static class LeaveRunPatch
    {
        [HarmonyPrefix]
        private static void Prefix()
        {
            try { ModEntry.ResetSession(); }
            catch (Exception ex) { ModEntry.Log("场景清理异常 " + ex.Message); }
        }
    }

    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.SaveGame))]
    internal static class ReturnedMeterPatch
    {
        [HarmonyPrefix]
        private static void Prefix()
        {
            try { Meter.RemoveForSave(); }
            catch (Exception ex) { ModEntry.Log("卸载单据清理异常 " + ex.Message); }
        }

        [HarmonyPostfix]
        private static void Postfix()
        {
            if (!Refund.Returned) return;
            try { Meter.EnsureGiven(); }
            catch (Exception ex) { ModEntry.Log("恢复入口生成异常 " + ex.Message); }
        }
    }

    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.InitialSave))]
    internal static class InitialSavePatch
    {
        [HarmonyPrefix]
        private static void Prefix()
        {
            try
            {
                if (!Bank.IsCurrent) ModEntry.Activate();
                else Meter.RetryPlacement();
                // 天赋物品在 OnNewGameStarted 之后才落入库存，首次存档前再接入赠送的反应堆。
                if (ReactorGrid.Active)
                {
                    Bank.CollectReactors(false);
                    GridVisuals.RefreshAll();
                }
            }
            catch (Exception ex) { ModEntry.Log("初次发放电表异常 " + ex); }
        }
    }

    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.BeginDay))]
    internal static class DawnPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            try { Refund.ReturnAtDawn(); }
            catch (Exception ex) { ModEntry.Log("返还未完成，保留剩余电量 " + ex); }
        }
    }

    [HarmonyPatch(typeof(PowerHelper), nameof(PowerHelper.CanDrawPowerSource), new Type[] { typeof(GameItem), typeof(int) })]
    internal static class CanDrawPowerSourcePatch
    {
        [HarmonyPrefix]
        private static bool Prefix(GameItem gameItem, int amount, ref bool __result)
        {
            if (!Bank.Loaded || !Bank.IsManaged(gameItem)) return true;
            __result = Bank.CanDraw(gameItem, amount);
            return false;
        }
    }

    [HarmonyPatch(typeof(PowerHelper), nameof(PowerHelper.DrawPowerSource), new Type[] { typeof(GameItem), typeof(int) })]
    internal static class DrawPowerSourcePatch
    {
        [HarmonyPrefix]
        private static bool Prefix(GameItem gameItem, int amount, ref bool __result)
        {
            if (!Bank.Loaded || !Bank.IsManaged(gameItem)) return true;
            __result = Bank.TryDraw(gameItem, amount);
            return false;
        }
    }

    [HarmonyPatch(typeof(PowerHelper), nameof(PowerHelper.TryRemoveEnergy), new Type[] { typeof(GameItem), typeof(int), typeof(bool) })]
    internal static class TryRemoveEnergyPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(GameItem powerSourceItem, int desiredEnergy, ref int __result)
        {
            if (!Bank.Loaded || !Bank.IsManaged(powerSourceItem)) return true;
            __result = Bank.TryRemove(powerSourceItem, desiredEnergy);
            return false;
        }
    }
}
