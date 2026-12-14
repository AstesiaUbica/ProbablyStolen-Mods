using System;
using PSBatteryBank.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PSBatteryBank.Ui
{
    // 与日历、信用点共用店铺画布。独立子画布只命中本屏，不让其它装饰文字拦截鼠标。
    internal sealed class WallMeter : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        private const float Width = 120f;
        private const float Height = 144f;
        private const float GaugeWidth = 92f;
        private const float ValueWidth = 34f;
        private const float ValueSize = 17f;
        private static readonly Color Ink = new Color32(72, 72, 65, 255);
        private static readonly Color StoredInk = new Color32(18, 73, 125, 255);
        private static readonly Color ReserveBlue = new Color32(25, 90, 155, 255);
        private static WallMeter current;

        private RectTransform canvasRoot;
        private RectTransform panel;
        private Sprite faceSprite;
        private Image face, indicator, usageFill;
        private UnityEngine.UI.Outline highlight;
        private TextMeshProUGUI heading, reading, chargeValue, usageValue;
        private float updateAfter;
        private int pool = -1, cap, demand = -1, charged, historyCount = -1;
        private bool low, hovering;

        public static void Ensure()
        {
            var store = StoreUIManager.Instance;
            if (!Bank.IsCurrent || store == null || store.worldInteractCanvas == null) return;
            var root = store.worldInteractCanvas.transform as RectTransform;
            if (root == null) return;
            try
            {
                if (current == null || current.canvasRoot != root)
                {
                    Remove();
                    var host = new GameObject("PSBB_WallMeter", typeof(RectTransform));
                    host.transform.SetParent(root, false);
                    current = host.AddComponent<WallMeter>();
                    current.Build(root);
                }
                current.Localize();
                current.updateAfter = 0;
            }
            catch (Exception ex)
            {
                Remove();
                Shell.ModEntry.Log("墙面电表创建失败 " + ex);
            }
        }

        public static void Remove()
        {
            if (current == null) return;
            current.gameObject.SetActive(false);
            Destroy(current.gameObject);
            current = null;
        }

        private void Build(RectTransform root)
        {
            canvasRoot = root;
            panel = (RectTransform)transform;
            // 1920 × 1080 店铺画面，左下检修盖板中心 (257, 815)。由游戏处理黑边。
            panel.anchorMin = panel.anchorMax = new Vector2(257f / 1920f, 1f - 815f / 1080f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.sizeDelta = new Vector2(Width, Height);
            panel.anchoredPosition = Vector2.zero;
            gameObject.AddComponent<Canvas>();
            gameObject.AddComponent<GraphicRaycaster>();
            faceSprite = CreateFace();
            face = TabletUI.NewImage(panel, "Monitor", 0, 0, Width, Height, faceSprite, Color.white, true);
            highlight = face.gameObject.AddComponent<UnityEngine.UI.Outline>();
            highlight.effectColor = new Color32(225, 209, 156, 255);
            highlight.effectDistance = new Vector2(2f, -2f);
            highlight.enabled = false;
            var body = face.rectTransform;
            TabletUI.NewImage(body, "Grid", 14, 16, 10, 14, GridVisuals.Lightning, Color.white);
            heading = Label(body, "Unit", 26, 12, 80, 21, 14, TextAlignmentOptions.Center);
            reading = Label(body, "Energy", 12, 30, 96, 40, 32, TextAlignmentOptions.Center);
            reading.richText = true;
            reading.color = StoredInk;
            TabletUI.NewFlat(body, "Reserve", 14, 73, GaugeWidth, 8, ReserveBlue);
            usageFill = TabletUI.NewFlat(body, "Usage", 14 + GaugeWidth, 73, 0, 8, new Color32(212, 96, 20, 255));
            // 固定右端，橙色用量从右向左覆盖蓝色余量。
            usageFill.rectTransform.pivot = new Vector2(1f, 1f);
            for (int i = 1; i < 4; i++)
                TabletUI.NewFlat(body, "Tick", 14 + i * GaugeWidth / 4, 73, 1, 8, new Color32(246, 225, 176, 108));

            TabletUI.NewImage(body, "LastCharge", 12, 91, 12, 18, GridVisuals.ChargeBolt, Color.white);
            chargeValue = Label(body, "Charged", 25, 86, ValueWidth, 28, ValueSize, TextAlignmentOptions.Center);
            chargeValue.color = new Color32(23, 99, 51, 255);
            TabletUI.NewImage(body, "Tonight", 62, 91, 12, 18, GridVisuals.UsageBolt, Color.white);
            usageValue = Label(body, "Demand", 75, 86, ValueWidth, 28, ValueSize, TextAlignmentOptions.Center);
            usageValue.color = new Color32(157, 65, 11, 255);
            indicator = TabletUI.NewFlat(body, "Power", 91, 129, 12, 4, Color.cyan);
        }

        private static TextMeshProUGUI Label(Transform parent, string name, float x, float y,
            float width, float height, float size, TextAlignmentOptions alignment)
        {
            var label = TabletUI.NewRect(parent, name, x, y, width, height).gameObject.AddComponent<TextMeshProUGUI>();
            label.raycastTarget = false;
            label.enableWordWrapping = false;
            label.enableAutoSizing = true;
            label.fontSize = label.fontSizeMax = size;
            label.fontSizeMin = 8f;
            label.alignment = alignment;
            label.color = Ink;
            label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }

        private void Localize()
        {
            var font = CustomUIMachineryStyle.Font();
            if (font == null) font = StoreUIManager.Instance.storeCalendar?.dayTMP?.font;
            if (font != null)
                foreach (var label in face.GetComponentsInChildren<TextMeshProUGUI>(true)) label.font = font;
            heading.text = Loc.T("wall_summary") + "  kJ";
            pool = -1;
        }

        private static bool InShop()
        {
            var scene = EmporiumEntry.Instance;
            return Bank.Loaded && !Ledger.InNight && scene != null && scene.storeInteractables != null
                && scene.storeInteractables.activeInHierarchy;
        }

        private void Update()
        {
            bool visible = InShop();
            if (face.gameObject.activeSelf != visible)
            {
                face.gameObject.SetActive(visible);
                if (!visible) StopHover();
                updateAfter = 0;
            }
            if (!visible) return;
            float scale = Mathf.Min(canvasRoot.rect.width / 1920f, canvasRoot.rect.height / 1080f);
            if (scale > 0 && !Mathf.Approximately(panel.localScale.x, scale))
                panel.localScale = new Vector3(scale, scale, 1f);
            if (Time.unscaledTime < updateAfter && Bank.Pool == pool && Bank.Cap == cap) return;
            updateAfter = Time.unscaledTime + 1f;
            Meter.ReadSummary(out _, out int expected, out int available);
            bool warn = expected > 0 && available <= expected;
            if (pool == Bank.Pool && cap == Bank.Cap && demand == expected && low == warn
                && charged == Bank.LastGen && historyCount == Ledger.History.Count) return;

            pool = Bank.Pool;
            cap = Bank.Cap;
            demand = expected;
            low = warn;
            charged = Bank.LastGen;
            historyCount = Ledger.History.Count;
            reading.text = $"<b>{pool}</b><size=46%><color=#65634F>/{cap}</color></size>";
            UpdateValues();
            // 分母是已经入网的储电。待收电量只参与原有的过夜预警。
            float fraction = demand <= 0 ? 0f : demand >= pool ? 1f : (float)demand / pool;
            usageFill.rectTransform.sizeDelta = new Vector2(GaugeWidth * fraction, 8f);
            indicator.color = low ? new Color32(255, 106, 81, 255) : new Color32(103, 234, 214, 255);
            if (hovering) ShowDetails();
        }

        private void UpdateValues()
        {
            // 两个符号的字宽不同，按较宽的一侧统一字号，给闪电留出间隔。
            chargeValue.text = historyCount == 0 ? "—" : "+" + charged;
            usageValue.text = demand > 0 ? "-" + demand : "0";
            chargeValue.fontSizeMax = usageValue.fontSizeMax = ValueSize;
            float widest = Mathf.Max(chargeValue.preferredWidth, usageValue.preferredWidth);
            if (widest > ValueWidth - 1f)
            {
                float size = ValueSize * (ValueWidth - 1f) / widest;
                chargeValue.fontSizeMax = usageValue.fontSizeMax = Mathf.Max(chargeValue.fontSizeMin, size);
            }
        }

        private static bool CanUse() => InShop() && !Interactable.isPaused && !PlayerStore.Instance.cinematicMode;

        public void OnPointerClick(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left || data.dragging || !CanUse()) return;
            data.Use();
            StopHover();
            try { MeterPanel.Open(dashboard: true); }
            catch (Exception ex) { Shell.ModEntry.Log("仪表盘打开失败 " + ex); }
        }

        public void OnPointerEnter(PointerEventData data)
        {
            if (!CanUse()) return;
            hovering = true;
            highlight.enabled = true;
            ShowDetails();
        }

        private void ShowDetails()
        {
            if (TooltipManager._instance == null) return;
            Meter.ReadSummary(out int pending, out int expected, out int available);
            string text = Loc.T("pool", Bank.Pool, Bank.Cap);
            if (pending > 0) text += "\n" + Loc.T("pending", pending);
            text += "\n" + Loc.T("wall_ratio", expected, Bank.Pool) + "\n" + Loc.T("balance", available - expected);
            if (Ledger.History.Count > 0)
                text += "\n" + Loc.T("last", Bank.LastGen, Bank.NightSpent, Bank.NightNet.ToString("+0;-0;0"));
            TooltipManager._instance.SetAndShowTooltip(text + "\n" + Loc.T("wall_open"), this);
        }

        private void StopHover()
        {
            if (!hovering) return;
            hovering = false;
            if (highlight != null) highlight.enabled = false;
            if (TooltipManager._instance != null) TooltipManager._instance.HideTooltip(this);
        }

        public void OnPointerExit(PointerEventData data) => StopHover();
        private void OnDisable() => StopHover();

        private void OnDestroy()
        {
            if (faceSprite == null) return;
            Destroy(faceSprite.texture);
            Destroy(faceSprite);
        }

        private static Sprite CreateFace()
        {
            // 以与店内背景相同的 2 倍像素密度绘制金属外壳和琥珀色扫描线。
            const int w = 60, h = 72;
            var pixels = new Color32[w * h];
            void RectFill(int x, int y, int width, int height, int rgb)
            {
                var color = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
                for (int row = y; row < y + height; row++)
                    for (int col = x; col < x + width; col++)
                        pixels[(h - row - 1) * w + col] = color;
            }
            RectFill(2, 0, 56, 72, 0x392e3d);
            RectFill(0, 2, 60, 68, 0x392e3d);
            RectFill(2, 1, 55, 68, 0x948b7d);
            RectFill(1, 3, 58, 65, 0x645b5c);
            RectFill(3, 2, 54, 67, 0x82796f);
            RectFill(3, 4, 54, 56, 0x493e47);
            RectFill(5, 5, 50, 54, 0xb67051);
            RectFill(5, 6, 50, 51, 0xe2cf96);
            RectFill(6, 5, 48, 53, 0xe2cf96);
            for (int y = 8; y < 57; y += 4) RectFill(5, y, 50, 1, 0xd4bf8c);
            RectFill(6, 36, 48, 5, 0x99835e);
            RectFill(3, 60, 54, 1, 0xb2a28a);
            for (int i = 0; i < 6; i++) RectFill(6 + i * 4, 63, 2, 4, 0x51434a);
            RectFill(43, 63, 11, 5, 0x3e3743);
            RectFill(34, 65, 5, 1, 0xb25a50);
            RectFill(2, 69, 55, 1, 0x51444d);
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, w, h), Vector2.one * 0.5f, 100, 0, SpriteMeshType.FullRect);
        }
    }
}
