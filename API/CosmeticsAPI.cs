using System;
using System.Collections.Generic;
using SBGCosmetics.Core;
using SBGCosmetics.Costume;
using UnityEngine;

namespace SBGCosmetics.API
{
    /// <summary>
    /// Public API for other plugins. Add <c>[BepInDependency(SBGCosmetics.Plugin.Guid)]</c> to your plugin.
    /// Register before the customization menu first opens (i.e. in your plugin's Awake) so the menu lists them.
    /// </summary>
    public static class CosmeticsAPI
    {
        /// <summary>Raised for every cosmetic registered (bundles and code).</summary>
        public static event Action<CustomCosmetic> CosmeticRegistered
        {
            add => CosmeticRegistry.Registered += value;
            remove => CosmeticRegistry.Registered -= value;
        }

        public static IReadOnlyList<CustomCosmetic> All => CosmeticRegistry.All;

        /// <summary>Loads a .sbgcos bundle from anywhere. Returns the number of cosmetics registered.</summary>
        public static int LoadBundle(string path) => CosmeticRegistry.LoadBundle(path);

        /// <summary>Registers a cosmetic whose assets you already loaded (manifest asset paths are looked up in <paramref name="bundle"/>).</summary>
        public static CustomCosmetic Register(CosmeticManifest manifest, AssetBundle bundle) => CosmeticRegistry.Register(manifest, bundle, "API");

        public static bool TryGet(string id, out CustomCosmetic cosmetic) => CosmeticRegistry.ById.TryGetValue(id ?? "", out cosmetic);

        /// <summary>True when a CosmeticKey.metadataKey belongs to a custom cosmetic.</summary>
        public static bool IsCustomKey(string metadataKey) => CosmeticRegistry.IsCustomKey(metadataKey);

        /// <summary>The network key (CosmeticKey.metadataKey / persistentGuid) every client derives for a cosmetic id.</summary>
        public static string NetworkKeyFor(string id) => CustomCosmetic.Key("sbgcos", id);

        /// <summary>The costume currently worn by a player's cosmetics switcher, or null.</summary>
        public static CustomCosmetic GetWornCostume(PlayerCosmeticsSwitcher switcher)
        {
            var c = switcher != null ? switcher.GetComponent<CostumeController>() : null;
            return c != null && c.HasCostume ? c.Costume : null;
        }

        /// <summary>The spawned costume model of a player, or null.</summary>
        public static GameObject GetCostumeInstance(PlayerCosmeticsSwitcher switcher)
        {
            var c = switcher != null ? switcher.GetComponent<CostumeController>() : null;
            return c != null ? c.Instance : null;
        }
    }
}
