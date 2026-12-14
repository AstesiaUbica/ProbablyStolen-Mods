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
        private static void Postfix(GameItem item)
        {
            // 整机或容器交易只会重绘外层物品，内部电池的实际所有权也随之改变。
            if (!Bank.Loaded || item?.parentInventory == null) return;
            try
            {
                if (ReactorHelper.IsReactor(item))
                {
                    if (ReactorGrid.Connected(item)) Bank.CollectReactors(false);
                    if (item is GameItemElement reactor) GridVisuals.Refresh(reactor);
                    return;
                }
                if (item.contentWindow == null) return;
                foreach (var child in item.FindAllChildItems())
                {
                    if (child is GameItemElement view) GridVisuals.Refresh(view);
                }
            }
            catch (Exception ex) { Shell.ModEntry.Log("Grid ownership: " + ex.Message); }
        }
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
