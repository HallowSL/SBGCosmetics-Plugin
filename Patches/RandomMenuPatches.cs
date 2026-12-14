using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SBGCosmetics.Core;
using UnityEngine;
using UnityEngine.UI;
using CosmeticKey = PlayerCosmeticsSwitcher.CosmeticKey;

namespace SBGCosmetics.Patches
{
    /// <summary>
    /// Customization menu additions for clubs, golf balls, costumes and skin colours:
    ///  • a star on every tile / skin dot to mark favorites;
    ///  • "Random" and "Random Favorite" tiles (dots for skin colours) right after the None tile.
    /// Picking one of those sets the loadout's mode (RandomLoadouts) and shows a pick straight away; during a match the
    /// pick changes every hole. Picking a normal tile turns the mode off again.
    /// </summary>
    internal static class RandomMenu
    {
        private static readonly Type MenuType = typeof(PlayerCustomizationMenu);
        private static readonly Type RefType = AccessTools.Inner(MenuType, "MetadataReference");
        private static readonly FieldInfo RefMetadata = AccessTools.Field(RefType, "metadata");
        private static readonly FieldInfo RefKey = AccessTools.Field(RefType, "metadataKey");
        private static readonly FieldInfo CategoriesField = AccessTools.Field(MenuType, "categories");
        private static readonly FieldInfo CurrentCategoryField = AccessTools.Field(MenuType, "currentCategory");
        private static readonly FieldInfo SelectedLoadoutField = AccessTools.Field(MenuType, "selectedLoadout");
        private static readonly FieldInfo CurrentTeamField = AccessTools.Field(MenuType, "currentTeam");
        private static readonly MethodInfo GetSetCallback = AccessTools.Method(MenuType, "GetSetCosmeticCallback");
        private static readonly MethodInfo SetSkinColorIndex = AccessTools.Method(MenuType, "SetSkinColorIndex");
        private static readonly MethodInfo UpdateButtons = AccessTools.Method(MenuType, "UpdateCosmeticsButtons");

        private static readonly Color FavOn = new Color(1f, 0.82f, 0.2f, 1f);
        private static readonly Color FavOff = new Color(1f, 1f, 1f, 1f);

        private static PlayerCustomizationMenu _menu;
        private static GameObject _tileRandom, _tileFav, _dotRandom, _dotFav;
        private static readonly Dictionary<GameObject, GameObject> TileHighlights = new Dictionary<GameObject, GameObject>();
        internal static bool Applying; // our own calls into the menu: don't treat them as the player picking a tile

        // ------------------------------------------------------------------------------------------ helpers
        internal static RandomSlot? CurrentSlot(PlayerCustomizationMenu menu)
        {
            var cat = (PlayerCosmeticsMetadata.Category)CurrentCategoryField.GetValue(menu);
            if (cat == PlayerCosmeticsMetadata.Category.Club) return RandomSlot.Club;
            if (cat == PlayerCosmeticsMetadata.Category.Golfball) return RandomSlot.Golfball;
            if (cat == PlayerCosmeticsMetadata.Category.Clothing && CostumeTab.CostumeMode && CostumeTab.Tab != null) return RandomSlot.Costume;
            return null;
        }

        private static Team MenuTeam(PlayerCustomizationMenu m) => (Team)CurrentTeamField.GetValue(m);
        private static int MenuLoadout(PlayerCustomizationMenu m) => (int)SelectedLoadoutField.GetValue(m);

        private static IList CategoryList(PlayerCustomizationMenu menu, PlayerCosmeticsMetadata.Category cat)
        {
            var multi = CategoriesField?.GetValue(menu);
            var dict = multi == null ? null : AccessTools.Field(multi.GetType(), "internalDictionary")?.GetValue(multi) as IDictionary;
            return dict != null && dict.Contains(cat) ? dict[cat] as IList : null;
        }

        /// <summary>For rolls when the menu tabs haven't been opened yet: read the pools from the live menu.</summary>
        internal static void TryRememberFromInstance()
        {
            try { if (PlayerCustomizationMenu.HasInstance) RememberPools(PlayerCustomizationMenu.Instance); }
            catch (Exception e) { Plugin.Log.LogDebug("random pools: " + e.Message); }
        }

