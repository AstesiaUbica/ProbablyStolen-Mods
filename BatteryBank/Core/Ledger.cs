using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PSBatteryBank.Core
{
    internal readonly struct DailyRecord
    {
        public readonly int Day;
        public readonly int Generated;
        public readonly int Spent;
        public int Net => Generated - Spent;

        public DailyRecord(int day, int generated, int spent)
        {
            Day = day;
            Generated = generated;
            Spent = spent;
        }
    }

    /// <summary>只把设备实扣和夜间新产生、实际入池的电记作收支。转移电量不经过此账本。</summary>
    internal static class Ledger
    {
        private const string HistoryKey = "days.v1";
        private const string TodayKey = "todaySpent";
        private static readonly Dictionary<GameItem, int> baseline = new Dictionary<GameItem, int>();
        public static readonly List<DailyRecord> History = new List<DailyRecord>();
        public static int TodaySpent { get; private set; }
        public static bool InNight { get; private set; }
        public static int Generated { get; private set; }
        public static int NightSpent { get; private set; }
        private static int day;

        public static void Reset()
        {
            InNight = false;
            baseline.Clear();
            History.Clear();
            TodaySpent = Generated = NightSpent = 0;
        }

        public static void Load()
        {
            Reset();
            TodaySpent = Math.Max(0, ModHelper.GetModDataInt(Bank.ModId, TodayKey, 0));
            string data = ModHelper.GetModData(Bank.ModId, HistoryKey, "");
            foreach (string line in data.Split(';'))
            {
                string[] parts = line.Split(',');
                if (parts.Length != 3 || !ReadNonnegative(parts[0], out int savedDay)
                    || !ReadNonnegative(parts[1], out int gen) || !ReadNonnegative(parts[2], out int spent)) continue;
                if (History.Count > 0 && History[History.Count - 1].Day >= savedDay) continue;
                History.Add(new DailyRecord(savedDay, gen, spent));
            }
        }

        private static bool ReadNonnegative(string value, out int result)
        {
            return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out result);
        }

        public static void Spend(int actual)
        {
            if (actual <= 0) return;
            TodaySpent += actual;
            if (InNight) NightSpent += actual;
            else ModHelper.SetModDataInt(Bank.ModId, TodayKey, TodaySpent);
        }

        // 入睡前先把白天的余电收完，再记录基线。这样自充电池直接写标签也能计入。
        public static void BeginNight(List<GameItem> batteries)
        {
            baseline.Clear();
            day = StoreStation.GetDayCounter();
            Generated = NightSpent = 0;
            foreach (GameItem cell in batteries)
            {
                if (ReactorGrid.Connected(cell) || (Bank.CanRecharge(cell) && !Bank.IsDirect(cell)))
                    baseline[cell] = Bank.EnergyOf(cell);
            }
            InNight = true;
        }

        public static void Deposit(GameItem cell, int before, int after, int accepted)
        {
            if (!InNight || !baseline.TryGetValue(cell, out int original)) return;
            int produced = Math.Max(0, before - original);
            Generated += Math.Min(accepted, Math.Min(produced, before - after));
            baseline[cell] = after;
        }

        public static void FinishNight()
        {
            if (!InNight) return;
            InNight = false;
            baseline.Clear();
            while (History.Count > 0 && History[History.Count - 1].Day >= day)
                History.RemoveAt(History.Count - 1);
            History.Add(new DailyRecord(day, Generated, TodaySpent));
            var data = new StringBuilder();
            foreach (DailyRecord record in History)
            {
                if (data.Length > 0) data.Append(';');
                data.AppendFormat(CultureInfo.InvariantCulture, "{0},{1},{2}", record.Day, record.Generated, record.Spent);
            }
            ModHelper.SetModData(Bank.ModId, HistoryKey, data.ToString());
            TodaySpent = 0;
            ModHelper.SetModDataInt(Bank.ModId, TodayKey, 0);
        }
    }
}
