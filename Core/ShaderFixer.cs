using System;
using System.Collections.Generic;
using System.Linq;
using SBGCosmetics.API;
using UnityEngine;

namespace SBGCosmetics.Core
{
    /// <summary>
    /// Bundles built in the SDK carry the SDK's shaders (a proxy "Custom/ToonShader", URP/Lit from the SDK's URP).
    /// They are swapped for the game's own shaders so custom cosmetics match the base game's look and render-feature
    /// keywords (camera fade, stealth, outlines).
    /// </summary>
    public static class ShaderFixer
    {
        public const string ToonShaderName = "Custom/ToonShader";
        public const string LitShaderName = "Universal Render Pipeline/Lit";

        private static readonly HashSet<Shader> _foreign = new HashSet<Shader>();
        private static readonly Dictionary<string, Shader> _gameShaders = new Dictionary<string, Shader>();
        private static readonly HashSet<Material> _done = new HashSet<Material>();

        // property names used by the toon shader and by URP/Lit
        private static readonly string[] MainTex = { "_MainTex", "_BaseMap", "_BaseColorMap" };
        private static readonly string[] NormalTex = { "_NormalMap", "_BumpMap" };
        /// <summary>Each custom toon material's own glow colour, by material name: variations without an Emissive colour keep it.</summary>
        internal static readonly Dictionary<string, Color> BaseEmissive = new Dictionary<string, Color>();
        /// <summary>Each custom toon material's Emission Strength, by material name: also applied to variation Emissive colours.</summary>
        internal static readonly Dictionary<string, float> EmissionStrength = new Dictionary<string, float>();

        /// <summary>The game's toon shader skips emission entirely unless its Emissive Enable toggle (and keyword) is on.</summary>
        internal static void SetEmission(Material m, bool on)
        {
            if (m.HasProperty("_EmissiveEnable")) m.SetFloat("_EmissiveEnable", on ? 1f : 0f);
            if (on) m.EnableKeyword("_EMISSIVEENABLE_ON"); else m.DisableKeyword("_EMISSIVEENABLE_ON");
        }

        internal static string BaseName(string n)
        {
            if (string.IsNullOrEmpty(n)) return "";
            while (n.EndsWith(" (Instance)")) n = n.Substring(0, n.Length - " (Instance)".Length);
            return n;
        }

        private static readonly string[] EmissiveTex = { "_EmissiveTex", "_EmissionMap" };
        private static readonly string[] BaseColor = { "_BaseColor", "_Color" };
        private static readonly string[] EmissiveColor = { "_Emissive_Color", "_EmissionColor", "_EmissiveColor" };

