using System;
using System.Collections.Generic;
using Il2CppTMPro;
using UnityEngine;

namespace BoneGuiOverhaul.GuiKit
{
    public static class UiTheme
    {
        // BONELAB-inspired dark obsidian & industrial cyan palette
        public static readonly Color BgRoot = new Color(0.055f, 0.070f, 0.098f, 0.96f);
        public static readonly Color BgHeader = new Color(0.082f, 0.105f, 0.145f, 0.98f);
        public static readonly Color BgSurface = new Color(0.102f, 0.130f, 0.180f, 0.96f);
        public static readonly Color BgSurfaceElevated = new Color(0.135f, 0.172f, 0.235f, 0.98f);
        public static readonly Color BgSurfaceHover = new Color(0.175f, 0.225f, 0.305f, 1.0f);
        public static readonly Color BgInput = new Color(0.065f, 0.085f, 0.120f, 1.0f);
        public static readonly Color BgCardSelected = new Color(0.110f, 0.235f, 0.335f, 1.0f);
        public static readonly Color BgOverlay = new Color(0.03f, 0.04f, 0.06f, 0.92f);

        public static readonly Color BorderSubtle = new Color(0.22f, 0.28f, 0.38f, 0.85f);
        public static readonly Color BorderAccent = new Color(0.22f, 0.74f, 0.97f, 1.0f);

        public static readonly Color AccentCyan = new Color(0.22f, 0.74f, 0.97f, 1.0f);
        public static readonly Color AccentCyanDim = new Color(0.13f, 0.44f, 0.62f, 0.95f);
        public static readonly Color AccentGreen = new Color(0.13f, 0.77f, 0.37f, 1.0f);
        public static readonly Color AccentGreenHover = new Color(0.18f, 0.86f, 0.44f, 1.0f);
        public static readonly Color AccentGold = new Color(0.98f, 0.80f, 0.08f, 1.0f);
        public static readonly Color AccentAmber = new Color(0.98f, 0.57f, 0.24f, 1.0f);
        public static readonly Color AccentRed = new Color(0.94f, 0.27f, 0.27f, 1.0f);

        public static readonly Color TextPrimary = new Color(0.95f, 0.97f, 0.99f, 1.0f);
        public static readonly Color TextSecondary = new Color(0.62f, 0.70f, 0.80f, 1.0f);
        public static readonly Color TextMuted = new Color(0.45f, 0.52f, 0.62f, 1.0f);

        public static TMP_FontAsset DefaultFont { get; private set; }

        public static Sprite RoundedRect { get; private set; }
        public static Sprite RoundedOutline { get; private set; }
        public static Sprite PillSprite { get; private set; }
        public static Sprite PillOutline { get; private set; }
        public static Sprite CircleSprite { get; private set; }

        private static readonly Dictionary<string, Sprite> _icons = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        private static bool _initialized;

        public static void EnsureInitialized(TMP_FontAsset hintFont = null)
        {
            if (hintFont != null && DefaultFont == null)
                DefaultFont = hintFont;

            if (DefaultFont == null)
                DefaultFont = FindBestFont();

            if (_initialized && RoundedRect != null)
                return;

            RoundedRect = CreateRoundedRectSprite(64, 14f, 0f);
            RoundedOutline = CreateRoundedRectSprite(64, 14f, 3.0f);
            PillSprite = CreateRoundedRectSprite(64, 28f, 0f);
            PillOutline = CreateRoundedRectSprite(64, 28f, 3.5f);
            CircleSprite = CreateCircleSprite(48);

            BuildIcons();
            _initialized = true;
        }

        public static Sprite GetIcon(string name)
        {
            EnsureInitialized();
            return _icons.TryGetValue(name, out var sp) ? sp : null;
        }

        public static Color GetPalletAccentColor(string seed)
        {
            if (string.IsNullOrEmpty(seed))
                return AccentCyanDim;

            uint hash = 2166136261u;
            for (int i = 0; i < seed.Length; i++)
            {
                hash ^= seed[i];
                hash *= 16777619u;
            }

            float hue = (hash % 360u) / 360f;
            return Color.HSVToRGB(hue, 0.48f, 0.42f);
        }

