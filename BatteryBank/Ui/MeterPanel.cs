using System;
using PSBatteryBank.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PSBatteryBank.Ui
{
    /// <summary>电表使用游戏的机械窗口、纸张层和返回键。图表按真实游戏日排列。</summary>
    internal sealed class MeterPanel : MonoBehaviour, IScrollHandler
    {
        private const string WindowId = Bank.ModId + ".meter";
        private const string GuideSeenKey = "guideSeen";
        private static readonly string[] GuideSections =
            { "help_start", "help_actions", "help_icons", "help_wall", "help_night", "help_reactor", "help_remove" };
        private const int DaysPerPage = 7;
        private const float Width = 792f;
        private const float RowHeight = 38f;
        private static readonly Color Production = new Color32(107, 222, 244, 255);
        private static readonly Color Consumption = new Color32(252, 182, 105, 255);
        private static readonly Color Positive = new Color32(167, 225, 127, 255);
        private static readonly Color Negative = new Color32(255, 120, 112, 255);
        private static readonly Color Ink = new Color32(235, 235, 224, 255);
        private static readonly Color Muted = new Color32(195, 193, 185, 255);
        private static readonly Color Plate = new Color32(36, 32, 46, 255);
        private static readonly Color Track = new Color32(70, 65, 82, 255);

        private CustomUIBuilder _builder;
        private RectTransform _canvas;
        private RectTransform Body => _builder.CurrentContainer;
        private int _page;
        private int _collected = -1;
        private bool _confirming;
        private bool _showGuide;
        private bool _firstVisit;
        private float _nextScroll;
        private float _nextRefresh;
        private int _displayedPool;
        private int _displayedCap;
        private int _displayedSpend;
        private int _pending;
        private int _demand;
        private int _available;

        public static void Open(bool dashboard = false)
        {
            var manager = CustomUIManager.Instance;
            if (manager == null || (!Bank.Loaded && !Refund.Returned)) return;
            bool paper = CustomUIManager.HasLayer(CustomUIManager.LAYER_PAPER);
            var builder = manager.CreateWindow(WindowId, Loc.T("meter_name"),
                paper ? CustomUIManager.LAYER_PAPER : CustomUIManager.LAYER_OVERLAY,
                null, CustomUIManager.Style.Machinery);
            // StoreUIManager already closes the topmost paper on Esc. Registering
            // a second handler there could also close the inventory behind it.
            builder.Center().SetDraggable(true).SetCloseOnEscape(!paper);
            var window = builder.Handle;
            try
            {
                var panel = window.root.AddComponent<MeterPanel>();
                panel._builder = builder;
                panel._firstVisit = !dashboard && Bank.Loaded && !ModHelper.GetModDataBool(Bank.ModId, GuideSeenKey, false);
                panel._showGuide = panel._firstVisit;
                panel._canvas = window.Rect.parent as RectTransform;
                var layout = panel.Body.GetComponent<VerticalLayoutGroup>();
                if (layout != null) layout.enabled = false;
                panel.Draw();
                builder.Show();
                if (paper) PaperPanelFocusStamp.BumpPanel(window.root);
                if (panel._firstVisit) ModHelper.SetModDataBool(Bank.ModId, GuideSeenKey, true);
            }
            catch
            {
                window.Close();
                throw;
            }
        }

        public static void Close()
        {
            var manager = CustomUIManager.Instance;
            if (manager != null) manager.CloseWindow(WindowId);
        }

        private void Update()
        {
            if (_builder == null || !_builder.Handle.IsAlive || Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 0.5f;
            if (!Bank.Loaded && !Refund.Returned)
            {
                Close();
                return;
            }
            FitCanvas();
            if (_confirming || _showGuide || Refund.Returned) return;
            // Installing a cell or switching a machine off can change the
            // forecast without changing the pool. Reuse the tooltip snapshot.
            Meter.ReadSummary(out int pending, out int demand, out int available);
            if (_displayedPool == Bank.Pool && _displayedCap == Bank.Cap && _displayedSpend == Ledger.TodaySpent
                && _pending == pending && _demand == demand && _available == available) return;
            _collected = -1;
            Draw();
        }

        private void FitCanvas()
        {
            var rect = _builder.Handle.Rect;
            if (_canvas == null || rect == null || rect.parent != _canvas) return;
            var area = _canvas.rect;
            if (area.width <= 32 || area.height <= 32) return;
            float scale = Mathf.Min(1f, Mathf.Min((area.width - 32f) / rect.sizeDelta.x,
                (area.height - 32f) / rect.sizeDelta.y));
            rect.localScale = new Vector3(scale, scale, 1f);
        }

        public void OnScroll(PointerEventData data)
        {
            if (data.scrollDelta.y == 0) return;
            data.Use();
            if (_confirming || _showGuide || Refund.Returned || Time.unscaledTime < _nextScroll) return;
            _nextScroll = Time.unscaledTime + 0.15f;
            TurnPage(data.scrollDelta.y > 0 ? 1 : -1);
        }

        private void TurnPage(int offset)
        {
            int next = _page + offset;
            if (next < 0 || next * DaysPerPage >= Ledger.History.Count) return;
            _page = next;
            Draw();
        }

        private void Draw()
        {
            CustomUIBuilder.ClearContainer(Body);
            if (Refund.Returned)
            {
                Label(Loc.T("returned", Refund.Amount, Refund.Leftover), 20, 8, Width - 40, 112,
                    20, Ink, TextAlignmentOptions.Center, true);
                Button("resume", 0, 140, 488, () => { Refund.Resume(); Draw(); });
                Button("close", 500, 140, 292, Close);
                Resize(180);
                return;
            }
            if (_showGuide)
            {
                DrawGuide();
                return;
            }
            if (_confirming)
            {
                Label(Loc.T("uninstall_title"), 0, 0, Width, 42, 23, Consumption, TextAlignmentOptions.Center);
                Label(Loc.T("uninstall_info"), 20, 52, Width - 40, 180, 19, Ink, TextAlignmentOptions.Left, true);
                Button("cancel", 0, 250, 292, () => { _confirming = false; Draw(); });
                Button("confirm", 304, 250, 488, () => { Refund.Queue(); _confirming = false; Draw(); });
                Resize(290);
                return;
            }
            DrawSummary();
            float y = DrawHistory();
            Label(Loc.T("history_note"), 4, y, Width - 8, 64, 16, Muted, TextAlignmentOptions.Left, true);
            y += 70;
            if (_collected >= 0 || Refund.Queued)
            {
                if (_collected >= 0) Label(Loc.T("collected", _collected), 4, y, 268, 32, 16, Production);
                if (Refund.Queued) Label(Loc.T("queued"), 276, y, 512, 32, 16, Consumption, TextAlignmentOptions.Right);
                y += 38;
            }
            Button("collect", 0, y, 214, Collect);
            Button(GridVisuals.BlueBars ? "grid_blue" : "grid_actual", 224, y, 178,
                () => { GridVisuals.ToggleBars(); Draw(); });
            Button(Refund.Queued ? "undo" : "uninstall", 412, y, 244, StartOrCancelRefund);
            Button("close", 666, y, 126, Close);
            Resize(y + 40);
        }

        private void DrawGuide()
        {
            Label(Loc.T("help_title"), 8, 0, Width - 16, 40, 23, Production);
            float y = 44;
            if (_firstVisit)
            {
                Label(Loc.T("welcome"), 8, y, Width - 16, 54, 17, Muted, TextAlignmentOptions.Left, true);
                y += 60;
            }
            for (int i = 0; i < GuideSections.Length; i++)
            {
                if (i % 2 == 0) TabletUI.NewFlat(Body, "GuideBand", 0, y, Width, 78, Plate);
                Label(Loc.T(GuideSections[i]), 16, y, Width - 32, 78, 18, Ink, TextAlignmentOptions.Left, true);
                y += 78;
                if (GuideSections[i] == "help_wall")
                {
                    Meter.ReadSummary(out _, out int expected, out _);
                    string charged = Ledger.History.Count == 0 ? Loc.T("wall_last") + " —" : Loc.T("wall_charged", Bank.LastGen);
                    TabletUI.NewImage(Body, "LastCharge", 16, y, 14, 20, GridVisuals.ChargeBolt, Color.white);
                    Label(charged, 38, y - 3, 350, 26, 16, Positive);
                    TabletUI.NewImage(Body, "Tonight", 406, y, 14, 20, GridVisuals.UsageBolt, Color.white);
                    Label(Loc.T("usage", expected), 428, y - 3, 348, 26, 16, Consumption);
                    y += 32;
                }
            }
            y += 12;
            Button(_firstVisit ? "meter_name" : "help_back", 0, y, 504, () =>
            {
                _firstVisit = false;
                _showGuide = false;
                Draw();
            });
            Button("close", 516, y, 276, Close);
            Resize(y + 40);
        }

        private void Collect()
        {
            _collected = Bank.CollectAll();
            ServiceRow.RefreshNow();
            Draw();
        }

        private void StartOrCancelRefund()
        {
            _collected = -1;
            if (Refund.Queued) Refund.Cancel();
            else _confirming = true;
            Draw();
        }

        private void Resize(float contentHeight)
        {
            // Native machinery chrome uses 16 px padding and a 42 px title/rule.
            _builder.SetSize(Width + 32, contentHeight + 74);
            FitCanvas();
        }

        private void DrawSummary()
        {
            _displayedPool = Bank.Pool;
            _displayedCap = Bank.Cap;
            _displayedSpend = Ledger.TodaySpent;
            Meter.ReadSummary(out _pending, out _demand, out _available);
            int balance = _available - _demand;
            Color balanceColor = _demand > 0 && balance <= 0 ? Negative : Positive;
            TabletUI.NewFlat(Body, "Summary", 0, 0, Width, 104, Plate);
            Label(Loc.T("pool", _displayedPool, _displayedCap), 16, 8, 356, 34, 23, Production);
            DrawBar(16, 49, 356, _displayedPool, _displayedCap, Production);
            Label(Loc.T("pending", _pending), 16, 65, 356, 30, 17, Muted);
            Label(Loc.T("today_spent", _displayedSpend), 396, 7, 380, 29, 17, Ink, TextAlignmentOptions.Right);
            Label(Loc.T("usage", _demand), 396, 37, 380, 29, 17, Ink, TextAlignmentOptions.Right);
            Label(Loc.T("balance", Signed(balance)), 396, 67, 380, 29, 18, balanceColor, TextAlignmentOptions.Right);
        }

        private float DrawHistory()
        {
            var history = Ledger.History;
            Label(Loc.T("chart"), 4, 114, 288, 38, 21, Ink);
            Button("help_button", 302, 114, 150, () => { _showGuide = true; Draw(); });
            if (history.Count == 0)
            {
                TabletUI.NewFlat(Body, "Empty", 0, 160, Width, 108, Plate);
                Label(Loc.T("no_history"), 12, 160, Width - 24, 108, 18, Muted, TextAlignmentOptions.Center, true);
                return 274;
            }
            int pages = (history.Count + DaysPerPage - 1) / DaysPerPage;
            _page = Mathf.Clamp(_page, 0, pages - 1);
            if (pages > 1)
            {
                Button("prev", 464, 114, 116, () => TurnPage(1), _page + 1 < pages);
                Label((pages - _page) + " / " + pages, 584, 114, 88, 40, 16, Muted, TextAlignmentOptions.Center);
                Button("next", 676, 114, 116, () => TurnPage(-1), _page > 0);
            }
            int end = history.Count - _page * DaysPerPage;
            int start = Math.Max(0, end - DaysPerPage);
            int peak = 1;
            for (int i = start; i < end; i++)
                peak = Math.Max(peak, Math.Max(history[i].Generated, history[i].Spent));

            Label(Loc.T("generated"), 130, 158, 226, 30, 17, Production);
            Label(Loc.T("spent"), 382, 158, 226, 30, 17, Consumption);
            Label(Loc.T("net"), 624, 158, 152, 30, 17, Ink, TextAlignmentOptions.Right);
            float y = 192;
            for (int i = start; i < end; i++, y += RowHeight)
            {
                var record = history[i];
                if ((i - start) % 2 == 0) TabletUI.NewFlat(Body, "Band", 0, y, Width, RowHeight, Plate);
                Label(Loc.T("day", record.Day), 14, y, 108, RowHeight, 17, Ink);
                DrawQuantity(130, y, record.Generated, peak, Production);
                DrawQuantity(382, y, record.Spent, peak, Consumption);
                Label(Signed(record.Net), 624, y, 152, RowHeight, 18, SignColor(record.Net), TextAlignmentOptions.Right);
            }
            return y + 6;
        }

        private static string Signed(int value) => value.ToString("+0;-0;0");
        private static Color SignColor(int value) => value > 0 ? Positive : value < 0 ? Negative : Ink;

        private void DrawQuantity(float x, float y, int value, int peak, Color color)
        {
            DrawBar(x, y + 14, 146, value, peak, color);
            Label(value.ToString(), x + 150, y, 76, RowHeight, 18, color, TextAlignmentOptions.Right);
        }

        private void DrawBar(float x, float y, float width, int value, int peak, Color color)
        {
            TabletUI.NewFlat(Body, "Track", x, y, width, 10, Track);
            if (value <= 0 || peak <= 0) return;
            float fill = Mathf.Clamp(width * value / peak, 1f, width);
            TabletUI.NewFlat(Body, "Fill", x, y, fill, 10, color);
        }

        private void Label(string text, float x, float y, float width, float height, float size, Color color,
            TextAlignmentOptions alignment = TextAlignmentOptions.Left, bool wrap = false)
        {
            var label = _builder.AddLabel(text).Last.text;
            WildNetworkUI.SetRect(label.rectTransform, x, y, width, height);
            label.color = color;
            label.alignment = alignment;
            SizeText(label, size, wrap);
        }

        private void Button(string key, float x, float y, float width, Action action, bool enabled = true)
        {
            var control = _builder.AddButton(Loc.T(key), action).Last;
            var layout = control.root.GetComponent<HorizontalLayoutGroup>();
            if (layout != null) layout.enabled = false;
            WildNetworkUI.SetRect(control.Rect, x, y, width, 40);
            WildNetworkUI.SetRect(control.text.rectTransform, 8, 0, width - 16, 40);
            SizeText(control.text, 17, false);
            control.SetInteractable(enabled);
        }

        private static void SizeText(TextMeshProUGUI text, float size, bool wrap)
        {
            text.enableWordWrapping = wrap;
            text.fontSize = size;
            text.fontSizeMin = 12;
            text.fontSizeMax = size;
            text.enableAutoSizing = true;
            text.overflowMode = TextOverflowModes.Ellipsis;
        }
    }
}
