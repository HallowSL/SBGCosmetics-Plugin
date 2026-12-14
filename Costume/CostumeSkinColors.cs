using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SBGCosmetics.API;
using SBGCosmetics.Core;
using UnityEngine;

namespace SBGCosmetics.Costume
{
    /// <summary>
    /// Applies the golfer's skin-colour swatch (PlayerCosmeticsSwitcher.CurrentSkinColorIndex, synced by the game) to a
    /// spawned costume: per-swatch material / texture / colour swaps from the manifest, then the game's own skin tint on
    /// materials marked skinTint. Every spawned costume gets its own material instances.
    /// </summary>
    internal sealed class CostumeSkinColors
    {
        private static readonly MethodInfo ApplyTint = AccessTools.Method(typeof(PlayerCosmeticsSwitcher), "ApplyCurrentSkinColorToMaterial");
        private static readonly Dictionary<string, Material> _replacementCache = new Dictionary<string, Material>();

        private readonly PlayerCosmeticsSwitcher _sw;
        private readonly CustomCosmetic _costume;
        private readonly List<(Renderer renderer, Material[] originals)> _renderers = new List<(Renderer, Material[])>();
        private readonly Dictionary<(Material, int), Material> _variantCache = new Dictionary<(Material, int), Material>();
        private readonly List<Material> _created = new List<Material>();
        private readonly HashSet<string> _tintNames;
        private int _applied = int.MinValue;

        public CostumeSkinColors(PlayerCosmeticsSwitcher sw, CustomCosmetic costume, GameObject instance)
        {
            _sw = sw;
            _costume = costume;
            _tintNames = new HashSet<string>((costume.Manifest.Materials ?? new List<MaterialManifest>())
                .Where(m => m != null && m.SkinTint && !string.IsNullOrEmpty(m.Material)).Select(m => m.Material), StringComparer.OrdinalIgnoreCase);
            foreach (var r in instance.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                _renderers.Add((r, r.sharedMaterials));
            }
        }

        public bool HasWork => _tintNames.Count > 0 || (_costume.Manifest.Costume?.SkinColors?.Count ?? 0) > 0;

        /// <summary>Re-applies if the swatch changed (cheap to call every frame).</summary>
        public void Update(bool force = false)
        {
            int idx;
            try { idx = _sw.CurrentSkinColorIndex; } catch { return; }
            if (!force && idx == _applied) return;
            _applied = idx;

            var variant = _costume.Manifest.Costume?.SkinColors?.FirstOrDefault(v => v != null && v.Index == idx);
            foreach (var (renderer, originals) in _renderers)
            {
                if (renderer == null) continue;
                var mats = new Material[originals.Length];
                for (int i = 0; i < originals.Length; i++)
                    mats[i] = ForSwatch(originals[i], variant, idx);
                renderer.sharedMaterials = mats;
            }
        }

        private Material ForSwatch(Material original, SkinColorVariantManifest variant, int idx)
        {
            if (original == null) return null;
            string name = Clean(original.name);
            var swap = variant?.Swaps?.FirstOrDefault(s => s != null && string.Equals(s.Material, name, StringComparison.OrdinalIgnoreCase));
            bool tint = _tintNames.Contains(name);
            if (swap == null && !tint) return original;

            if (_variantCache.TryGetValue((original, idx), out var cached) && cached != null)
            {
                if (tint) Tint(cached);
                return cached;
            }

            Material baseMat = original;
            if (swap != null && !string.IsNullOrEmpty(swap.Replacement))
            {
                var rep = Replacement(swap.Replacement);
                if (rep != null) baseMat = rep;
            }
            var m = new Material(baseMat) { name = name + "_swatch" + idx };
            _created.Add(m);
            if (swap != null)
            {
                if (!string.IsNullOrEmpty(swap.Texture))
                {
                    var tex = CosmeticRegistry.Load<Texture2D>(_costume.Bundle, swap.Texture);
                    if (tex != null)
                    {
                        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
                        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                    }
                    else Plugin.Log.LogWarning($"{_costume.Id}: swatch texture '{swap.Texture}' not found.");
                }
                if (swap.Color != null && swap.Color.Length >= 3)
                {
                    var c = new Color(swap.Color[0], swap.Color[1], swap.Color[2], swap.Color.Length > 3 ? swap.Color[3] : 1f);
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                    if (!tint && m.HasProperty("_Color")) m.SetColor("_Color", c);
                }
            }
            if (tint) Tint(m);
            _variantCache[(original, idx)] = m;
            return m;
        }

        private void Tint(Material m)
        {
            if (ApplyTint == null) return;
            try { ApplyTint.Invoke(_sw, new object[] { m }); } catch (Exception e) { Plugin.Log.LogDebug("skin tint: " + e.Message); }
        }

        private Material Replacement(string path)
        {
            string key = _costume.Id + "|" + path;
            if (_replacementCache.TryGetValue(key, out var m) && m != null) return m;
            m = CosmeticRegistry.Load<Material>(_costume.Bundle, path);
            if (m == null) { Plugin.Log.LogWarning($"{_costume.Id}: swatch material '{path}' not found."); return null; }
            ShaderFixer.FixMaterials(new[] { m }, _costume.Manifest.Materials);
            _replacementCache[key] = m;
            return m;
        }

        private static string Clean(string n) => n.Replace(" (Instance)", "");

        public void Dispose()
        {
            foreach (var m in _created) if (m != null) UnityEngine.Object.Destroy(m);
            _created.Clear();
            _variantCache.Clear();
        }
    }
}