        private static TMP_FontAsset FindBestFont()
        {
            try
            {
                if (TMP_Settings.defaultFontAsset != null)
                    return TMP_Settings.defaultFontAsset;
            }
            catch { }

            try
            {
                var fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
                if (fonts != null && fonts.Length > 0)
                    return fonts[0];
            }
            catch { }

            return null;
        }

        private static Sprite CreateRoundedRectSprite(int size, float radius, float borderThickness)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            float inner = half - radius;

            for (int y = 0; y < size; y++)
            {
                float dy = Math.Abs(y - half) - inner;
                for (int x = 0; x < size; x++)
                {
                    float dx = Math.Abs(x - half) - inner;
                    float ox = Math.Max(dx, 0f);
                    float oy = Math.Max(dy, 0f);
                    float dist = (float)Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(dx, dy), 0f) - radius;

                    float alpha;
                    if (borderThickness <= 0.01f)
                    {
                        alpha = Clamp01(0.5f - dist);
                    }
                    else
                    {
                        float outer = Clamp01(0.5f - dist);
                        float innerEdge = Clamp01(0.5f - (-dist - borderThickness));
                        alpha = outer * innerEdge;
                    }

                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);

            float b = Math.Min(radius + 2f, size * 0.45f);
            var sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
            sp.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return sp;
        }

