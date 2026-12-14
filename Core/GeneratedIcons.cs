using UnityEngine;

namespace SBGCosmetics.Core
{
    /// <summary>Procedural icons (no art shipped): a full-body silhouette for the Costume tab and for costumes without an icon.</summary>
    public static class GeneratedIcons
    {
        private static Sprite _costume;

        /// <summary>White full-body silhouette on transparent; UI Image colour tints it like the game's other tab icons.</summary>
        public static Sprite Costume => _costume != null ? _costume : (_costume = MakeCostume());

        private static Sprite _star, _dice;

        /// <summary>White five-point star (favorites).</summary>
        public static Sprite Star => _star != null ? _star : (_star = Make("SBG_Star", 64, InsideStar));

        /// <summary>White die with pips cut out (random picks).</summary>
        public static Sprite Dice => _dice != null ? _dice : (_dice = Make("SBG_Dice", 128, InsideDice));

        private static Sprite Make(string name, int n, System.Func<float, float, bool> inside)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int hits = 0;
                for (int sy = 0; sy < 4; sy++)
                for (int sx = 0; sx < 4; sx++)
                    if (inside((x + (sx + 0.5f) / 4f) / n, 1f - (y + (sy + 0.5f) / 4f) / n)) hits++;
                px[y * n + x] = new Color32(255, 255, 255, (byte)(hits * 255 / 16));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var sp = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            sp.name = name;
            sp.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return sp;
        }

        private static readonly Vector2[] StarPts = BuildStar();
        private static Vector2[] BuildStar()
        {
            var p = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float a = Mathf.PI / 2f + i * Mathf.PI / 5f;
                float r = i % 2 == 0 ? 0.48f : 0.2f;
                p[i] = new Vector2(0.5f + Mathf.Cos(a) * r, 0.53f - Mathf.Sin(a) * r);
            }
            return p;
        }

        private static bool InsideStar(float u, float v)
        {
            bool inside = false;
            for (int i = 0, j = StarPts.Length - 1; i < StarPts.Length; j = i++)
            {
                var a = StarPts[i]; var b = StarPts[j];
                if ((a.y > v) != (b.y > v) && u < (b.x - a.x) * (v - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        private static bool InsideDice(float u, float v)
        {
            // rounded square
            float x = Mathf.Abs(u - 0.5f), y = Mathf.Abs(v - 0.5f);
            const float half = 0.4f, round = 0.1f;
            float qx = Mathf.Max(x - (half - round), 0f), qy = Mathf.Max(y - (half - round), 0f);
            if (qx * qx + qy * qy > round * round) return false;
            // five pips cut out
            foreach (var c in new[] { new Vector2(0.5f, 0.5f), new Vector2(0.3f, 0.3f), new Vector2(0.7f, 0.7f), new Vector2(0.3f, 0.7f), new Vector2(0.7f, 0.3f) })
                if (Circle(u - c.x, v - c.y, 0.075f)) return false;
            return true;
        }

        private static Sprite MakeCostume()
        {
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "SBG_CostumeIcon", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                // supersample 4x4 for smooth edges
                int hits = 0;
                for (int sy = 0; sy < 4; sy++)
                for (int sx = 0; sx < 4; sx++)
                    if (Inside((x + (sx + 0.5f) / 4f) / n, 1f - (y + (sy + 0.5f) / 4f) / n)) hits++;
                px[y * n + x] = new Color32(255, 255, 255, (byte)(hits * 255 / 16));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var s = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            s.name = "SBG_CostumeIcon";
            s.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return s;
        }

        // u,v in 0..1, v = 0 at the top. A chunky mascot-style figure.
        private static bool Inside(float u, float v)
        {
            float x = u - 0.5f;
            if (Circle(x, v - 0.2f, 0.15f)) return true;                     // head
            if (Capsule(x, v, 0f, 0.38f, 0f, 0.62f, 0.15f)) return true;     // body
            if (Capsule(x, v, -0.17f, 0.4f, -0.27f, 0.62f, 0.055f)) return true; // left arm
            if (Capsule(x, v, 0.17f, 0.4f, 0.27f, 0.62f, 0.055f)) return true;   // right arm
            if (Capsule(x, v, -0.08f, 0.68f, -0.1f, 0.9f, 0.065f)) return true;  // left leg
            if (Capsule(x, v, 0.08f, 0.68f, 0.1f, 0.9f, 0.065f)) return true;    // right leg
            return false;
        }

        private static bool Circle(float x, float y, float r) => x * x + y * y <= r * r;

        private static bool Capsule(float x, float y, float ax, float ay, float bx, float by, float r)
        {
            float dx = bx - ax, dy = by - ay;
            float t = Mathf.Clamp01(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy));
            float cx = ax + t * dx - x, cy = ay + t * dy - y;
            return cx * cx + cy * cy <= r * r;
        }
    }
}
