using System;
using HarmonyLib;
using PSBatteryBank.Core;
using PSBatteryBank.Ui;

namespace PSBatteryBank.Patch
{
    // 原版转换器从这两个接口分别获取抵扣额度、扣取反应堆电量。
    // 保留原有的现金扣款、夜间服务开关、费率与停电判定。
    [HarmonyPatch(typeof(ReactorHelper), nameof(ReactorHelper.GetStoreEnergy))]
    internal static class ReactorCreditPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(ref int __result)
        {
            if (!ReactorGrid.Active) return true;
            __result = 0;
            return false;
        }
    }

    [HarmonyPatch(typeof(ReactorHelper), nameof(ReactorHelper.DrawStoreEnergy))]
    internal static class ReactorDrawPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(ref int __result)
        {
            if (!ReactorGrid.Active) return true;
            __result = 0;
            return false;
        }
    }

    [HarmonyPatch(typeof(ReactorHelper), nameof(ReactorHelper.OnNight))]
    internal static class ReactorNightPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            // 原版先扣完好度、判定供电并计算升级后的实际产量。邻格充电由后续原版回调处理。
            if (!Ledger.InNight || !ReactorGrid.Active) return;
            try { Bank.CollectReactors(true); }
            catch (Exception ex) { Shell.ModEntry.Log("反应堆夜间入网失败 " + ex.Message); }
        }
    }

    [HarmonyPatch(typeof(ReactorHelper), nameof(ReactorHelper.AddCell))]
    internal static class ReactorExpansionPatch
    {
        [HarmonyPostfix]
        private static void Postfix(GameItem reactor)
        {
            if (!ReactorGrid.Connected(reactor)) return;
            try { Bank.CollectReactors(false); }
            catch (Exception ex) { Shell.ModEntry.Log("反应堆扩容后入网失败 " + ex.Message); }
        }
    }

    [HarmonyPatch(typeof(ReactorHelper), nameof(ReactorHelper.EnergyText))]
    internal static class ReactorCapacityPatch
    {
        [HarmonyPostfix]
        private static void Postfix(GameItem reactor, ref string __result)
        {
            if (ReactorGrid.Connected(reactor))
                __result = Loc.T("reactor_capacity", ReactorHelper.GetMaxEnergy(reactor));
        }
    }

    // 原版说明写着转换器优先使用储电，仅在生成提示框时替换，保留存档中的原文。
    [HarmonyPatch(typeof(GameItemElement), "GetTooltipBasic")]
    internal static class ReactorDescriptionPatch
    {
        [HarmonyPrefix]
        private static void Prefix(GameItemElement __instance, out string __state)
        {
            __state = null;
            if (!ReactorGrid.Connected(__instance)) return;
            __state = __instance.shortDescription ?? "";
            __instance.shortDescription = Loc.T("reactor_care") + "\n" + Loc.T("reactor_grid");
        }

        [HarmonyFinalizer]
        private static void Finalizer(GameItemElement __instance, string __state)
        {
            if (__state != null) __instance.shortDescription = __state;
        }
    }
}
