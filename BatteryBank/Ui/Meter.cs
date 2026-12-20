using System;
using PSBatteryBank.Core;
using UnityEngine;

namespace PSBatteryBank.Ui
{
    internal static class Meter
    {
        private const string MeterId = "slip";
        private const string MarkerTag = "psbb_meter";
        private const string LegacyName = "电力总表";
        private static float cacheUntil = -1;
        private static int pending, direct, directCount, usage, available;
        private static bool needsPlacement;

        public static void Invalidate() => cacheUntil = -1;

        internal static void ReadSummary(out int waiting, out int demand, out int usable)
        {
            if (Time.realtimeSinceStartup >= cacheUntil)
            {
                Bank.ReadSummary(out pending, out usage, out available, out direct, out directCount);
                cacheUntil = Time.realtimeSinceStartup + 0.5f;
            }
            waiting = pending;
            demand = usage;
            usable = available;
        }

        private static bool IsMeter(GameItem item)
        {
            if (item == null || item.identifier != MeterId) return false;
            // 0.5.1 保存了 valueBool=true，但没有启用该标签。更早版本只有单据名。
            return item.IsTag(MarkerTag) || item.ReadTagBool(MarkerTag)
                || (GeneralHelper.HasCustomName(item) && GeneralHelper.GetCustomName(item) == LegacyName);
        }

        public static void EnsureGiven()
        {
            if (!Bank.IsCurrent || !Bank.TryGetItems(out var items)) return;
            bool found = false;
            foreach (GameItem item in items)
            {
                if (!IsMeter(item) || !GeneralHelper.IsItemEffectivelyOwned(item)) continue;
                Bind(item);
                found = true;
            }
            needsPlacement = !found;
            if (found) return;

            GameItem meter = ModHelper.SpawnItem(MeterId);
            if (meter == null) return;
            ModHelper.SetItemOwnerShip(meter, true);
            Bind(meter);
            var e = EmporiumEntry.Instance;
            var store = PlayerStore.Instance;
            // backInvinvElement 是随存档保存的玩家侧柜台。顾客侧在过夜时会清空。
            if (store.currentClientInstance == null && !Refund.Returned)
            {
                var previous = store.currentNegociatedItem;
                try
                {
                    // 先固定，避免柜台的添加回调把新发单据当作待售物。
                    ItemPinHelper.SetPinned(meter, true);
                    TryPlace(e.backInvinvElement, meter);
                }
                finally
                {
                    if (store.currentNegociatedItem == meter) store.currentNegociatedItem = previous;
                    if (meter.parentInventory == null) ItemPinHelper.SetPinned(meter, false);
                }
            }
            if (meter.parentInventory == null) TryPlace(e.invElement, meter);
            if (meter.parentInventory == null) TryPlace(e.dossier.contentWindow?.child as GameGridInventory, meter);
            if (meter.parentInventory == null)
            {
                meter.Destroy();
                Shell.ModEntry.Log("电表暂时无处放置，开门或次日重试。");
                return;
            }
            needsPlacement = false;
            ModHelper.SetModDataBool(Bank.ModId, "meterGiven", true);
            string location = meter.parentInventory == e.backInvinvElement ? "交易柜台"
                : meter.parentInventory == e.invElement ? "主库存" : "档案箱";
            Shell.ModEntry.Log("电表已放入" + location);
        }

        public static void RetryPlacement()
        {
            if (needsPlacement) EnsureGiven();
        }

        // 返还后只在装有本模组的当前会话中提供恢复入口，原版存档无需保留单据。
        public static void RemoveForSave()
        {
            if (!Bank.IsCurrent || !Refund.Returned || !Bank.TryGetItems(out var items)) return;
            foreach (var item in items)
            {
                if (item?.identifier == MeterId && item.ReadTagBool(MarkerTag)
                    && GeneralHelper.IsItemEffectivelyOwned(item)) item.Destroy();
            }
        }