        public static void FixRenderers(GameObject root, List<MaterialManifest> rows)
        {
            if (root == null) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer && !Plugin.CfgFixParticleShaders.Value) continue;
                FixMaterials(r.sharedMaterials, rows);
            }
        }

        public static void FixMaterials(Material[] mats, List<MaterialManifest> rows)
        {
            if (mats == null) return;
            foreach (var m in mats) if (m != null && m.shader != null && !_done.Contains(m)) _foreign.Add(m.shader); // remember the bundle's own shaders first
            foreach (var m in mats)
            {
                if (m == null || _done.Contains(m)) continue;
                var row = rows?.FirstOrDefault(x => x != null && string.Equals(x.Material, m.name.Replace(" (Instance)", ""), StringComparison.OrdinalIgnoreCase));
                try { if (Fix(m, row)) _done.Add(m); }
                catch (Exception e) { Plugin.Log.LogWarning($"Material {m.name}: {e.Message}"); }
            }
        }

        /// <returns>true when the material is final (no need to retry later)</returns>
        private static bool Fix(Material m, MaterialManifest row)
        {
            string mode = row?.Shader;
            string current = m.shader != null ? m.shader.name : "";
            if (string.IsNullOrWhiteSpace(mode))
            {
                // no row: toon for the usual authoring shaders, otherwise rebind same-named game shaders
                if (current == ToonShaderName || current == LitShaderName || current == "Standard" || current.StartsWith("Universal Render Pipeline/Simple Lit"))
                    mode = "Toon";
                else mode = current;
            }

            switch (mode.Trim().ToLowerInvariant())
            {
                case "keep":
                    return true;
                case "toon":
                    if (GameRigCache.ToonTemplate == null) return false; // retried once a player rig was seen
                    ToToon(m, row != null && row.SkinTint, row?.AlphaCutout, row?.AlphaCutoff ?? 0.5f, row?.EmissionStrength ?? 1f);
                    return true;
                case "lit":
                    return Rebind(m, LitShaderName);
                default:
                    return Rebind(m, mode.Trim());
            }
        }

        private static bool Rebind(Material m, string shaderName)
        {
            var s = GameShader(shaderName);
            if (s == null) return false;
            int queue = m.renderQueue;
            m.shader = s;
            m.renderQueue = queue;
            return true;
        }

        /// <summary>Copies the game's toon settings, then puts the cosmetic's own textures and colours back.</summary>
        private static void ToToon(Material m, bool skinTint, bool? cutoutOverride = null, float cutoffOverride = 0.5f, float emissionStrength = 1f)
        {
            var main = FirstTex(m, MainTex);
            var normal = FirstTex(m, NormalTex);
            var emissive = FirstTex(m, EmissiveTex);
            var tintMask = m.HasProperty("_TintMask") ? m.GetTexture("_TintMask") : null;
            var color = FirstColor(m, BaseColor, Color.white);
            var emissiveColor = FirstColor(m, EmissiveColor, Color.black);
            var mainScale = HasAny(m, MainTex, out var mainProp) ? m.GetTextureScale(mainProp) : Vector2.one;
            var mainOffset = mainProp != null ? m.GetTextureOffset(mainProp) : Vector2.zero;
            bool hadShade = m.HasProperty("_1st_ShadeColor") && m.shader != null && m.shader.name == ToonShaderName;
            var shade1 = hadShade ? m.GetColor("_1st_ShadeColor") : default;
            var shade2 = hadShade && m.HasProperty("_2nd_ShadeColor") ? m.GetColor("_2nd_ShadeColor") : default;
            bool cutout = m.IsKeywordEnabled("_ALPHATEST_ON") || (m.HasProperty("_AlphaClip") && m.GetFloat("_AlphaClip") > 0.5f);
            float cutoff = m.HasProperty("_Cutoff") ? m.GetFloat("_Cutoff") : 0.5f;
            if (!cutout && m.HasProperty("_AlphaCutoffEnable") && m.GetFloat("_AlphaCutoffEnable") > 0.5f) cutout = true; // already a cut-out toon material
            if (cutoutOverride.HasValue) { cutout = cutoutOverride.Value; if (cutout) cutoff = cutoffOverride; }

            var template = skinTint && GameRigCache.SkinTemplate != null ? GameRigCache.SkinTemplate : GameRigCache.ToonTemplate;
            m.shader = template.shader;
            m.CopyPropertiesFromMaterial(template);
            m.shaderKeywords = template.shaderKeywords;
            m.renderQueue = template.renderQueue;

            Set(m, "_MainTex", main != null ? main : Texture2D.whiteTexture);
            m.SetTextureScale("_MainTex", mainScale);
            m.SetTextureOffset("_MainTex", mainOffset);
            if (normal != null) Set(m, "_NormalMap", normal);
            else if (m.HasProperty("_NormalMap")) m.SetTexture("_NormalMap", null);
            // no map: white, so an Emissive colour (material or variation) glows evenly
            Set(m, "_EmissiveTex", emissive != null ? emissive : Texture2D.whiteTexture);
            if (m.HasProperty("_EmissiveAdditionTex")) m.SetTexture("_EmissiveAdditionTex", Texture2D.blackTexture);
            SetColor(m, "_BaseColor", color);
            SetColor(m, "_Color", color);
            // The game's toon shader glows with _EmissiveColor (that's what its own variation code sets); _Emissive_Color is
            // an unused leftover. A map without a colour glows as painted.
            if (emissive != null && emissiveColor.maxColorComponent < 0.01f) emissiveColor = Color.white;
            float strength = Mathf.Max(0f, emissionStrength);
            emissiveColor = new Color(emissiveColor.r * strength, emissiveColor.g * strength, emissiveColor.b * strength, 1f);
            EmissionStrength[BaseName(m.name)] = strength;
            SetColor(m, "_EmissiveColor", emissiveColor);
            SetColor(m, "_Emissive_Color", emissiveColor);
            BaseEmissive[BaseName(m.name)] = emissiveColor;
            SetEmission(m, emissiveColor.maxColorComponent >= 0.01f);
            if (hadShade) { SetColor(m, "_1st_ShadeColor", shade1); SetColor(m, "_2nd_ShadeColor", shade2); }

            if (skinTint)
            {
                Set(m, "_TintMask", tintMask != null ? tintMask : Texture2D.whiteTexture);
                m.EnableKeyword("_TINTMASKENABLE_ON");
            }
            else
            {
                Set(m, "_TintMask", Texture2D.blackTexture);
                m.DisableKeyword("_TINTMASKENABLE_ON");
            }
            // the game's own cut-out toon materials (e.g. M_GolfBall_Snow) use _ALPHACUTOFFENABLE_ON + _AlphaCutoff
            if (cutout)
            {
                if (m.HasProperty("_AlphaCutoffEnable")) m.SetFloat("_AlphaCutoffEnable", 1f);
                if (m.HasProperty("_AlphaCutoff")) m.SetFloat("_AlphaCutoff", cutoff);
                if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", cutoff);
                m.EnableKeyword("_ALPHACUTOFFENABLE_ON");
                m.renderQueue = 2450; // AlphaTest
            }
            else
            {
                if (m.HasProperty("_AlphaCutoffEnable")) m.SetFloat("_AlphaCutoffEnable", 0f);
                m.DisableKeyword("_ALPHACUTOFFENABLE_ON");
            }
        }

        private static Shader GameShader(string name)
        {
            if (_gameShaders.TryGetValue(name, out var s) && s != null) return s;
            if (GameRigCache.ToonTemplate != null && GameRigCache.ToonTemplate.shader.name == name) s = GameRigCache.ToonTemplate.shader;
            if (s == null)
            {
                var found = Shader.Find(name);
                if (found != null && !_foreign.Contains(found)) s = found;
            }
            if (s == null)
                s = Resources.FindObjectsOfTypeAll<Shader>().FirstOrDefault(x => x != null && x.name == name && !_foreign.Contains(x) && x.isSupported);
            if (s != null) _gameShaders[name] = s;
            return s;
        }

        private static Texture FirstTex(Material m, string[] names)
        {
            foreach (var n in names) if (m.HasProperty(n)) { var t = m.GetTexture(n); if (t != null) return t; }
            return null;
        }

        private static bool HasAny(Material m, string[] names, out string prop)
        {
            foreach (var n in names) if (m.HasProperty(n) && m.GetTexture(n) != null) { prop = n; return true; }
            prop = null;
            return false;
        }

        private static Color FirstColor(Material m, string[] names, Color def)
        {
            foreach (var n in names) if (m.HasProperty(n)) return m.GetColor(n);
            return def;
        }

        private static void Set(Material m, string prop, Texture t) { if (m.HasProperty(prop)) m.SetTexture(prop, t); }
        private static void SetColor(Material m, string prop, Color c) { if (m.HasProperty(prop)) m.SetColor(prop, c); }
    }
}
