using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SBGCosmetics.Core;
using UnityEngine;

namespace SBGCosmetics.Patches
{
    /// <summary>Marks model instances built from custom cosmetics (added to the template, so every spawn has it).</summary>
    public class SBGCustomModel : MonoBehaviour
    {
        public string CosmeticId;
        /// <summary>Per-instance copies of materials touched by extra variation swaps (never edit the shared template).</summary>
        [System.NonSerialized] public Dictionary<string, Material> Copies;

        private void OnDestroy()
        {
            if (Copies == null) return;
            foreach (var m in Copies.Values) if (m != null) Destroy(m);
            Copies = null;
        }
    }

    /// <summary>
    /// The game applies a variation (texture/tint/emissive) only to <c>GetComponentInChildren&lt;MeshRenderer&gt;()</c>,
    /// and only to slot <c>materialIndex</c> of it. Imported models often split into several meshes or slots that share one
    /// material (body + eyes, two body submeshes), so on custom models the changed material is copied to every renderer
    /// slot that uses the same source material.
    /// </summary>
    [HarmonyPatch]
    public static class VariationSpreadPatch
    {
        private static readonly FieldInfo ModelOverrideField =
            typeof(PlayerCosmeticsObjectSwitcher).GetField("modelOverride", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static PropertyInfo _assetProp;
        private static readonly List<Material> Mats = new List<Material>();

        static MethodBase TargetMethod() =>
            AccessTools.GetDeclaredMethods(typeof(PlayerCosmeticsObjectSwitcher))
                .FirstOrDefault(m => m.Name.Contains("ApplyVariation"));

        static bool Prepare() => TargetMethod() != null && ModelOverrideField != null;

        static void Postfix(PlayerCosmeticsObjectSwitcher __instance, Material __0, object[] __args)
        {
            try
            {
                if (__0 == null) return;
                var loaded = ModelOverrideField?.GetValue(__instance);
                if (loaded == null) return;
                if (_assetProp == null) _assetProp = loaded.GetType().GetProperty("asset", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var go = _assetProp?.GetValue(loaded) as GameObject;
                var marker = go != null ? go.GetComponent<SBGCustomModel>() : null;
                if (marker == null) return;

                // the game just set _EmissiveColor to the variation's Emissive (black when none): keep the material's own glow then
                var variation = VariationOf(__args);
                if (variation != null && __0.HasProperty("_EmissiveColor"))
                {
                    string mat = BaseName(__0.name);
                    if (variation.emissiveColor.maxColorComponent < 0.01f)
                    {
                        bool glows = ShaderFixer.BaseEmissive.TryGetValue(mat, out var glow) && glow.maxColorComponent >= 0.01f;
                        if (glows) __0.SetColor("_EmissiveColor", glow);
                        ShaderFixer.SetEmission(__0, glows);
                    }
                    else
                    {
                        if (ShaderFixer.EmissionStrength.TryGetValue(mat, out var k) && !Mathf.Approximately(k, 1f))
                        {
                            var e = variation.emissiveColor;
                            __0.SetColor("_EmissiveColor", new Color(e.r * k, e.g * k, e.b * k, 1f));
                        }
                        ShaderFixer.SetEmission(__0, true);
                    }
                }

                string source = BaseName(__0.name);
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    if (r is ParticleSystemRenderer) continue;
                    var shared = r.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < shared.Length; i++)
                    {
                        var m = shared[i];
                        if (m == null || m == __0 || BaseName(m.name) != source) continue;
                        shared[i] = __0;
                        changed = true;
                    }
                    if (changed) r.sharedMaterials = shared;
                }

                ApplyExtras(go, marker, __args);
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("Variation spread failed: " + e.Message); }
        }

        /// <summary>The variation's "Other Materials" texture swaps.</summary>
        private static void ApplyExtras(GameObject go, SBGCustomModel marker, object[] args)
        {
            if (string.IsNullOrEmpty(marker.CosmeticId) || !CosmeticRegistry.ById.TryGetValue(marker.CosmeticId, out var c)) return;
            if (c.VariationExtras.Count == 0 || c.VariationExtras.All(l => l.Count == 0)) return;

            var variation = VariationOf(args);
            int index = variation != null && c.Metadata?.variations != null ? System.Array.IndexOf(c.Metadata.variations, variation) : -1;
            if (index < 0 || index >= c.VariationExtras.Count) return;
            var extras = c.VariationExtras[index];
            if (extras.Count == 0) return;

            if (marker.Copies == null) marker.Copies = new Dictionary<string, Material>();
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                var shared = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    var m = shared[i];
                    if (m == null) continue;
                    string name = BaseName(m.name);
                    foreach (var kv in extras)
                    {
                        if (kv.Key != name) continue;
                        if (!marker.Copies.TryGetValue(name, out var copy))
                        {
                            copy = new Material(m) { name = name + " (Instance)" };
                            marker.Copies[name] = copy;
                        }
                        if (copy.HasProperty("_MainTex")) copy.SetTexture("_MainTex", kv.Value);
                        if (copy.HasProperty("_BaseMap")) copy.SetTexture("_BaseMap", kv.Value);
                        if (shared[i] != copy) { shared[i] = copy; changed = true; }
                    }
                }
                if (changed) r.sharedMaterials = shared;
            }
        }

        private static FieldInfo _variationField;

        /// <summary>The variation from the local function's closure struct (second argument).</summary>
        private static PlayerCosmeticsMetadata.Variation VariationOf(object[] args)
        {
            if (args == null || args.Length < 2 || args[1] == null) return null;
            var t = args[1].GetType();
            if (_variationField == null || _variationField.DeclaringType != t)
                _variationField = t.GetField("variation", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return _variationField?.GetValue(args[1]) as PlayerCosmeticsMetadata.Variation;
        }

        private static string BaseName(string n)
        {
            if (string.IsNullOrEmpty(n)) return "";
            while (n.EndsWith(" (Instance)")) n = n.Substring(0, n.Length - " (Instance)".Length);
            return n;
        }
    }
}
