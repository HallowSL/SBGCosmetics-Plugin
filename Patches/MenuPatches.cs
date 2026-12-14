using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SBGCosmetics.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SBGCosmetics.Patches
{
    /// <summary>
    /// Adds a "Costume" tab to the Outfit row of the customization menu.
    ///
    /// Costumes are Clothing-category metadata on the network (they ride in the body slot), so the tab simply shows the
    /// Clothing category with the list filtered to costumes, and the normal Clothing tab shows everything else.
    /// </summary>
    public static class CostumeTab
    {
        private static readonly Type MenuType = typeof(PlayerCustomizationMenu);
        private static readonly Type RefType = AccessTools.Inner(MenuType, "MetadataReference");
        private static readonly FieldInfo RefMetadata = AccessTools.Field(RefType, "metadata");
        private static readonly FieldInfo CategoriesField = AccessTools.Field(MenuType, "categories");
        private static readonly FieldInfo CurrentCategoryField = AccessTools.Field(MenuType, "currentCategory");
        private static readonly MethodInfo SetCategory2 = AccessTools.Method(MenuType, "SetCategory", new[] { typeof(int), typeof(bool) });
        private static readonly MethodInfo SetTabSelected = AccessTools.Method(MenuType, "SetTabSelected");

        public static bool CostumeMode;
        private static bool _switching;
        private static PlayerCustomizationMenuTab _tab;
        private static readonly List<object> _stash = new List<object>();
        private static readonly Dictionary<object, int> _order = new Dictionary<object, int>();

        public static PlayerCustomizationMenuTab Tab => _tab;

        public static void Create(PlayerCustomizationMenu menu)
        {
            if (menu != null && menu.GetComponent<SkinSwatchFilter>() == null)
                menu.gameObject.AddComponent<SkinSwatchFilter>().Menu = menu;
            if (_tab != null || !Plugin.CfgCostumeTab.Value) return;
            if (!CosmeticRegistry.All.Any(c => c.IsCostume)) return;
            var row = menu.outfitCategory;
            if (row == null || row.Length == 0 || row.Last() == null) { Plugin.Log.LogWarning("Costume tab: outfit row not found."); return; }

            // Anchor on the Shoes tab: the costume tab sits right after it and is only visible while it is
            // (the game keeps every sub-category tab in one row and switches them on/off per top-level page).
            int shoes = (int)PlayerCosmeticsMetadata.Category.Shoes;
            var src = menu.tabs != null && shoes < menu.tabs.Length && menu.tabs[shoes] != null
                ? menu.tabs[shoes]
                : row.Where(t => t != null).OrderBy(t => t.transform.GetSiblingIndex()).Last();
            var go = UnityEngine.Object.Instantiate(src.gameObject, src.transform.parent, false);
            go.name = "SBG Costume Tab";
            go.transform.SetSiblingIndex(src.transform.GetSiblingIndex() + 1);
            go.SetActive(src.gameObject.activeSelf);
            if (!src.gameObject.TryGetComponent<TabVisibilityMirror>(out var mirror)) mirror = src.gameObject.AddComponent<TabVisibilityMirror>();
            mirror.Target = go;
            _tab = go.GetComponent<PlayerCustomizationMenuTab>();
            if (_tab == null || _tab.button == null) { UnityEngine.Object.Destroy(go); _tab = null; return; }

            _tab.button.onClick = new Button.ButtonClickedEvent(); // drop the cloned persistent listener
            _tab.button.onClick.AddListener(() => Open(menu));
            if (_tab.icon != null)
            {
                _tab.icon.sprite = GeneratedIcons.Costume;
                _tab.icon.overrideSprite = null;
                _tab.icon.preserveAspect = true;
                _tab.icon.enabled = true;
            }
            if (_tab.unequipWarning != null) _tab.unequipWarning.SetActive(false);
            if (_tab.notOwnedWarning != null) _tab.notOwnedWarning.SetActive(false);
            Select(menu, _tab, false);

            try { menu.tooltip?.RegisterTooltip((RectTransform)_tab.transform, "Costume", "Full-body costumes"); } catch { }
            Plugin.Log.LogInfo("Costume tab added to the customization menu.");
        }

        public static void Open(PlayerCustomizationMenu menu)
        {
            CostumeMode = true;
            _switching = true;
            try { SetCategory2.Invoke(menu, new object[] { (int)PlayerCosmeticsMetadata.Category.Clothing, true }); }
            finally { _switching = false; }
        }

        internal static void BeforeSetCategory()
        {
            if (!_switching) CostumeMode = false;
        }

        internal static void AfterSetCategory(PlayerCustomizationMenu menu, int category)
        {
            if (_tab == null) return;
            bool costume = CostumeMode && category == (int)PlayerCosmeticsMetadata.Category.Clothing;
            Select(menu, _tab, costume);
            if (costume && menu.tabs != null && category < menu.tabs.Length && menu.tabs[category] != null)
                Select(menu, menu.tabs[category], false);
        }

        private static void Select(PlayerCustomizationMenu menu, PlayerCustomizationMenuTab tab, bool on)
        {
            try { SetTabSelected.Invoke(menu, new object[] { tab, on, false }); }
            catch { if (tab.selected != null) tab.selected.SetActive(on); }
        }

        /// <summary>Show only costumes on the costume tab and only regular clothing on the clothing tab.</summary>
        internal static void FilterClothing(PlayerCustomizationMenu menu)
        {
            if (RefType == null || CategoriesField == null) return;
            var current = (PlayerCosmeticsMetadata.Category)CurrentCategoryField.GetValue(menu);
            var multi = CategoriesField.GetValue(menu);
            var dict = multi == null ? null : AccessTools.Field(multi.GetType(), "internalDictionary")?.GetValue(multi) as IDictionary;
            if (dict == null || !dict.Contains(PlayerCosmeticsMetadata.Category.Clothing)) return;
            var list = dict[PlayerCosmeticsMetadata.Category.Clothing] as IList;
            if (list == null) return;

            // restore the full list in its original order
            var all = list.Cast<object>().Concat(_stash).Distinct().ToList();
            foreach (var r in all) if (!_order.ContainsKey(r)) _order[r] = _order.Count;
            all.Sort((a, b) => _order[a].CompareTo(_order[b]));
            _stash.Clear();
            list.Clear();

            bool wantCostume = CostumeMode && current == PlayerCosmeticsMetadata.Category.Clothing && _tab != null;
            foreach (var r in all)
            {
                bool isCostume = CosmeticRegistry.TryGetByMetadata(RefMetadata.GetValue(r) as PlayerCosmeticsMetadata, out var c) && c.IsCostume;
                if (_tab == null || isCostume == wantCostume) list.Add(r);
                else _stash.Add(r);
            }
        }

        internal static void Reset()
        {
            _tab = null;
            _stash.Clear();
            _order.Clear();
            CostumeMode = false;
        }
    }

    /// <summary>
    /// While the preview golfer wears a costume, hides the skin-colour dots the costume doesn't use
    /// (its listed swatches + default swatch). Only hides dots the game itself shows, and restores them afterwards.
    /// </summary>
    public class SkinSwatchFilter : MonoBehaviour
    {
        public PlayerCustomizationMenu Menu;
        private readonly HashSet<GameObject> _hiddenByUs = new HashSet<GameObject>();
        private readonly Dictionary<Image, Color> _gameColors = new Dictionary<Image, Color>();
        private CustomCosmetic _last;

        private void LateUpdate()
        {
            if (Menu == null || Menu.skinColorButtons == null) return;
            var preview = SBGCosmetics.Costume.CostumeController.Preview;
            var costume = preview != null && preview.HasCostume ? preview.Costume : null;
            var allowed = Allowed(costume);

            for (int i = 0; i < Menu.skinColorButtons.Count; i++)
            {
                var b = Menu.skinColorButtons[i];
                if (b == null) continue;
                var go = b.gameObject;
                bool hide = allowed != null && !allowed.Contains(i);
                if (hide && go.activeSelf) { go.SetActive(false); _hiddenByUs.Add(go); }
                else if (!hide && _hiddenByUs.Remove(go)) go.SetActive(true);
                Recolor(b, ButtonColor(costume, i));
            }
            _last = costume;
            FitRow(Menu.colorButtons);
            FitRow(Menu.skinColorButtons);
        }

        private readonly Dictionary<RectTransform, Vector3> _rowScales = new Dictionary<RectTransform, Vector3>();
        private readonly Dictionary<RectTransform, Vector3> _rowPositions = new Dictionary<RectTransform, Vector3>();
        private readonly HashSet<RectTransform> _shifted = new HashSet<RectTransform>();
        private readonly Vector3[] _corners = new Vector3[4];

        /// <summary>
        /// The game lays the dots out in one row that never wraps, so with many variations it runs off the panel.
        /// Shrink the row until it fits the cosmetic grid's visible area, and centre it over the grid.
        /// </summary>
        private void FitRow(List<Button> buttons)
        {
            if (buttons == null || buttons.Count == 0 || buttons[0] == null) return;
            var row = buttons[0].transform.parent as RectTransform;
            if (row == null || !row.gameObject.activeInHierarchy) return;
            if (!_rowScales.TryGetValue(row, out var baseScale)) { _rowScales[row] = baseScale = row.localScale; _rowPositions[row] = row.localPosition; }
            if (!TryGetBounds(out float areaMin, out float areaMax)) return;

            if (!Span(buttons, out float min, out float max) || row.localScale.x <= 0f) return;
            float needed = (max - min) / row.localScale.x * baseScale.x;   // width at the original scale
            float avail = (areaMax - areaMin) * 0.96f;

            float k = needed > avail ? avail / needed : 1f;
            var target = baseScale * k;
            if ((row.localScale - target).sqrMagnitude > 1e-8f)
            {
                row.localScale = target;
                Canvas.ForceUpdateCanvases();
                if (!Span(buttons, out min, out max)) return;
            }

            // only re-centre when we had to shrink; otherwise put the game's own position back
            if (k >= 1f)
            {
                if (_shifted.Remove(row) && _rowPositions.TryGetValue(row, out var basePos)) row.localPosition = basePos;
                return;
            }
            float shift = (areaMin + areaMax) * 0.5f - (min + max) * 0.5f;
            if (Mathf.Abs(shift) > (areaMax - areaMin) * 0.002f)
            {
                if (!_shifted.Contains(row)) { _rowPositions[row] = row.localPosition; _shifted.Add(row); }
                var p = row.position;
                row.position = new Vector3(p.x + shift, p.y, p.z);
            }
        }

        /// <summary>World-space x extent of the active buttons.</summary>
        private bool Span(List<Button> buttons, out float min, out float max)
        {
            min = float.MaxValue; max = float.MinValue;
            int n = 0;
            foreach (var b in buttons)
            {
                if (b == null || !b.gameObject.activeInHierarchy) continue;
                ((RectTransform)b.transform).GetWorldCorners(_corners);
                min = Mathf.Min(min, _corners[0].x);
                max = Mathf.Max(max, _corners[2].x);
                n++;
            }
            return n > 0;
        }

        /// <summary>World-space x extent of the cosmetic grid's visible area (widest active scroll view in the menu).</summary>
        private bool TryGetBounds(out float min, out float max)
        {
            min = max = 0f;
            float best = 0f;
            foreach (var sr in Menu.GetComponentsInChildren<ScrollRect>(false))
            {
                var vp = sr.viewport != null ? sr.viewport : (RectTransform)sr.transform;
                vp.GetWorldCorners(_corners);
                float w = _corners[2].x - _corners[0].x;
                if (w > best) { best = w; min = _corners[0].x; max = _corners[2].x; }
            }
            return best > 1e-4f;
        }

        /// <summary>The game colours child 2 of each dot with PlayerCosmeticsSettings.skinColors[i].iconColor.</summary>
        private void Recolor(Button b, Color? color)
        {
            if (b.transform.childCount < 3) return;
            var img = b.transform.GetChild(2).GetComponent<Image>();
            if (img == null) return;
            if (color.HasValue)
            {
                if (!_gameColors.ContainsKey(img)) _gameColors[img] = img.color;
                var c = color.Value; c.a = 1f;
                img.color = c;
            }
            else if (_gameColors.TryGetValue(img, out var orig))
            {
                img.color = orig;
                _gameColors.Remove(img);
            }
        }

        private static Color? ButtonColor(CustomCosmetic c, int index)
        {
            var cm = c?.Manifest.Costume;
            if (cm == null) return null;
            float[] v = null;
            if (index == cm.DefaultSwatch) v = cm.DefaultButtonColor;
            var variant = cm.SkinColors?.FirstOrDefault(x => x != null && x.Index == index);
            if (variant?.ButtonColor != null) v = variant.ButtonColor;
            if (v == null || v.Length < 3) return null;
            return new Color(v[0], v[1], v[2], 1f);
        }

        /// <summary>null = show everything.</summary>
        private static HashSet<int> Allowed(CustomCosmetic c)
        {
            var cm = c?.Manifest.Costume;
            if (cm == null || !cm.HideUnusedSkinColors) return null;
            // skin-tinted materials react to every swatch, so all dots stay useful
            if (c.Manifest.Materials != null && c.Manifest.Materials.Any(m => m != null && m.SkinTint)) return null;
            // no skin colours at all = only the default dot
            var set = new HashSet<int>((cm.SkinColors ?? new List<API.SkinColorVariantManifest>()).Where(v => v != null).Select(v => v.Index)) { cm.DefaultSwatch };
            return set;
        }

        private void OnDisable()
        {
            foreach (var kv in _rowScales) if (kv.Key != null) kv.Key.localScale = kv.Value;
            foreach (var r in _shifted) if (r != null && _rowPositions.TryGetValue(r, out var pos)) r.localPosition = pos;
            _shifted.Clear();
            _rowScales.Clear();
            _rowPositions.Clear();
            foreach (var go in _hiddenByUs) if (go != null) go.SetActive(true);
            _hiddenByUs.Clear();
            foreach (var kv in _gameColors) if (kv.Key != null) kv.Key.color = kv.Value;
            _gameColors.Clear();
        }
    }

    /// <summary>Lives on the Shoes tab and shows/hides the costume tab with it.</summary>
    public class TabVisibilityMirror : MonoBehaviour
    {
        public GameObject Target;
        private void OnEnable() { if (Target != null) Target.SetActive(true); }
        private void OnDisable() { if (Target != null) Target.SetActive(false); }
    }

    [HarmonyPatch(typeof(PlayerCustomizationMenu), "Initialize")]
    internal static class MenuInitializePatch
    {
        private static void Postfix(PlayerCustomizationMenu __instance)
        {
            try { CostumeTab.Create(__instance); }
            catch (Exception e) { Plugin.Log.LogError("Costume tab: " + e); }
        }
    }

    [HarmonyPatch(typeof(PlayerCustomizationMenu), "OnDestroy")]
    internal static class MenuDestroyPatch
    {
        private static void Postfix() => CostumeTab.Reset();
    }

    [HarmonyPatch(typeof(PlayerCustomizationMenu), "SetCategory", typeof(int), typeof(bool))]
    internal static class MenuSetCategoryPatch
    {
        private static void Prefix() => CostumeTab.BeforeSetCategory();
        private static void Postfix(PlayerCustomizationMenu __instance, int category)
        {
            try { CostumeTab.AfterSetCategory(__instance, category); }
            catch (Exception e) { Plugin.Log.LogError("Costume tab select: " + e); }
        }
    }

    [HarmonyPatch(typeof(PlayerCustomizationMenu), "UpdateCosmeticsButtons")]
    internal static class MenuUpdateButtonsPatch
    {
        private static void Prefix(PlayerCustomizationMenu __instance)
        {
            try { CostumeTab.FilterClothing(__instance); }
            catch (Exception e) { Plugin.Log.LogError("Costume filter: " + e); }
        }
    }

    /// <summary>The base game shows no names on cosmetic buttons; custom cosmetics get "name / description / author" tooltips.</summary>
    [HarmonyPatch]
    internal static class MenuTooltipPatch
    {
        private static bool Prepare() => TargetMethod() != null;

        private static MethodBase TargetMethod() =>
            AccessTools.GetDeclaredMethods(typeof(PlayerCustomizationMenu))
                .FirstOrDefault(m => m.Name.Contains("g__RegisterTooltip") && m.GetParameters().Length >= 2 &&
                                     m.GetParameters()[0].ParameterType == typeof(PlayerCustomizationCosmeticButton) &&
                                     m.GetParameters()[1].ParameterType == typeof(PlayerCosmeticsMetadata));

        private static void Postfix(PlayerCustomizationMenu __instance, PlayerCustomizationCosmeticButton button, PlayerCosmeticsMetadata metadata)
        {
            if (!Plugin.CfgTooltips.Value || button == null || button.select == null || __instance.tooltip == null) return;
            if (!CosmeticRegistry.TryGetByMetadata(metadata, out var c)) return;
            try
            {
                string locale = LocaleHelper.CurrentLocaleCode();
                var title = c.LocalizedName(locale);
                var desc = c.LocalizedDescription(locale);
                var secondary = Plugin.CfgTooltipFormat.Value
                    .Replace("{description}", desc ?? "")
                    .Replace("{author}", c.Manifest.Author ?? "")
                    .Replace("{version}", c.Manifest.Version ?? "")
                    .Replace("{category}", c.Category.ToString())
                    .Replace("\\n", "\n").Trim();
                var rt = button.select.image != null ? button.select.image.rectTransform : (RectTransform)button.select.transform;
                __instance.tooltip.DeregisterTooltip(rt);
                __instance.tooltip.RegisterTooltip(rt, title, secondary);
            }
            catch (Exception e) { Plugin.Log.LogDebug("tooltip: " + e.Message); }
        }
    }
}
