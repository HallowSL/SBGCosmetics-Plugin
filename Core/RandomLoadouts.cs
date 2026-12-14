using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;
using CosmeticKey = PlayerCosmeticsSwitcher.CosmeticKey;

namespace SBGCosmetics.Core
{
    public enum RandomSlot { Club, Golfball, Costume, Skin }
    public enum RandomMode { Off, Random, Favorites }

    /// <summary>
    /// Favorites, and "Random" / "Random Favorite" picks for clubs, golf balls, costumes and skin colours.
    /// Modes are stored per loadout (team + loadout number). During a match the local player's random slots are
    /// re-rolled every hole, through the game's own equip path (Loadout.Apply), so it syncs like a normal change.
    /// Saved to BepInEx/config/SBGCosmetics_Random.json (local only).
    /// </summary>
    public static class RandomLoadouts
    {
        private class SaveData
        {
            public Dictionary<string, List<string>> Favorites = new Dictionary<string, List<string>>();
            public Dictionary<string, Dictionary<string, string>> Modes = new Dictionary<string, Dictionary<string, string>>();
        }

        private static SaveData _data;
        private static string FilePath => Path.Combine(Paths.ConfigPath, "SBGCosmetics_Random.json");
        private static readonly System.Random Rng = new System.Random();

        private static SaveData Data
        {
            get
            {
                if (_data != null) return _data;
                try { _data = File.Exists(FilePath) ? JsonConvert.DeserializeObject<SaveData>(File.ReadAllText(FilePath)) : null; }
                catch (Exception e) { Plugin.Log.LogWarning("Couldn't read " + FilePath + ": " + e.Message); }
                _data ??= new SaveData();
                _data.Favorites ??= new Dictionary<string, List<string>>();
                _data.Modes ??= new Dictionary<string, Dictionary<string, string>>();
                return _data;
            }
        }

        private static void Save()
        {
            try { File.WriteAllText(FilePath, JsonConvert.SerializeObject(Data, Formatting.Indented)); }
            catch (Exception e) { Plugin.Log.LogWarning("Couldn't save " + FilePath + ": " + e.Message); }
        }

        // ------------------------------------------------------------------------------------------ favorites
        private static List<string> FavList(RandomSlot slot)
        {
            if (!Data.Favorites.TryGetValue(slot.ToString(), out var l) || l == null) Data.Favorites[slot.ToString()] = l = new List<string>();
            return l;
        }

        /// <summary>Key: the cosmetic's metadata key (persistentGuid); skin colours use their index.</summary>
        public static bool IsFavorite(RandomSlot slot, string key) => key != null && FavList(slot).Contains(key);

        public static bool ToggleFavorite(RandomSlot slot, string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            var l = FavList(slot);
            bool now = !l.Remove(key);
            if (now) l.Add(key);
            Save();
            return now;
        }

        // ------------------------------------------------------------------------------------------ modes
        public static string LoadoutKey(Team team, int loadout) => team + ":" + loadout;

        public static RandomMode GetMode(Team team, int loadout, RandomSlot slot)
        {
            if (Data.Modes.TryGetValue(LoadoutKey(team, loadout), out var m) && m != null && m.TryGetValue(slot.ToString(), out var v)
                && Enum.TryParse<RandomMode>(v, out var mode)) return mode;
            return RandomMode.Off;
        }

        public static void SetMode(Team team, int loadout, RandomSlot slot, RandomMode mode)
        {
            var key = LoadoutKey(team, loadout);
            if (!Data.Modes.TryGetValue(key, out var m) || m == null) Data.Modes[key] = m = new Dictionary<string, string>();
            if (mode == RandomMode.Off) m.Remove(slot.ToString()); else m[slot.ToString()] = mode.ToString();
            Save();
        }

        // ------------------------------------------------------------------------------------------ pools
        /// <summary>Clubs and golf balls the menu knows about (filled whenever the menu builds its lists).</summary>
        private static readonly Dictionary<RandomSlot, List<PlayerCosmeticsMetadata>> Known = new Dictionary<RandomSlot, List<PlayerCosmeticsMetadata>>();

        public static void RememberMenuItems(RandomSlot slot, IEnumerable<PlayerCosmeticsMetadata> items)
        {
            var list = items.Where(m => m != null).Distinct().ToList();
            if (list.Count > 0) Known[slot] = list;
        }

        private static IEnumerable<PlayerCosmeticsMetadata> Candidates(RandomSlot slot)
        {
            if (slot != RandomSlot.Costume && !Known.ContainsKey(slot)) Patches.RandomMenu.TryRememberFromInstance();
            if (slot == RandomSlot.Costume)
                return CosmeticRegistry.ById.Values.Where(c => c.IsCostume && c.Metadata != null).Select(c => c.Metadata);
            return Known.TryGetValue(slot, out var l) ? l.Where(m => m != null) : Enumerable.Empty<PlayerCosmeticsMetadata>();
        }

