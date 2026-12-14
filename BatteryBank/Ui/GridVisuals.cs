using System;
using System.Collections.Generic;
using PSBatteryBank.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PSBatteryBank.Ui
{
    /// <summary>只替换正常图和拖拽图的当前显示帧，物品贴图路径、形状和实际电量仍由游戏管理。</summary>
    internal static class GridVisuals
    {
        private static readonly Dictionary<GameItemElement, (Sprite Original, Sprite Display)> Active =
            new Dictionary<GameItemElement, (Sprite, Sprite)>();
        private static readonly Dictionary<(Sprite Source, bool Empty), Sprite> Frames =
            new Dictionary<(Sprite, bool), Sprite>();
        private static readonly Dictionary<GameItemElement, (TreeNodeRender Normal, TreeNodeRender Drag)> ReactorMarks =
            new Dictionary<GameItemElement, (TreeNodeRender, TreeNodeRender)>();

        // 闪电在电量格的右侧。深色描边也能在收工平板的浅色纸面上看清。
        private static readonly string[] Bolt =
        {
            "....##.",
            "...#+#.",
            "..#++#.",
            ".#++###",
            "#+++++#",
            "###++#.",
            "..#+#..",
            ".#+#...",
            ".##....",
            ".#....."
        };
        private static readonly Color Sky = new Color32(83, 206, 255, 255);
        private static readonly Color Outline = new Color32(22, 51, 82, 255);
        private static Sprite _lightning, _chargeBolt, _usageBolt;
        private static bool _warned;
        public static bool BlueBars { get; private set; } = true;

        public static void LoadPreference()
        {
            BlueBars = ModHelper.GetModDataBool(Bank.ModId, "blueBars", true);
        }

        public static void ToggleBars()
        {
            if (!Bank.Loaded) return;
            BlueBars = !BlueBars;
            ModHelper.SetModDataBool(Bank.ModId, "blueBars", BlueBars);
            RefreshAll();
        }

        internal static Sprite Lightning => BoltSprite(ref _lightning, Sky, Outline);
        internal static Sprite ChargeBolt => BoltSprite(ref _chargeBolt,
            new Color32(131, 245, 132, 255), new Color32(21, 110, 57, 255));
        internal static Sprite UsageBolt => BoltSprite(ref _usageBolt,
            new Color32(255, 185, 60, 255), new Color32(175, 70, 14, 255));

        private static Sprite BoltSprite(ref Sprite sprite, Color fill, Color edge)
        {
            if (sprite != null) return sprite;
            int width = Bolt[0].Length;
            var pixels = new Color[width * Bolt.Length];
            DrawBolt(pixels, width, 0, 0, fill, edge);
            sprite = CreateSprite(pixels, width, Bolt.Length, 100f);
            return sprite;
        }

        public static void Reset()
        {
            RestoreAll();
            ServiceRow.Reset();
            foreach (var frame in Frames.Values) Release(frame);
            Frames.Clear();
            Release(_lightning);
            Release(_chargeBolt);
            Release(_usageBolt);
            _lightning = _chargeBolt = _usageBolt = null;
            _warned = false;
        }

        public static void RefreshAll()
        {
            if (!Bank.Loaded)
            {
                RestoreAll();
                ServiceRow.Reset();
                return;
            }
            foreach (var item in Bank.AllItems())
            {
                if (item is GameItemElement view) Refresh(view);
            }
        }

        public static void Forget(GameItemElement view)
        {
            Active.Remove(view);
            // 游戏会随物品一并销毁正常和拖拽节点。
            ReactorMarks.Remove(view);
        }

        public static void Refresh(GameItemElement view)
        {
            if (!Bank.Loaded || view.IsDestroyed()) return;
            string fullName;
            switch (view.identifier)
            {
                case ReactorHelper.REACTOR_ID:
                    RefreshReactor(view);
                    return;
                case "energy_credit": fullName = "battery100"; break;
                case "energy_credit_ext": fullName = "battery_ext100"; break;
                case "energy_credit_breeder": fullName = "sbattery100"; break;
                case "energy_credit_dis": fullName = "battery_dis100"; break;
                default: return;
            }

            try
            {
                if (view.background == null || view.background.image == null) return;
                var shown = view.background.image.sprite;
                bool active = Active.TryGetValue(view, out var previous);
                var original = active && shown == previous.Display ? previous.Original : shown;
                if (view.parentInventory == null || view.isDebugMenu || view.useSpriteFromMod ||
                    !Bank.IsOwnedPower(view) || Bank.IsHypertech(view) || Bank.IsDirect(view))
                {
                    if (active && shown == previous.Display) view.ApplyAnimationFrame(original);
                    Active.Remove(view);
                    return;
                }

                bool empty = BlueBars && Bank.EnergyOf(view) <= 0;
                var source = empty ? RenderHandler.TryLoadFromAtlas(view.spriteAtlasPath, fullName) : original;
                if (source == null || source.rect.width != 16 || source.rect.height != 32) return;
                var key = (source, empty);
                if (!Frames.TryGetValue(key, out var frame))
                {
                    frame = BuildFrame(source, empty);
                    Frames.Add(key, frame);
                }
                if (shown == frame) return;
                Active[view] = (original, frame);
                view.ApplyAnimationFrame(frame);
            }
            catch (Exception ex)
            {
                // 美化失败不能打断物品加载、交易或夜间结算。
                if (_warned) return;
                _warned = true;
                Shell.ModEntry.Log("Grid sprite: " + ex.Message);
            }
        }

        private static void RefreshReactor(GameItemElement view)
        {
            ReactorMarks.TryGetValue(view, out var marks);
            try
            {
                if (view.parentInventory != null && !view.isDebugMenu && ReactorGrid.Connected(view))
                {
                    PlaceMark(ref marks.Normal, view.inner, view.background);
                    PlaceMark(ref marks.Drag, view.fakeInner, view.fakeBackground);
                    ReactorMarks[view] = marks;
                    return;
                }
            }
            catch (Exception ex)
            {
                if (!_warned)
                {
                    _warned = true;
                    Shell.ModEntry.Log("Reactor marker: " + ex.Message);
                }
            }
            RemoveMark(marks.Normal);
            RemoveMark(marks.Drag);
            ReactorMarks.Remove(view);
        }

        // inner 和 fakeInner 由原版负责旋转、翻转、拖拽显隐和透明度。只加标志，不修改反应堆原图。
        private static void PlaceMark(ref TreeNodeRender mark, TreeNodeRender parent, TreeNodeRender background)
        {
            if (mark == null)
            {
                mark = TreeNodeRender.Instantiate();
                mark.SetParent(parent);
                mark.gameObject.name = "PSBB_ReactorGrid";
                mark.image.raycastTarget = false;
                mark.image.sprite = Lightning;
                mark.image.SetNativeSize();
                mark.rectTransform.pivot = new Vector2(0f, 1f);
            }
            var rect = background.rectTransform.rect;
            // 按底图本地坐标靠右居中，换图时沿用当前尺寸和图像偏移。
            var offset = new Vector3(rect.xMax - Bolt[0].Length - 5f, rect.center.y + Bolt.Length / 2f);
            mark.rectTransform.localPosition = background.rectTransform.localPosition - parent.rectTransform.localPosition + offset;
            mark.image.color = background.image.color;
            mark.image.enabled = background.image.enabled;
        }

        private static void RemoveMark(TreeNodeRender mark)
        {
            if (mark == null) return;
            mark.gameObject.SetActive(false);
            Object.Destroy(mark.gameObject);
        }

        private static Sprite BuildFrame(Sprite source, bool empty)
        {
            var rect = source.rect;
            int width = (int)rect.width;
            int height = (int)rect.height;
            var pixels = source.texture.GetPixels((int)rect.x, (int)rect.y, width, height);
            if (empty)
            {
                // 四种原版 16×32 电池共用相同的五个绿色箭头。只替换指示灯，保留外壳。
                for (int y = 6; y <= 20; y++)
                {
                    for (int x = 4; x <= 8; x++)
                    {
                        int index = y * width + x;
                        Color pixel = pixels[index];
                        if (pixel.g > pixel.r + 0.1f && pixel.g > pixel.b + 0.1f)
                            pixels[index] = Sky;
                    }
                }
            }
            DrawBolt(pixels, width, width - Bolt[0].Length, (height - Bolt.Length) / 2, Sky, Outline);
            return CreateSprite(pixels, width, height, source.pixelsPerUnit);
        }

        private static void DrawBolt(Color[] pixels, int width, int left, int bottom, Color fill, Color edge)
        {
            for (int row = 0; row < Bolt.Length; row++)
            {
                int offset = (bottom + Bolt.Length - 1 - row) * width + left;
                for (int x = 0; x < Bolt[row].Length; x++)
                {
                    char mark = Bolt[row][x];
                    if (mark != '.') pixels[offset + x] = mark == '#' ? edge : fill;
                }
            }
        }

        private static Sprite CreateSprite(Color[] pixels, int width, int height, float pixelsPerUnit)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels(pixels);
            // 原版背包的 alpha 命中测试需要可读纹理。
            texture.Apply(false, false);
            return Sprite.Create(texture, new Rect(0, 0, width, height),
                new Vector2(0.5f, 0.5f), pixelsPerUnit, 0, SpriteMeshType.FullRect);
        }

        private static void RestoreAll()
        {
            foreach (var marks in ReactorMarks.Values)
            {
                RemoveMark(marks.Normal);
                RemoveMark(marks.Drag);
            }
            ReactorMarks.Clear();
            foreach (var entry in Active)
            {
                var view = entry.Key;
                if (!view.IsDestroyed() && view.background != null && view.background.image != null &&
                    view.background.image.sprite == entry.Value.Display)
                    view.ApplyAnimationFrame(entry.Value.Original);
            }
            Active.Clear();
        }

        private static void Release(Sprite sprite)
        {
            if (sprite == null) return;
            Object.Destroy(sprite.texture);
            Object.Destroy(sprite);
        }
    }
}
