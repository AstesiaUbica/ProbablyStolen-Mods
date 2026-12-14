using System;
using PSBatteryBank.Core;
using PSBatteryBank.Ui;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

namespace PSBatteryBank.Shell
{
    public sealed class ModEntry : IMod
    {
        public void Init(ModManifest manifest) => Log("Init " + manifest.ID);

        public void OnEnable()
        {
            // 官方加载器已经为整个程序集应用 Harmony 补丁。
            ModHook.OnGameLoadedInit += ResetSession;
            ModHook.OnGameLoadedEarly += Restore;
            ModHook.OnGameLoadedLate += Activate;
            ModHook.OnNewGameStarted += NewGame;
            ModHook.OnGoingSleepEarly += BeginNight;
            ModHook.OnHandlingNightlyServicesEarly += Sweep;
            ModHook.OnHandlingNightlyServicesLate += Sweep;
            ModHook.OnGoingSleepLate += EndNight;
            ModHook.OnWakingUpEarly += Wake;
            ModHook.OnShutterOpenedLate += RetrySetup;
            ModHook.OnCreateTooltipLate += Meter.OnTooltip;
            LocalizationSettings.SelectedLocaleChanged += OnLanguage;
        }

        public void OnDisable()
        {
            ModHook.OnGameLoadedInit -= ResetSession;
            ModHook.OnGameLoadedEarly -= Restore;
            ModHook.OnGameLoadedLate -= Activate;
            ModHook.OnNewGameStarted -= NewGame;
            ModHook.OnGoingSleepEarly -= BeginNight;
            ModHook.OnHandlingNightlyServicesEarly -= Sweep;
            ModHook.OnHandlingNightlyServicesLate -= Sweep;
            ModHook.OnGoingSleepLate -= EndNight;
            ModHook.OnWakingUpEarly -= Wake;
            ModHook.OnShutterOpenedLate -= RetrySetup;
            ModHook.OnCreateTooltipLate -= Meter.OnTooltip;
            LocalizationSettings.SelectedLocaleChanged -= OnLanguage;
            ResetSession();
        }

        internal static void ResetSession()
        {
            Bank.Reset();
            MeterPanel.Close();
            WallMeter.Remove();
            GridVisuals.Reset();
        }

        private static void Restore() => Bank.Restore(false);

        private static void NewGame(string scenario)
        {
            ResetSession();
            Bank.Restore(true);
            Activate();
        }

        internal static void Activate()
        {
            ServiceRow.Ensure();
            if (!Bank.Activate())
            {
                Log("尚未获得完整库存，暂缓接管。");
                return;
            }
            GridVisuals.LoadPreference();
            Meter.EnsureGiven();
            GridVisuals.RefreshAll();
            WallMeter.Ensure();
            Log($"本局已恢复 {Bank.Pool}/{Bank.Cap} kJ，返还状态 {Refund.Returned}。");
        }

        private static void BeginNight()
        {
            MeterPanel.Close();
            Bank.BeginNight();
        }

        private static void RetrySetup()
        {
            if (Bank.IsCurrent) Meter.RetryPlacement();
            else Activate();
            if (Bank.IsCurrent) WallMeter.Ensure();
        }

        private static void Sweep() => Bank.Sweep();

        private static void EndNight()
        {
            if (!Ledger.InNight) return;
            Bank.FinishNight();
            Refund.ArmAtNightEnd();
        }

        private static void Wake()
        {
            if (!Bank.IsCurrent) Activate();
            if (!Bank.IsCurrent) return;
            Bank.Sweep();
            Meter.EnsureGiven();
            GridVisuals.RefreshAll();
            WallMeter.Ensure();
        }

        private static void OnLanguage(Locale locale)
        {
            if (!Bank.IsCurrent) return;
            MeterPanel.Close();
            Meter.EnsureGiven();
            WallMeter.Ensure();
            ServiceRow.RefreshNow();
        }

        internal static void Log(string message) => Debug.Log("[PSBB] " + message);
    }
}