        private static bool Usable(PlayerCosmeticsMetadata m, Team team)
        {
            try
            {
                if (m == null || m.IsHidden()) return false;
                if (!PlayerCosmeticsSwitcher.AllowedForTeam(team, m.allowedTeams, m.allowedInFreeForAll)) return false;
                return CosmeticsUnlocksManager.OwnsCosmetic(m);
            }
            catch { return false; }
        }

        /// <summary>A random pick for the slot, or null if there's nothing to pick from.</summary>
        public static CosmeticKey PickCosmetic(RandomSlot slot, Team team, bool favoritesOnly, string avoidKey)
        {
            var pool = Candidates(slot).Where(m => Usable(m, team)).ToList();
            if (favoritesOnly)
            {
                var favs = pool.Where(m => IsFavorite(slot, m.PersistentGuid)).ToList();
                if (favs.Count == 0) Plugin.Log.LogInfo($"Random Favorite {slot}: no favorites yet, picking from everything.");
                else pool = favs;
            }
            if (pool.Count == 0) return null;
            if (pool.Count > 1 && avoidKey != null) pool.RemoveAll(m => m.PersistentGuid == avoidKey);
            var pick = pool[Rng.Next(pool.Count)];
            int variation = 0;
            try
            {
                int n = pick.variations != null ? pick.variations.Length : 0;
                if (n > 1) variation = PlayerCosmeticsSwitcher.GetValidVariationIndex(pick, Rng.Next(n), team);
            }
            catch { variation = 0; }
            return new CosmeticKey { metadataKey = pick.PersistentGuid, variationIndex = (sbyte)Mathf.Clamp(variation, 0, 127) };
        }

        public static int PickSkin(Team team, bool favoritesOnly, int avoid)
        {
            int count = 8;
            try
            {
                var settings = Resources.FindObjectsOfTypeAll<PlayerCosmeticsSettings>().FirstOrDefault();
                if (settings != null && settings.skinColors != null) count = settings.skinColors.Length;
            }
            catch { }
            var pool = Enumerable.Range(0, count).Where(i =>
            {
                try { return PlayerCosmeticsSwitcher.ValidateSkinColorForTeam(i, team) == i; } catch { return true; }
            }).ToList();
            if (favoritesOnly)
            {
                var favs = pool.Where(i => IsFavorite(RandomSlot.Skin, i.ToString())).ToList();
                if (favs.Count > 0) pool = favs;
            }
            if (pool.Count == 0) return -1;
            if (pool.Count > 1) pool.Remove(avoid);
            return pool[Rng.Next(pool.Count)];
        }

        // ------------------------------------------------------------------------------------------ in-match rerolls
        private static int _lastHole = int.MinValue;
        private static bool _installed;

        public static void Install()
        {
            if (_installed) return;
            _installed = true;
            try
            {
                CourseManager.CurrentHoleGlobalIndexChanged += OnHoleChanged;
                CourseManager.MatchStateChanged += OnMatchStateChanged;
            }
            catch (Exception e) { Plugin.Log.LogWarning("Random cosmetics: couldn't hook the match: " + e.Message); }
        }

        private static void OnMatchStateChanged(MatchState previous, MatchState current)
        {
            if (current == MatchState.Initializing || current == MatchState.Ended) { _lastHole = int.MinValue; return; }
            if (current == MatchState.HoleOverview) OnHoleChanged();
        }

        private static void OnHoleChanged()
        {
            int hole;
            try { hole = CourseManager.CurrentHoleGlobalIndex; } catch { return; }
            if (hole == _lastHole) return;
            _lastHole = hole;
            Plugin.Instance.StartCoroutine(RollSoon());
        }

        private static IEnumerator RollSoon()
        {
            yield return new WaitForSeconds(0.5f); // after the game has set the hole up (and any loadout re-equip)
            RollLocalPlayer("new hole");
        }

        private static PlayerCosmetics LocalPlayer() =>
            UnityEngine.Object.FindObjectsByType<PlayerCosmetics>(FindObjectsSortMode.None).FirstOrDefault(p => p != null && p.isLocalPlayer);

        private static PlayerCosmeticsSwitcher SwitcherOf(PlayerCosmetics pc) =>
            pc.GetComponent<PlayerCosmeticsSwitcher>() ?? pc.GetComponentInChildren<PlayerCosmeticsSwitcher>() ?? pc.GetComponentInParent<PlayerCosmeticsSwitcher>();

        /// <summary>The last picks per slot for this hole, re-applied if the game re-equips the loadout mid-hole.</summary>
        private static readonly Dictionary<RandomSlot, object> LastPicks = new Dictionary<RandomSlot, object>();

