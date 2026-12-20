using System;
using HarmonyLib;
using PSBatteryBank.Core;
using PSBatteryBank.Ui;

namespace PSBatteryBank.Patch
{
    // 原版在充电、入槽、取出和所有权变化时重绘物品，快速换图另走 ValidatePartialSprite。
    [HarmonyPatch(typeof(GameItemElement), nameof(GameItemElement.ValidateSelect))]
    internal static class BatterySpritePatch
    {
        [HarmonyPostfix]
        private static void Postfix(GameItemElement __instance) => GridVisuals.Refresh(__instance);
    }

    [HarmonyPatch(typeof(GameItemElement), nameof(GameItemElement.ValidatePartialSprite))]
    internal static class BatteryQuickSpritePatch
    {
        [HarmonyPostfix]
        private static void Postfix(GameItemElement __instance) => GridVisuals.Refresh(__instance);
    }

    [HarmonyPatch(typeof(GameItemElement), nameof(GameItemElement.Destroy))]
    internal static class BatteryDestroyPatch
    {
        [HarmonyPrefix]
        private static void Prefix(GameItemElement __instance) => GridVisuals.Forget(__instance);
    }

    [HarmonyPatch(typeof(GeneralHelper), nameof(GeneralHelper.SetItemOwned))]
    internal static class ContainerOwnershipPatch
    {
        [HarmonyPostfix]
        private static void Postfix(GameItem item) => RefreshContents(item, false);

        internal static void RefreshContents(GameItem item, bool lockChanged)
        {
            if (!Bank.Loaded || item?.parentInventory == null) return;
            try
            {
                if (lockChanged) Bank.RefreshContainerCapacity();
                else Bank.Invalidate();
                if (ReactorHelper.IsReactor(item))
                {
                    if (ReactorGrid.Connected(item)) Bank.CollectReactors(false);
                }
                if (item is GameItemElement outer) GridVisuals.Refresh(outer);
                if (item.contentWindow == null) return;
                // 归属或锁状态变化只会重绘外层物品，嵌套电池需要单独刷新。
                foreach (var child in item.FindAllChildItems())
                {
                    if (child is GameItemElement view) GridVisuals.Refresh(view);
                }
            }
            catch (Exception ex) { Shell.ModEntry.Log("Grid access: " + ex.Message); }
        }
    }

    [HarmonyPatch(typeof(LockHelper), nameof(LockHelper.LockUpContainer))]
    internal static class ContainerLockedPatch
    {
        [HarmonyPostfix]
        private static void Postfix(GameItem gameItem) => ContainerOwnershipPatch.RefreshContents(gameItem, true);
    }

    [HarmonyPatch(typeof(LockHelper), nameof(LockHelper.UnlockContainer))]
    internal static class ContainerUnlockedPatch
    {
        // 原版开箱可能重抽物品，需在最终内容和子项标记都已更新后刷新。
        [HarmonyPostfix]
        private static void Postfix(GameItem item) => ContainerOwnershipPatch.RefreshContents(item, true);
    }

    [HarmonyPatch(typeof(EndOfDayUIManager), nameof(EndOfDayUIManager.InitUI))]
    internal static class EndOfDayGridPatch
    {
        [HarmonyPrefix]
        private static void Prefix() => ServiceRow.Ensure();

        [HarmonyPostfix]
        private static void Postfix(EndOfDayUIManager __instance) => ServiceRow.Build(__instance);
    }
}