        private static void TryPlace(GameGridInventory grid, GameItem item)
        {
            if (grid == null || !grid.MayHaveValidInventorySlot(item)) return;
            // TryAcceptAllMid 会先搜索海报等子容器。逐格检查本层，从上方中央向两边找。
            var shape = new GridShapeBuilder(item.modifiedShape);
            int columns = grid.inventoryShape.width - shape.width + 1;
            int rows = grid.inventoryShape.height - shape.height + 1;
            int center = (columns - 1) / 2;
            for (int y = 0; y < rows; y++)
            {
                for (int i = 0; i < columns; i++)
                {
                    int x = center + (i % 2 == 0 ? -i / 2 : (i + 1) / 2);
                    var slot = grid.TryInventorySlot(item, 1, shape.SetPosition(x, y));
                    if (slot == null || slot.numTransfer < 1 || slot.targetItem != null) continue;
                    slot.TryAcceptOnce(1);
                    if (item.parentInventory != null) return;
                }
            }
        }

        private static void Bind(GameItem item)
        {
            if (!item.IsTag(MarkerTag)) item.ModifyTag(MarkerTag, state => state.Enable().SetBool(true));
            string name = Loc.T("meter_name");
            if (!GeneralHelper.HasCustomName(item) || GeneralHelper.GetCustomName(item) != name)
                GeneralHelper.SetCustomName(item, name);
            item.mayActivateSlotItemFunc = CanActivate;
            item.canActivateSlotItemFunc = CanActivate;
            item.onActivateSlotItemFunc = Open;
            item.mayItemTargetItemFunc = CanTarget;
            item.canItemTargetItemFunc = CanTarget;
            item.onItemTargetItemFunc = Charge;
        }

        private static bool CanUse(GameItem item) => Bank.IsCurrent && !Ledger.InNight && IsMeter(item)
            && Bank.CanAccess(item);

        private static bool CanActivate(GameItem item, GameInventory inventory, SlotMarker slot) => CanUse(item);

        private static void Open(GameItem item, GameInventory inventory, SlotMarker slot)
        {
            if (!CanUse(item)) return;
            try { MeterPanel.Open(); }
            catch (Exception ex) { Shell.ModEntry.Log("电表窗口打开失败 " + ex); }
        }

        private static bool CanTarget(GameItem item, GameItem cell)
        {
            return Bank.Loaded && CanUse(item) && Bank.CanRecharge(cell)
                && Bank.Pool > 0 && Bank.EnergyOf(cell) < Bank.MaxOf(cell);
        }

        private static void Charge(GameItem item, GameItem cell)
        {
            if (!CanTarget(item, cell)) return;
            Bank.FillFromPool(cell, true);
            if (cell is GameItemElement view) GridVisuals.Refresh(view);
            ServiceRow.RefreshNow();
        }

        public static void OnTooltip(RichTextBuilder builder, GameItem item)
        {
            if (!Bank.IsCurrent || item == null || builder == null) return;
            if (!IsMeter(item))
            {
                if (!Bank.Loaded || !Bank.IsManaged(item) || Bank.IsHypertech(item)) return;
                if (!Bank.IsOwnedPower(item))
                {
                    if (!GeneralHelper.IsItemEffectivelyOwned(item)) builder.AddLine(Loc.T("battery_foreign"));
                    return;
                }
                if (Bank.IsDirect(item)) builder.AddLine(Loc.T("battery_direct", Bank.EnergyOf(item)));
                else builder.AddLine(Loc.T("battery_grid"));
                return;
            }

            if (Refund.Returned)
            {
                builder.AddLine(Loc.T("returned", Refund.Amount, Refund.Leftover));
                builder.AddLine(Loc.T("resume"));
                return;
            }
            ReadSummary(out _, out _, out _);
            builder.AddLine(Loc.T("pool", Bank.Pool, Bank.Cap));
            if (pending > 0) builder.AddLine(Loc.T("pending", pending));
            if (direct > 0) builder.AddLine(Loc.T("direct", direct, directCount));
            builder.AddLine(Loc.T("usage", usage));
            if (Ledger.History.Count > 0)
                builder.AddLine(Loc.T("last", Bank.LastGen, Bank.NightSpent, Bank.NightNet.ToString("+0;-0;0")));
            if (usage > 0 && available <= usage) builder.AddLine(Loc.T("low"));
            if (Refund.Queued) builder.AddLine(Loc.T("queued"));
            builder.AddLine(Loc.T("open_hint"));
            builder.AddLine(Loc.T("drag_hint"));
        }
    }
}