        public static void RollLocalPlayer(string why)
        {
            try
            {
                var pc = LocalPlayer();
                var sw = pc != null ? SwitcherOf(pc) : null;
                if (sw == null) return;
                var team = sw.GetEffectiveTeam();
                int loadout = pc.GetEquippedLoadoutIndex(team);
                LastPicks.Clear();
                var lo = default(PlayerCosmetics.Loadout);
                var slots = PlayerCosmetics.LoadoutSlot.None;
                foreach (RandomSlot slot in Enum.GetValues(typeof(RandomSlot)))
                {
                    var mode = GetMode(team, loadout, slot);
                    if (mode == RandomMode.Off) continue;
                    bool favs = mode == RandomMode.Favorites;
                    switch (slot)
                    {
                        case RandomSlot.Club:
                            if ((lo.club = PickCosmetic(slot, team, favs, Current(sw, slot))) != null) { slots |= PlayerCosmetics.LoadoutSlot.Club; LastPicks[slot] = lo.club; }
                            break;
                        case RandomSlot.Golfball:
                            if ((lo.golfBall = PickCosmetic(slot, team, favs, Current(sw, slot))) != null) { slots |= PlayerCosmetics.LoadoutSlot.GolfBall; LastPicks[slot] = lo.golfBall; }
                            break;
                        case RandomSlot.Costume:
                            if ((lo.body = PickCosmetic(slot, team, favs, Current(sw, slot))) != null) { slots |= PlayerCosmetics.LoadoutSlot.Body; LastPicks[slot] = lo.body; }
                            break;
                        case RandomSlot.Skin:
                            int s = PickSkin(team, favs, SafeSkin(sw));
                            if (s >= 0) { lo.skinColorIndex = s; slots |= PlayerCosmetics.LoadoutSlot.SkinColor; LastPicks[slot] = s; }
                            break;
                    }
                }
                if (slots == PlayerCosmetics.LoadoutSlot.None) return;
                lo.Apply(sw, team, slots).Forget();
                Plugin.Log.LogInfo($"Random cosmetics ({why}): rolled {slots}.");
            }
            catch (Exception e) { Plugin.Log.LogWarning("Random cosmetics: " + e.Message); }
        }

        /// <summary>After the game re-equips the saved loadout during a hole, put this hole's random picks back.</summary>
        public static void ReapplyAfterEquip(PlayerCosmetics pc)
        {
            if (pc == null || !pc.isLocalPlayer || LastPicks.Count == 0 || _lastHole == int.MinValue) return;
            Plugin.Instance.StartCoroutine(Reapply(pc));
        }

        private static IEnumerator Reapply(PlayerCosmetics pc)
        {
            yield return new WaitForSeconds(1f);
            if (pc == null) yield break;
            var sw = SwitcherOf(pc);
            if (sw == null) yield break;
            var team = sw.GetEffectiveTeam();
            int loadout = pc.GetEquippedLoadoutIndex(team);
            var lo = default(PlayerCosmetics.Loadout);
            var slots = PlayerCosmetics.LoadoutSlot.None;
            foreach (var kv in LastPicks)
            {
                if (GetMode(team, loadout, kv.Key) == RandomMode.Off) continue;
                switch (kv.Key)
                {
                    case RandomSlot.Club: lo.club = (CosmeticKey)kv.Value; slots |= PlayerCosmetics.LoadoutSlot.Club; break;
                    case RandomSlot.Golfball: lo.golfBall = (CosmeticKey)kv.Value; slots |= PlayerCosmetics.LoadoutSlot.GolfBall; break;
                    case RandomSlot.Costume: lo.body = (CosmeticKey)kv.Value; slots |= PlayerCosmetics.LoadoutSlot.Body; break;
                    case RandomSlot.Skin: lo.skinColorIndex = (int)kv.Value; slots |= PlayerCosmetics.LoadoutSlot.SkinColor; break;
                }
            }
            if (slots != PlayerCosmetics.LoadoutSlot.None)
                try { lo.Apply(sw, team, slots).Forget(); } catch (Exception e) { Plugin.Log.LogDebug("reapply: " + e.Message); }
        }

        private static string Current(PlayerCosmeticsSwitcher sw, RandomSlot slot)
        {
            try
            {
                switch (slot)
                {
                    case RandomSlot.Club: return sw.CurrentClubRuntimeKey?.metadataKey;
                    case RandomSlot.Costume: return sw.CurrentBodyRuntimeKey?.metadataKey;
                }
            }
            catch { }
            return null;
        }

        private static int SafeSkin(PlayerCosmeticsSwitcher sw) { try { return sw.CurrentSkinColorIndex; } catch { return -1; } }
    }

    [HarmonyPatch(typeof(PlayerCosmetics), nameof(PlayerCosmetics.EquipLoadout))]
    internal static class RandomReapplyPatch
    {
        private static void Postfix(PlayerCosmetics __instance) => RandomLoadouts.ReapplyAfterEquip(__instance);
    }
}
