using System;
using System.Collections.Generic;
using PSBatteryBank.Ui;

namespace PSBatteryBank.Core
{
    internal static class Refund
    {
        private const string StateKey = "refundState";
        private const int DeviceReserve = 80;
        private static bool dueAtDawn;
        public static bool Queued { get; private set; }
        public static bool Returned { get; private set; }
        public static int Amount { get; private set; }
        public static int Leftover => Returned ? Bank.Pool : 0;

        public static void Reset()
        {
            dueAtDawn = Queued = Returned = false;
            Amount = 0;
        }

        public static void Load()
        {
            int state = ModHelper.GetModDataInt(Bank.ModId, StateKey, 0);
            Queued = state == 1;
            Returned = state == 2;
            Amount = ModHelper.GetModDataInt(Bank.ModId, "refunded", 0);
        }

        public static void Queue()
        {
            if (!Bank.Loaded || Ledger.InNight) return;
            Queued = true;
            ModHelper.SetModDataInt(Bank.ModId, StateKey, 1);
        }

        public static void Cancel()
        {
            if (!Bank.Loaded || Ledger.InNight) return;
            Queued = dueAtDawn = false;
            ModHelper.SetModDataInt(Bank.ModId, StateKey, 0);
        }

        public static void Resume()
        {
            if (!Returned || !Bank.IsCurrent || !Bank.TryGetItems(out _)) return;
            Returned = false;
            Amount = 0;
            ModHelper.SetModDataInt(Bank.ModId, StateKey, 0);
            ModHelper.SetModDataInt(Bank.ModId, "refunded", 0);
            Bank.Sweep();
            GridVisuals.RefreshAll();
        }

        public static void ArmAtNightEnd()
        {
            dueAtDawn = Queued;
        }

        // BeginDay 完成后、原版保存前执行。只在已经完成一次夜间结算时生效。
        public static void ReturnAtDawn()
        {
            if (!dueAtDawn || !Queued || !Bank.Loaded) return;
            dueAtDawn = false;
            if (!Bank.TryGetItems(out var items)) return;
            var devices = new List<GameItem>();
            var external = new List<GameItem>();
            foreach (var item in items)
            {
                if (!Bank.CanRecharge(item)) continue;
                var host = item.parentInventory?.GetParentItem();
                bool powerSlot = host != null && host.IsTag("MACHINE_RECHARGABLE_TAG")
                    && ReferenceEquals(MachineHelper.GetBatterySlot(host)?.childItem, item);
                if (powerSlot) devices.Add(item);
                else external.Add(item);
            }

            int before = Bank.Pool;
            Distribute(devices, true);
            Distribute(external, false);
            Distribute(devices, false);
            foreach (var item in items)
            {
                if (Bank.Pool == 0) break;
                if (ReactorGrid.Connected(item)) Bank.ReturnToReactor(item);
            }
            foreach (var cell in devices) Bank.SetDirect(cell, false);
            foreach (var cell in external) Bank.SetDirect(cell, false);
            Amount = before - Bank.Pool;
            Queued = false;
            Returned = true;
            ModHelper.SetModDataInt(Bank.ModId, "refunded", Amount);
            ModHelper.SetModDataInt(Bank.ModId, StateKey, 2);
            Bank.SaveBalance();
            Meter.Invalidate();
            GridVisuals.RefreshAll();
            Shell.ModEntry.Log($"卸载返还 {Amount} kJ，未容纳 {Leftover} kJ，等待原版存档。");
        }

        private static void Distribute(List<GameItem> cells, bool points)
        {
            if (Bank.Pool == 0 || cells.Count == 0) return;
            var current = cells.ConvertAll(Bank.EnergyOf).ToArray();
            var capacities = cells.ConvertAll(Bank.MaxOf).ToArray();
            int[] plan = Plan(current, capacities, Bank.Pool, points);
            for (int i = 0; i < plan.Length; i++)
            {
                if (plan[i] > 0) Bank.FillFromPool(cells[i], false, plan[i]);
            }
        }

        // 找到可支付的最大公共水位。首轮以点数计，后两轮以各自容量的比例计。
        // 已有余电只补不抽，整数余量优先分给当前水位最低的电池。
        internal static int[] Plan(int[] current, int[] capacities, int budget, bool points)
        {
            var fill = new int[current.Length];
            double low = 0;
            double high = points ? DeviceReserve : 1;
            for (int pass = 0; pass < 48; pass++)
            {
                double level = (low + high) / 2;
                long cost = 0;
                for (int i = 0; i < current.Length; i++)
                {
                    int target = (int)Math.Min(capacities[i], points ? level : level * capacities[i]);
                    cost += Math.Max(0, target - current[i]);
                }
                if (cost > budget) high = level;
                else low = level;
            }

            var candidates = new List<int>();
            for (int i = 0; i < current.Length; i++)
            {
                int limit = points ? Math.Min(DeviceReserve, capacities[i]) : capacities[i];
                int target = (int)Math.Min(limit, points ? low : low * capacities[i]);
                fill[i] = Math.Max(0, target - current[i]);
                budget -= fill[i];
                if (current[i] + fill[i] < limit) candidates.Add(i);
            }
            double Level(int i) => (current[i] + fill[i]) / (points ? 1.0 : capacities[i]);
            candidates.Sort((a, b) =>
            {
                int order = Level(a).CompareTo(Level(b));
                return order == 0 ? a.CompareTo(b) : order;
            });
            foreach (int i in candidates)
            {
                if (budget == 0) break;
                fill[i]++;
                budget--;
            }
            return fill;
        }
    }
}