        private static Sprite CreateCircleSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            var pixels = new Color[size * size];
            float c = (size - 1) * 0.5f;
            float r = c - 1.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - c;
                    float dy = y - c;
                    float d = (float)Math.Sqrt(dx * dx + dy * dy) - r;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Clamp01(0.5f - d));
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            sp.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return sp;
        }

        private static void BuildIcons()
        {
            _icons["star_filled"] = RenderIcon(48, (u, v) => SdStar5(u, v, 0.42f, 0.19f) < 0f ? 1f : 0f, true);
            _icons["star_outline"] = RenderIcon(48, (u, v) =>
            {
                float d = SdStar5(u, v, 0.42f, 0.19f);
                return Math.Abs(d) < 0.055f ? 1f : 0f;
            }, true);
            _icons["search"] = RenderIcon(48, (u, v) =>
            {
                float ring = Math.Abs(Len(u + 0.08f, v - 0.08f) - 0.24f) - 0.055f;
                float handle = SdSegment(u, v, 0.09f, -0.09f, 0.36f, -0.36f) - 0.06f;
                return Math.Min(ring, handle);
            }, false);
            _icons["close"] = RenderIcon(48, (u, v) =>
            {
                float a = SdSegment(u, v, -0.28f, -0.28f, 0.28f, 0.28f) - 0.065f;
                float b = SdSegment(u, v, -0.28f, 0.28f, 0.28f, -0.28f) - 0.065f;
                return Math.Min(a, b);
            }, false);
            _icons["left"] = RenderIcon(48, (u, v) =>
            {
                float a = SdSegment(u, v, 0.14f, 0.30f, -0.18f, 0f) - 0.065f;
                float b = SdSegment(u, v, -0.18f, 0f, 0.14f, -0.30f) - 0.065f;
                return Math.Min(a, b);
            }, false);
            _icons["right"] = RenderIcon(48, (u, v) =>
            {
                float a = SdSegment(u, v, -0.14f, 0.30f, 0.18f, 0f) - 0.065f;
                float b = SdSegment(u, v, 0.18f, 0f, -0.14f, -0.30f) - 0.065f;
                return Math.Min(a, b);
            }, false);
            _icons["sort"] = RenderIcon(48, (u, v) =>
            {
                float l1 = SdSegment(u, v, -0.32f, 0.24f, 0.32f, 0.24f) - 0.055f;
                float l2 = SdSegment(u, v, -0.32f, 0.0f, 0.12f, 0.0f) - 0.055f;
                float l3 = SdSegment(u, v, -0.32f, -0.24f, -0.06f, -0.24f) - 0.055f;
                return Math.Min(l1, Math.Min(l2, l3));
            }, false);
            _icons["filter"] = RenderIcon(48, (u, v) =>
            {
                float top = SdSegment(u, v, -0.34f, 0.28f, 0.34f, 0.28f) - 0.05f;
                float left = SdSegment(u, v, -0.34f, 0.28f, -0.06f, -0.04f) - 0.05f;
                float right = SdSegment(u, v, 0.34f, 0.28f, 0.06f, -0.04f) - 0.05f;
                float stem = SdSegment(u, v, 0f, -0.04f, 0f, -0.34f) - 0.06f;
                return Math.Min(Math.Min(top, left), Math.Min(right, stem));
            }, false);
            _icons["clock"] = RenderIcon(48, (u, v) =>
            {
                float ring = Math.Abs(Len(u, v) - 0.34f) - 0.05f;
                float h1 = SdSegment(u, v, 0f, 0f, 0f, 0.20f) - 0.045f;
                float h2 = SdSegment(u, v, 0f, 0f, 0.16f, -0.08f) - 0.045f;
                return Math.Min(ring, Math.Min(h1, h2));
            }, false);
            _icons["gear"] = RenderIcon(48, (u, v) =>
            {
                float r = Len(u, v);
                float a = (float)Math.Atan2(v, u);
                float tooth = 0.30f + 0.065f * (float)Math.Cos(a * 8f);
                float outer = r - tooth;
                float hole = 0.13f - r;
                return Math.Max(outer, hole);
            }, false);
            _icons["pack"] = RenderIcon(48, (u, v) =>
            {
                float box = SdBox(u, v + 0.04f, 0.34f, 0.24f);
                float tab = SdBox(u + 0.14f, v - 0.22f, 0.18f, 0.08f);
                return Math.Min(box, tab);
            }, false);
            _icons["camera"] = RenderIcon(48, (u, v) =>
            {
                float body = SdBox(u, v + 0.04f, 0.36f, 0.22f);
                float top = SdBox(u, v - 0.22f, 0.14f, 0.08f);
                float lens = 0.12f - Len(u, v + 0.04f);
                return Math.Max(Math.Min(body, top), lens);
            }, false);
            _icons["bolt"] = RenderIcon(48, (u, v) =>
            {
                float a = SdSegment(u, v, 0.10f, 0.36f, -0.18f, 0.02f) - 0.07f;
                float b = SdSegment(u, v, -0.18f, 0.02f, 0.16f, 0.02f) - 0.06f;
                float c = SdSegment(u, v, 0.16f, 0.02f, -0.10f, -0.36f) - 0.07f;
                return Math.Min(a, Math.Min(b, c));
            }, false);
            _icons["lock"] = RenderIcon(48, (u, v) =>
            {
                float body = SdBox(u, v + 0.14f, 0.26f, 0.20f);
                float arc = Math.Abs(Len(u, v - 0.14f) - 0.16f) - 0.05f;
                if (v < 0.06f) arc = 1f;
                return Math.Min(body, arc);
            }, false);
        }

        private static Sprite RenderIcon(int size, Func<float, float, float> eval, bool directAlpha)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            var pixels = new Color[size * size];
            float aa = 1.6f / size;

            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size - 0.5f;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size - 0.5f;
                    float val = eval(u, v);
                    float a = directAlpha ? Clamp01(val) : Clamp01(0.5f - val / aa);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            sp.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return sp;
        }

        private static float Clamp01(float x) => x < 0f ? 0f : (x > 1f ? 1f : x);
        private static float Len(float x, float y) => (float)Math.Sqrt(x * x + y * y);

        private static float SdBox(float x, float y, float bx, float by)
        {
            float dx = Math.Abs(x) - bx;
            float dy = Math.Abs(y) - by;
            return Len(Math.Max(dx, 0f), Math.Max(dy, 0f)) + Math.Min(Math.Max(dx, dy), 0f);
        }

        private static float SdSegment(float px, float py, float ax, float ay, float bx, float by)
        {
            float pax = px - ax, pay = py - ay;
            float bax = bx - ax, bay = by - ay;
            float denom = bax * bax + bay * bay;
            float h = denom > 1e-6f ? Clamp01((pax * bax + pay * bay) / denom) : 0f;
            return Len(pax - bax * h, pay - bay * h);
        }

        private static float SdStar5(float x, float y, float rOuter, float rInner)
        {
            float a = (float)Math.Atan2(y, x) - (float)(Math.PI * 0.5);
            float sector = (float)(Math.PI * 2.0 / 5.0);
            float local = ((a % sector) + sector) % sector;
            if (local > sector * 0.5f) local = sector - local;
            float half = sector * 0.5f;
            float t = local / half;
            float edge = rOuter * (1f - t) + rInner * t;
            return Len(x, y) - edge;
        }
    }
}