        private static void RememberPools(PlayerCustomizationMenu menu)
        {
            foreach (var (cat, slot) in new[] { (PlayerCosmeticsMetadata.Category.Club, RandomSlot.Club), (PlayerCosmeticsMetadata.Category.Golfball, RandomSlot.Golfball) })
            {
                var list = CategoryList(menu, cat);
                if (list != null) RandomLoadouts.RememberMenuItems(slot, list.Cast<object>().Select(r => RefMetadata.GetValue(r) as PlayerCosmeticsMetadata));
            }
        }

        private static readonly Color StarOutline = new Color(0.36f, 0.22f, 0.12f, 1f);

        /// <summary>A star with a dark outline (readable on the menu's light tiles). Returns the fill image; its parent object is the clickable star.</summary>
        private static Image MakeStar(Transform parent, string name, float size, Vector2 corner, Vector2 offset, bool clickable)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = corner;
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = offset;
            var hit = go.GetComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f); // invisible, just the click area
            hit.raycastTarget = clickable;
            if (clickable) go.AddComponent<Button>().transition = Selectable.Transition.None;

            Image Layer(string n, float inset, Color c)
            {
                var l = new GameObject(n, typeof(RectTransform), typeof(Image));
                l.transform.SetParent(go.transform, false);
                var lr = (RectTransform)l.transform;
                lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one;
                lr.offsetMin = new Vector2(inset, inset); lr.offsetMax = new Vector2(-inset, -inset);
                var img = l.GetComponent<Image>();
                img.sprite = GeneratedIcons.Star; img.preserveAspect = true; img.raycastTarget = false; img.color = c;
                return img;
            }
            Layer("Outline", 0f, StarOutline);
            var fill = Layer("Fill", size * 0.12f, Color.white);
            go.transform.SetAsLastSibling();
            return fill;
        }

        // ------------------------------------------------------------------------------------------ cosmetic tiles
        private static GameObject MakeTile(PlayerCustomizationMenu menu, RandomMode mode)
        {
            var go = UnityEngine.Object.Instantiate(menu.buttonTemplate.gameObject, menu.cosmeticsGrid.transform);
            go.name = mode == RandomMode.Favorites ? "SBG Random Favorite" : "SBG Random";
            go.SetActive(true);
            var b = go.GetComponent<PlayerCustomizationCosmeticButton>();
            if (b.price != null) b.price.gameObject.SetActive(false);
            if (b.buy != null) b.buy.gameObject.SetActive(false);
            if (b.fallbackText != null) b.fallbackText.gameObject.SetActive(false);
            if (b.unlockedHighlight != null) b.unlockedHighlight.SetActive(false);
            if (b.icon != null) { b.icon.sprite = GeneratedIcons.Dice; b.icon.color = StarOutline; b.icon.preserveAspect = true; b.icon.gameObject.SetActive(true); }
            if (b.select != null)
            {
                if (b.select.image != null && menu.defaultButtonBackground != null) b.select.image.sprite = menu.defaultButtonBackground;
                b.select.transition = Selectable.Transition.None; // the highlight object shows the state, per tab
                b.select.onClick = new Button.ButtonClickedEvent(); // drop anything the template carries
                b.select.onClick.AddListener(() => OnRandomTile(mode));
                try
                {
                    var rt = b.select.image != null ? b.select.image.rectTransform : (RectTransform)b.select.transform;
                    menu.tooltip?.RegisterTooltip(rt, mode == RandomMode.Favorites ? "Random Favorite" : "Random",
                        mode == RandomMode.Favorites ? "A random favorite (★) every hole" : "Something random every hole");
                }
                catch { }
            }
            if (mode == RandomMode.Favorites)
            {
                var corner = b.select != null ? b.select.transform : go.transform;
                MakeStar(corner, "SBG Random Star", 40f, new Vector2(1f, 1f), new Vector2(-6f, -6f), false).color = FavOn;
            }
            TileHighlights[go] = b.highlight;
            if (b.highlight != null) b.highlight.SetActive(false);
            UnityEngine.Object.Destroy(b); // not one of the game's buttons; keep it out of its logic
            return go;
        }

        private static void Highlight(GameObject tile, bool on)
        {
            if (tile == null) return;
            if (TileHighlights.TryGetValue(tile, out var hl) && hl != null) hl.SetActive(on);
        }

        internal static void AfterUpdateButtons(PlayerCustomizationMenu menu)
        {
            if (menu == null) return;
            if (_menu != menu) { _menu = menu; _tileRandom = _tileFav = _dotRandom = _dotFav = null; TileHighlights.Clear(); }
            RememberPools(menu);
            var slot = CurrentSlot(menu);
            var buttons = menu.cosmeticsButtons;

            if (slot == null)
            {
                if (_tileRandom != null) _tileRandom.SetActive(false);
                if (_tileFav != null) _tileFav.SetActive(false);
                foreach (var b in buttons) SetStarVisible(b, false);
                return;
            }

            if (_tileRandom == null) _tileRandom = MakeTile(menu, RandomMode.Random);
            if (_tileFav == null) _tileFav = MakeTile(menu, RandomMode.Favorites);
            _tileRandom.SetActive(true);
            _tileFav.SetActive(true);
            if (buttons.Count > 0 && buttons[0] != null)
            {
                int i0 = buttons[0].transform.GetSiblingIndex();
                _tileRandom.transform.SetSiblingIndex(i0 + 1);
                _tileFav.transform.SetSiblingIndex(i0 + 2);
            }
            RefreshTiles(menu);

            // stars: button i shows item i-1 of the (sorted, filtered) category list
            var cat = (PlayerCosmeticsMetadata.Category)CurrentCategoryField.GetValue(menu);
            var list = CategoryList(menu, cat);
            for (int i = 0; i < buttons.Count; i++)
            {
                var b = buttons[i];
                if (b == null) continue;
                if (i == 0 || list == null || i - 1 >= list.Count || !b.gameObject.activeSelf) { SetStarVisible(b, false); continue; }
                var reference = list[i - 1];
                var meta = RefMetadata.GetValue(reference) as PlayerCosmeticsMetadata;
                string key = meta != null ? meta.PersistentGuid : RefKey.GetValue(reference) as string;
                if (slot == RandomSlot.Costume && !(CosmeticRegistry.TryGetByMetadata(meta, out var c) && c.IsCostume)) { SetStarVisible(b, false); continue; }
                BindStar(b.transform, slot.Value, key);
            }
        }

        private static void SetStarVisible(PlayerCustomizationCosmeticButton b, bool on)
        {
            if (b == null) return;
            var s = b.transform.Find("SBG Favorite Star");
            if (s != null) s.gameObject.SetActive(on);
        }

        private static void BindStar(Transform parent, RandomSlot slot, string key, float size = 34f, float inset = 5f)
        {
            var t = parent.Find("SBG Favorite Star");
            var img = t != null ? t.Find("Fill")?.GetComponent<Image>() : MakeStar(parent, "SBG Favorite Star", size, new Vector2(1f, 1f), new Vector2(-inset, -inset), true);
            if (img == null) return;
            var star = img.transform.parent;
            star.gameObject.SetActive(!string.IsNullOrEmpty(key));
            star.SetAsLastSibling();
            img.color = RandomLoadouts.IsFavorite(slot, key) ? FavOn : FavOff;
            var btn = star.GetComponent<Button>();
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(() => img.color = RandomLoadouts.ToggleFavorite(slot, key) ? FavOn : FavOff);
        }

        internal static void RefreshTiles(PlayerCustomizationMenu menu)
        {
            if (menu == null) return;
            var slot = CurrentSlot(menu);
            var team = MenuTeam(menu); int loadout = MenuLoadout(menu);
            var mode = slot != null ? RandomLoadouts.GetMode(team, loadout, slot.Value) : RandomMode.Off;
            Highlight(_tileRandom, mode == RandomMode.Random);
            Highlight(_tileFav, mode == RandomMode.Favorites);
            var skin = RandomLoadouts.GetMode(team, loadout, RandomSlot.Skin);
            if (_dotRandom != null) _dotRandom.transform.localScale = Vector3.one * (skin == RandomMode.Random ? 1.25f : 1f);
            if (_dotFav != null) _dotFav.transform.localScale = Vector3.one * (skin == RandomMode.Favorites ? 1.25f : 1f);
        }

        /// <summary>Unity keeps a clicked button "selected" (tinted); our tiles are shared by every tab, so let go of it.</summary>
        private static void Deselect()
        {
            try { UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null); } catch { }
        }

        private static void OnRandomTile(RandomMode mode)
        {
            Deselect();
            var menu = _menu;
            if (menu == null) return;
            var slot = CurrentSlot(menu);
            if (slot == null) return;
            var team = MenuTeam(menu); int loadout = MenuLoadout(menu);
            var newMode = RandomLoadouts.GetMode(team, loadout, slot.Value) == mode ? RandomMode.Off : mode;
            RandomLoadouts.SetMode(team, loadout, slot.Value, newMode);
            if (newMode != RandomMode.Off)
            {
                // show a pick now (preview + saved loadout) through the menu's own setter
                var key = RandomLoadouts.PickCosmetic(slot.Value, team, newMode == RandomMode.Favorites, null);
                var cat = (PlayerCosmeticsMetadata.Category)CurrentCategoryField.GetValue(menu);
                if (key != null && GetSetCallback?.Invoke(menu, new object[] { cat }) is Action<CosmeticKey, bool> set)
                {
                    Applying = true;
                    try { set(key, true); } catch (Exception e) { Plugin.Log.LogDebug("random preview: " + e.Message); }
                    finally { Applying = false; }
                }
                try { UpdateButtons?.Invoke(menu, null); } catch { }
            }
            RefreshTiles(menu);
        }

        internal static void OnPlayerPickedTile(PlayerCustomizationMenu menu)
        {
            if (Applying || menu == null) return;
            var slot = CurrentSlot(menu);
            if (slot == null) return;
            var team = MenuTeam(menu); int loadout = MenuLoadout(menu);
            if (RandomLoadouts.GetMode(team, loadout, slot.Value) != RandomMode.Off)
            {
                RandomLoadouts.SetMode(team, loadout, slot.Value, RandomMode.Off);
                RefreshTiles(menu);
            }
        }

        // ------------------------------------------------------------------------------------------ skin dots
        internal static void AfterSkinDots(PlayerCustomizationMenu menu)
        {
            if (menu == null || menu.skinColorButtons == null || menu.skinColorButtons.Count == 0) return;
            if (_menu != menu) { _menu = menu; _tileRandom = _tileFav = _dotRandom = _dotFav = null; TileHighlights.Clear(); }
            var first = menu.skinColorButtons.FirstOrDefault(b => b != null);
            if (first == null) return;
            var row = first.transform.parent;

            for (int i = 0; i < menu.skinColorButtons.Count; i++)
                if (menu.skinColorButtons[i] != null) BindStar(menu.skinColorButtons[i].transform, RandomSlot.Skin, i.ToString(), 20f, -5f);

            if (_dotRandom == null) _dotRandom = MakeDot(menu, row, RandomMode.Random);
            if (_dotFav == null) _dotFav = MakeDot(menu, row, RandomMode.Favorites);
            bool shown = menu.skinColorButtons.Any(b => b != null && b.gameObject.activeSelf);
            _dotRandom.SetActive(shown);
            _dotFav.SetActive(shown);
            _dotRandom.transform.SetAsLastSibling();
            _dotFav.transform.SetAsLastSibling();
            RefreshTiles(menu);
        }

        private static GameObject MakeDot(PlayerCustomizationMenu menu, Transform row, RandomMode mode)
        {
            var src = menu.skinColorTemplate != null ? menu.skinColorTemplate : menu.skinColorButtons.First(b => b != null).gameObject;
            var go = UnityEngine.Object.Instantiate(src, row);
            go.name = mode == RandomMode.Favorites ? "SBG Random Favorite Skin" : "SBG Random Skin";
            go.SetActive(true);
            foreach (var t in go.GetComponentsInChildren<Transform>(true).Where(t => t.name == "SBG Favorite Star").ToList()) UnityEngine.Object.Destroy(t.gameObject);
            var btn = go.GetComponent<Button>() ?? go.GetComponentInChildren<Button>(true);
            if (btn != null)
            {
                btn.onClick = new Button.ButtonClickedEvent();
                btn.onClick.AddListener(() => OnRandomSkin(mode));
                if (btn.image != null) btn.image.color = Color.white;
            }
            // dice in the middle (and a star for the favorite one)
            var dice = new GameObject("SBG Dice", typeof(RectTransform), typeof(Image));
            dice.transform.SetParent(go.transform, false);
            var drt = (RectTransform)dice.transform;
            drt.anchorMin = new Vector2(0.18f, 0.18f); drt.anchorMax = new Vector2(0.82f, 0.82f);
            drt.offsetMin = drt.offsetMax = Vector2.zero;
            var di = dice.GetComponent<Image>();
            di.sprite = GeneratedIcons.Dice; di.color = new Color(0.25f, 0.25f, 0.3f, 1f); di.preserveAspect = true; di.raycastTarget = false;
            if (mode == RandomMode.Favorites)
                MakeStar(go.transform, "SBG Random Star", 22f, new Vector2(1f, 1f), new Vector2(5f, 5f), false).color = FavOn;
            try
            {
                menu.tooltip?.RegisterTooltip((RectTransform)go.transform, mode == RandomMode.Favorites ? "Random Favorite" : "Random",
                    mode == RandomMode.Favorites ? "A random favorite (★) skin colour every hole" : "A random skin colour every hole");
            }
            catch { }
            return go;
        }

        private static void OnRandomSkin(RandomMode mode)
        {
            Deselect();
            var menu = _menu;
            if (menu == null) return;
            var team = MenuTeam(menu); int loadout = MenuLoadout(menu);
            var newMode = RandomLoadouts.GetMode(team, loadout, RandomSlot.Skin) == mode ? RandomMode.Off : mode;
            RandomLoadouts.SetMode(team, loadout, RandomSlot.Skin, newMode);
            if (newMode != RandomMode.Off)
            {
                int i = RandomLoadouts.PickSkin(team, newMode == RandomMode.Favorites, -1);
                if (i >= 0 && SetSkinColorIndex != null)
                {
                    Applying = true;
                    try { SetSkinColorIndex.Invoke(menu, new object[] { i, true, false }); }
                    catch (Exception e) { Plugin.Log.LogDebug("random skin preview: " + e.Message); }
                    finally { Applying = false; }
                }
            }
            RefreshTiles(menu);
        }

        internal static void OnPlayerPickedSkin(PlayerCustomizationMenu menu, bool isPlayerSelection)
        {
            if (Applying || !isPlayerSelection || menu == null) return;
            var team = MenuTeam(menu); int loadout = MenuLoadout(menu);
            if (RandomLoadouts.GetMode(team, loadout, RandomSlot.Skin) != RandomMode.Off)
            {
                RandomLoadouts.SetMode(team, loadout, RandomSlot.Skin, RandomMode.Off);
                RefreshTiles(menu);
            }
        }
    }

    [HarmonyPatch(typeof(PlayerCustomizationMenu), "UpdateCosmeticsButtons")]
    internal static class RandomMenuButtonsPatch
    {
        private static void Postfix(PlayerCustomizationMenu __instance)
        {
            try { RandomMenu.AfterUpdateButtons(__instance); }
            catch (Exception e) { Plugin.Log.LogError("Random tiles: " + e); }
        }
    }

    [HarmonyPatch(typeof(PlayerCustomizationMenu), "OnCosmeticButtonPressed")]
    internal static class RandomMenuPickPatch
    {
        private static void Prefix(PlayerCustomizationMenu __instance)
        {
            try { RandomMenu.OnPlayerPickedTile(__instance); } catch { }
        }
    }

    [HarmonyPatch(typeof(PlayerCustomizationMenu), "SetSkinColorIndex")]
    internal static class RandomMenuSkinPickPatch
    {
        private static void Prefix(PlayerCustomizationMenu __instance, bool isPlayerSelection)
        {
            try { RandomMenu.OnPlayerPickedSkin(__instance, isPlayerSelection); } catch { }
        }
    }

    [HarmonyPatch(typeof(PlayerCustomizationMenu), "UpdateSkinColorButtonVisibility")]
    internal static class RandomMenuSkinDotsPatch
    {
        private static void Postfix(PlayerCustomizationMenu __instance)
        {
            try { RandomMenu.AfterSkinDots(__instance); }
            catch (Exception e) { Plugin.Log.LogError("Random skin dots: " + e); }
        }
    }

    [HarmonyPatch(typeof(PlayerCustomizationMenu), "SetCategory", typeof(int), typeof(bool))]
    internal static class RandomMenuCategoryPatch
    {
        private static void Postfix(PlayerCustomizationMenu __instance)
        {
            try { RandomMenu.RefreshTiles(__instance); } catch { }
        }
    }

    [HarmonyPatch(typeof(PlayerCustomizationMenu), "SetLoadout")]
    internal static class RandomMenuLoadoutPatch
    {
        private static void Postfix(PlayerCustomizationMenu __instance)
        {
            try { RandomMenu.RefreshTiles(__instance); } catch { }
        }
    }
}
