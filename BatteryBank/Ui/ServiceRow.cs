using System;
using PSBatteryBank.Core;
using TMPro;
using UnityEngine;

namespace PSBatteryBank.Ui
{
    /// <summary>收工平板上的只读行。原版只对 storeService 里的实际服务计费。</summary>
    internal static class ServiceRow
    {
        private const string LegacyServiceId = "psbb_battery_bank";
        private static RectTransform _row;
        private static TextMeshProUGUI _name;
        private static TextMeshProUGUI _balance;
        private static string _tooltip;

        public static void Ensure()
        {
            // 旧存档可能带着 99999 的占位价格和已勾选状态。
            PlayerStore.Instance?.storeService?.RemoveAll(service => service?.id == LegacyServiceId);
        }

        public static void Reset()
        {
            if (_row != null)
            {
                _row.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(_row.gameObject);
            }
            _row = null;
            _name = null;
            _balance = null;
            _tooltip = null;
        }

        public static void Build(EndOfDayUIManager manager)
        {
            try
            {
                Reset();
                if (!Bank.Loaded || manager.UI == null) return;
                var frame = manager.UI.GetComponent<EndOfDayTabletFrame>();
                if (frame == null || frame.content == null) return;

                // 沿用平板原生行高、列宽和字号，滚动区域会计算本行高度。
                _row = TabletUI.RowRoot(frame.content, "PSBB_Grid", 30f);
                _row.SetAsFirstSibling();
                TabletUI.NewImage(_row, "Lightning", 8f, 4f, 14f, 20f, GridVisuals.Lightning, Color.white);
                _name = TabletUI.NewText(frame, _row, "Name", 32f, 0f, 330f, 28f,
                    FontLoader.FontRole.Noto_Sans, 18f, TabletStyle.INK, TextAlignmentOptions.MidlineLeft);
                _balance = TabletUI.NewText(frame, _row, "Balance", 368f, 0f, 130f, 28f,
                    FontLoader.FontRole.Noto_Sans, 20f, TabletStyle.INK, TextAlignmentOptions.MidlineRight);
                TabletUI.NewFlat(_row, "Separator", 0f, 28f, 502f, 2f, TabletStyle.ROW_SEPARATOR);
                TabletUI.AddTooltip(_row.gameObject, () => _tooltip);
                RefreshNow();
                TabletUI.ScrollToTop(frame.scroll);
            }
            catch (Exception ex)
            {
                Reset();
                Shell.ModEntry.Log("Grid row: " + ex.Message);
            }
        }

        public static void RefreshNow()
        {
            if (_row == null) return;
            if (!Bank.Loaded)
            {
                Reset();
                return;
            }
            if (!_row.gameObject.activeInHierarchy) return;
            Meter.Invalidate();
            Meter.ReadSummary(out _, out int usage, out int available);
            int balance = available - usage;
            bool enough = balance > 0 || (balance == 0 && usage == 0);
            _name.text = Loc.T(enough ? "grid_supply" : "grid_short");
            _balance.text = balance.ToString("+0;-0;0") + " kJ";
            _balance.color = enough ? TabletStyle.GREEN : TabletStyle.RED;
            _tooltip = Loc.T("usage", usage) + "\n" + Loc.T("balance", balance);
            TabletUI.AutoSize(_name);
            TabletUI.AutoSize(_balance);
        }
    }
}
