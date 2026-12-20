using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using PSBatteryBank.Ui;

namespace PSBatteryBank.Core
{
    internal static class Bank
    {
        public const string ModId = "ProbablyStolenBatteryBank";
        public const int BaseCapacity = 1000;
        private const string TagEnergy = "power_source_item_energy";
        private const string TagDirect = "psbb_direct";
        private static PlayerStore session;
        private static bool restored;
        private static bool ready;
        private static bool transferring;
        private static int nightStart;
        private static int cachedAvailable;
        private static float nextCheck;
        private static int lastCheckFrame = -1;

        public static bool IsCurrent => ready && PlayerStore.HasInstance && ReferenceEquals(session, PlayerStore.Instance);
        public static bool Loaded => IsCurrent && !Refund.Returned;
        public static int Pool { get; private set; }
        public static int Cap { get; private set; } = BaseCapacity;
        public static int LastGen { get; private set; }
        public static int NightSpent { get; private set; }
        public static int NightNet { get; private set; }

        public static void Reset()
        {
            session = null;
            ready = restored = transferring = false;
            Pool = LastGen = NightSpent = NightNet = nightStart = 0;
            Cap = BaseCapacity;
            Invalidate();
            Refund.Reset();
            Ledger.Reset();
        }

        // Early 时原版已经反序列化 playerStore，但还没有装好电池。此处禁止扫描和写回。
        public static void Restore(bool newGame)
        {
            session = PlayerStore.Instance;
            if (!newGame)
            {
                string raw = ModHelper.GetModData(ModId, "pool", null);
                if (raw != null)
                {
                    if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out int pool))
                        throw new InvalidOperationException("电量记录无效，暂停接管并保留原数据。");
                    Pool = pool;
                }
                Cap = Math.Max(BaseCapacity, Math.Max(Pool, ModHelper.GetModDataInt(ModId, "cap", BaseCapacity)));
                LastGen = ModHelper.GetModDataInt(ModId, "lastGen", 0);
                NightSpent = ModHelper.GetModDataInt(ModId, "nightSpent", 0);
                NightNet = ModHelper.GetModDataInt(ModId, "nightNet", 0);
                Ledger.Load();
                Refund.Load();
            }
            restored = true;
        }

        public static bool Activate()
        {
            if (!restored || !PlayerStore.HasInstance || !ReferenceEquals(session, PlayerStore.Instance)) return false;
            if (!TryInventory(out var items)) return false;
            ready = true;
            if (Loaded)
            {
                // 旧档可能已经把未开箱的容量写进 cap。库存完整后重算，保留已入池的余额。
                var cells = Cells(items, out int capacity);
                if (items.Exists(IsBehindLock)) Cap = Math.Max(Pool, capacity);
                Transfer(cells, capacity, false, false);
            }
            SaveBalance();
            return true;
        }

        public static void SaveBalance()
        {
            if (!IsCurrent) return;
            ModHelper.SetModDataInt(ModId, "pool", Pool);
            ModHelper.SetModDataInt(ModId, "cap", Cap);
        }

        public static bool IsManaged(GameItem cell)
        {
            return cell != null && cell.IsTag("power_source_item") && !CurrentConverterHelper.IsCurrentConverter(cell);
        }

        private static bool IsBehindLock(GameItem item)
        {
            // 开锁后仍有 LOCKED_CONTAINER_TAG，只有 LOCK_STATUS 的布尔值代表当前状态。
            return item != null && (item.IsTag(LockHelper.ITEM_BEHIND_LOCK_TAG)
                || (item.IsTag(LockHelper.LOCKED_CONTAINER_TAG) && item.ReadTagBool(LockHelper.LOCK_STATUS)));
        }

        public static bool CanAccess(GameItem item)
        {
            // 原版只标记箱内第一层。沿用有效所有权的父链，同时检查机器、内袋及外箱。
            for (var current = item; current != null; current = GraphUtils.FindParentType<GameItem>(current.parentInventory))
            {
                if (!GeneralHelper.IsItemOwned(current) || IsBehindLock(current)) return false;
            }
            return item != null;
        }

        public static bool IsOwnedPower(GameItem cell) => IsManaged(cell) && CanAccess(cell);
        public static bool IsHypertech(GameItem cell) => HypertechBatteryHelper.IsHypertechBattery(cell);
        public static bool CanRecharge(GameItem cell) => IsOwnedPower(cell) && !IsHypertech(cell)
            && !PowerHelper.IsDisposablePowerSource(cell) && MaxOf(cell) > 0;
        public static int EnergyOf(GameItem cell) => ReactorHelper.IsReactor(cell)
            ? ReactorHelper.GetEnergy(cell) : Math.Max(0, cell.ReadTagInt(TagEnergy));
        public static int MaxOf(GameItem cell) => ReactorHelper.IsReactor(cell)
            ? ReactorHelper.GetMaxEnergy(cell) : Math.Max(0, cell.ReadTagInt("power_source_item_max_energy"));
        public static bool IsDirect(GameItem cell) => cell != null && cell.IsTag(TagDirect) && EnergyOf(cell) > 0;

        public static void SetDirect(GameItem cell, bool enabled)
        {
            if (enabled) cell.ModifyTag(TagDirect, state => state.Enable().SetBool(true));
            else if (cell.IsTag(TagDirect)) cell.DisableTag(TagDirect);
        }

        // 读取失败与玩家确实没有电池是两种状态。检查已挂到场景的根容器，拒绝不完整的扫描。
        private static bool TryInventory(out List<GameItem> items)
        {
            items = null;
            var entry = EmporiumEntry.Instance;
            if (!PlayerStore.HasInstance || !ReferenceEquals(session, PlayerStore.Instance)
                || entry == null || entry.invElement == null || entry.backInvinvElement == null
                || entry.frontInvinvElement == null || entry.docInvElement == null || entry.dossier == null
                || entry.showcaseElement == null || entry.hiddenElement == null) return false;
            try
            {
                var found = session.FindAllItem(false);
                if (found == null || !found.Contains(entry.dossier)) return false;
                var parked = HiddenStashHelper.GetParkedItems();
                if (parked.Count > 0)
                {
                    var seen = new HashSet<GameItem>(found);
                    foreach (var item in parked) if (seen.Add(item)) found.Add(item);
                }
                items = found;
                return true;
            }
            catch (Exception ex)
            {
                Shell.ModEntry.Log("库存尚不可用，跳过本次收电 " + ex.Message);
                return false;
            }
        }

        public static List<GameItem> AllItems()
        {
            return TryInventory(out var items) ? items : new List<GameItem>();
        }

        public static bool TryGetItems(out List<GameItem> items) => TryInventory(out items);

        private static List<GameItem> Cells(List<GameItem> items, out int capacity)
        {
            var cells = new List<GameItem>();
            long total = BaseCapacity;
            foreach (GameItem item in items)
            {
                if (!ReactorGrid.Connected(item) && (!IsOwnedPower(item) || IsHypertech(item))) continue;
                total += MaxOf(item);
                cells.Add(item);
            }
            capacity = (int)Math.Min(int.MaxValue, total);
            return cells;
        }

        public static void ReadSummary(out int pending, out int usage, out int available, out int direct, out int reserved)
        {
            pending = usage = direct = reserved = 0;
            available = Pool;
            if (!Loaded || !TryInventory(out var items)) return;
            var cells = Cells(items, out int capacity);
            foreach (var cell in cells)
            {
                if (IsDirect(cell))
                {
                    direct += EnergyOf(cell);
                    reserved++;
                }
                else pending += EnergyOf(cell);
            }
            usage = MachineUsage(items);
            // 提前显示过夜时可用的实际容量，避免卖掉电池后高估储备。
            available = (int)Math.Min((long)Pool + pending, capacity);
        }

        private static int Available()
        {
            if (!TryInventory(out var items)) return Pool;
            var cells = Cells(items, out int capacity);
            long total = Pool;
            foreach (var cell in cells)
                if (!IsDirect(cell)) total += EnergyOf(cell);
            return (int)Math.Min(total, Math.Max(Cap, capacity));
        }

        public static int Need(GameItem cell, int amount)
        {
            int output = IsHypertech(cell) ? HypertechBatteryHelper.GetOutput(cell) : 0;
            return Math.Max(0, amount - output);
        }

        private static int Forecast(GameItem machine)
        {
            if (ModuleProgrammerHelper.IsProgrammer(machine))
            {
                if (!ModuleProgrammerHelper.IsHypertech(machine)
                    && ModuleProgrammerHelper.GetEnergy(machine) >= ModuleProgrammerHelper.MAX_ENERGY) return 0;
                return ModuleProgrammerHelper.GetNightlyRate(machine);
            }
            if (machine.IsTag(MachineTurboBoosterAdv.TURBO_BOOST_ADV))
                return machine.ReadTagInt(MachineTurboBoosterAdv.CURRENT_CHARGE_TAG) < MachineTurboBoosterAdv.POWER_TARGET
                    ? MachineTurboBoosterAdv.POWER_USE : 0;
            if (machine.IsTag(MachineTurboBoosterAdv.TURBO_BOOST_HYPERTECH))
                return MachineTurboBoosterAdv.GetHypertechChargeRate(machine);
            if (!machine.IsTag("machinery") || !machine.IsTag("is_machinery_powered")) return 0;
            return MachineryHelper.GetMachinePowerUsage(machine);
        }

        private static int MachineUsage(List<GameItem> items)
        {
            if (!Loaded) return 0;
            int usage = 0;
            foreach (var machine in items)
            {
                if (machine == null) continue;
                int demand = Forecast(machine);
                if (demand <= 0 || !CanAccess(machine)) continue;
                var cell = MachineHelper.GetBatterySlot(machine)?.childItem;
                if (IsOwnedPower(cell)) usage += Need(cell, demand);
            }
            return usage;
        }

        internal static void Invalidate()
        {
            nextCheck = -1;
            lastCheckFrame = -1;
            Meter.Invalidate();
        }

        internal static void RefreshContainerCapacity()
        {
            Invalidate();
            if (!Loaded || transferring || !TryInventory(out var items)) return;
            // 解锁只更新可用容量和待收统计。保留原始电量，等下一次正常收电。
            Cells(items, out int capacity);
            int updated = Math.Max(Pool, capacity);
            if (updated == Cap) return;
            Cap = updated;
            SaveBalance();
        }

        // 查电也会由图标、提示框和读档触发。只允许实际扣电路径转移余电。
        public static bool CanDraw(GameItem cell, int amount)
        {
            if (!Loaded || !IsOwnedPower(cell)) return false;
            int need = Need(cell, amount);
            if (Pool >= need) return true;
            if (transferring) return false;
            float now = Time.realtimeSinceStartup;
            if (Ledger.InNight || now >= nextCheck)
            {
                cachedAvailable = Available();
                nextCheck = now + 0.4f;
            }
            return cachedAvailable >= need;
        }

        private static void TopUp(int need)
        {
            if (Pool >= need || transferring) return;
            if (!Ledger.InNight && lastCheckFrame == Time.frameCount) return;
            Sweep();
            lastCheckFrame = Time.frameCount;
        }

        public static bool TryDraw(GameItem cell, int amount)
        {
            if (!Loaded || transferring || !IsOwnedPower(cell)) return false;
            int need = Need(cell, amount);
            TopUp(need);
            if (Pool < need) return false;
            Spend(need);
            return true;
        }

        public static int TryRemove(GameItem cell, int desired)
        {
            if (desired <= 0 || !Loaded || transferring || !IsOwnedPower(cell)) return 0;
            int need = Need(cell, desired);
            TopUp(need);
            int removed = Math.Min(Pool, need);
            Spend(removed);
            return removed + (desired - need);
        }

        private static void Spend(int amount)
        {
            if (amount <= 0) return;
            Pool -= amount;
            Invalidate();
            Ledger.Spend(amount);
            SaveBalance();
        }

        public static int FillFromPool(GameItem target, bool reserve, int limit = int.MaxValue)
        {
            if (!Loaded || transferring || !CanRecharge(target)) return 0;
            int before = EnergyOf(target);
            int give = Math.Min(limit, Math.Min(Pool, MaxOf(target) - before));
            if (give <= 0) return 0;
            transferring = true;
            try
            {
                try { PowerHelper.ChargeBattery(target, give, true); }
                catch (Exception ex) { Shell.ModEntry.Log("电池充电或贴图更新失败 " + ex.Message); }
                int actual = Math.Max(0, Math.Min(give, EnergyOf(target) - before));
                if (actual == 0) return 0;
                Pool -= actual;
                Invalidate();
                SaveBalance();
                SetDirect(target, reserve);
                return actual;
            }
            finally { transferring = false; }
        }

        private static int Absorb(List<GameItem> items, bool includeDirect, bool settleCapacity)
        {
            var cells = Cells(items, out int capacity);
            return Transfer(cells, capacity, includeDirect, settleCapacity);
        }

        public static void CollectReactors(bool generated)
        {
            if (!ReactorGrid.Active || transferring || !TryInventory(out var items)) return;
            // 扩容会消耗实体电池，按当前库存重算一次总容量，不在旧上限上重复相加。
            var cells = Cells(items, out int capacity);
            cells.RemoveAll(cell => !ReactorHelper.IsReactor(cell));
            Transfer(cells, capacity, false, false, generated);
        }

        private static int Transfer(List<GameItem> cells, int capacity, bool includeDirect, bool settleCapacity,
            bool countGeneration = true)
        {
            if (!Loaded || transferring) return 0;
            transferring = true;
            int credited = 0;
            try
            {
                // 拖动、切场景、读档和按需收电只能扩容。仅营业结束的稳定库存允许缩容。
                Cap = settleCapacity ? capacity : Math.Max(Cap, capacity);
                Pool = Math.Min(Pool, Cap);
                foreach (var cell in cells)
                {
                    int before = EnergyOf(cell);
                    if (before == 0)
                    {
                        SetDirect(cell, false);
                        continue;
                    }
                    if (!includeDirect && IsDirect(cell)) continue;
                    bool reactor = ReactorHelper.IsReactor(cell);
                    try
                    {
                        if (reactor) ReactorGrid.SetStored(cell, 0);
                        else cell.ModifyTag(TagEnergy, state => state.SetInt(0), false);
                    }
                    catch (Exception ex) { Shell.ModEntry.Log("收电时标签写入异常 " + ex.Message); }
                    int after = EnergyOf(cell);
                    int removed = before - after;
                    if (removed <= 0) continue;
                    int accepted = Math.Min(Cap - Pool, removed);
                    Pool += accepted;
                    credited += accepted;
                    if (countGeneration) Ledger.Deposit(cell, before, after, accepted);
                    if (reactor)
                    {
                        ReactorGrid.Refresh(cell);
                        continue;
                    }
                    if (after == 0) SetDirect(cell, false);
                    try { PowerHelper.UpdateEnergyCreditSprite(cell); }
                    catch (Exception ex) { Shell.ModEntry.Log("刷新电池贴图失败 " + ex.Message); }
                }
            }
            finally
            {
                transferring = false;
                Invalidate();
                SaveBalance();
            }
            return credited;
        }

        // 电池按原顺序返还完成后，反应堆可以接收剩余储电。
        public static void ReturnToReactor(GameItem reactor)
        {
            if (!ReactorGrid.Connected(reactor) || transferring || Pool == 0) return;
            int before = EnergyOf(reactor);
            int give = Math.Min(Pool, MaxOf(reactor) - before);
            if (give <= 0) return;
            transferring = true;
            try
            {
                ReactorGrid.SetStored(reactor, before + give);
            }
            finally
            {
                Pool -= Math.Max(0, Math.Min(give, EnergyOf(reactor) - before));
                transferring = false;
                Invalidate();
                SaveBalance();
            }
            ReactorGrid.Refresh(reactor);
        }

        public static int Sweep()
        {
            if (!Loaded || !TryInventory(out var items)) return 0;
            return Absorb(items, false, false);
        }

        public static int CollectAll()
        {
            if (!Loaded || Ledger.InNight || !TryInventory(out var items)) return 0;
            int gained = Absorb(items, true, false);
            GridVisuals.RefreshAll();
            return gained;
        }

        public static void BeginNight()
        {
            if (!Loaded || Ledger.InNight) return;
            if (!TryInventory(out var items)) return;
            int estimate = MachineUsage(items);
            var cells = Cells(items, out int capacity);
            Transfer(cells, capacity, false, true);
            nightStart = Pool;
            Ledger.BeginNight(cells);
            ModHelper.SetModDataInt(ModId, "nightUsage", estimate);
        }

        public static void FinishNight()
        {
            if (!Loaded || !Ledger.InNight) return;
            Sweep();
            LastGen = Ledger.Generated;
            NightSpent = Ledger.NightSpent;
            NightNet = Pool - nightStart;
            Ledger.FinishNight();
            ModHelper.SetModDataInt(ModId, "lastGen", LastGen);
            ModHelper.SetModDataInt(ModId, "nightSpent", NightSpent);
            ModHelper.SetModDataInt(ModId, "nightNet", NightNet);
            Shell.ModEntry.Log($"夜结 发电 {LastGen} / 设备耗电 {NightSpent} / 池 {nightStart} → {Pool}");
        }
    }
}
