using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;

namespace SBGCosmetics.Core
{
    /// <summary>
    /// Serves custom cosmetics through the game's own Addressables calls:
    ///   * label "cosmetics-metadata"     -> the customization menu lists our metadata next to the game's
    ///   * key  persistentGuid            -> LoadAssetAsync&lt;PlayerCosmeticsMetadata&gt;(CosmeticKey.metadataKey)
    ///   * key  model key (metadata.model) -> LoadAssetAsync / InstantiateAsync of the model or face feature
    ///   * key  variation texture keys     -> LoadAssetAsync&lt;Texture2D&gt;
    /// Nothing in the game's cosmetic pipeline is replaced; it simply finds more entries.
    /// </summary>
    public static class AddressablesBridge
    {
        public const string MetadataLabel = "cosmetics-metadata";
        public const string ProviderId = "SBGCosmetics.Provider";
        public const string LocatorId = "SBGCosmetics.Locator";

        private static readonly Locator _locator = new Locator();
        private static readonly Provider _provider = new Provider();
        private static bool _installed;

        public static bool Installed => _installed;

        /// <summary>Waits for Addressables to initialize, then registers the provider and the locator.</summary>
        public static void Install()
        {
            if (_installed) return;
            try
            {
                var init = Addressables.InitializeAsync(false);
                if (init.IsDone) Register();
                else init.Completed += _ => Register();
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Addressables init hook failed: " + e);
            }
        }

        private static void Register()
        {
            if (_installed) return;
            try
            {
                var providers = Addressables.ResourceManager.ResourceProviders;
                if (!providers.Any(p => p.ProviderId == ProviderId)) providers.Add(_provider);
                Addressables.AddResourceLocator(_locator);
                _installed = true;
                Plugin.Log.LogInfo($"Addressables bridge installed ({CosmeticRegistry.All.Count} custom cosmetic(s)).");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Registering the Addressables locator failed: " + e);
            }
        }

        // ------------------------------------------------------------------------------------------------------
        private sealed class Location : ResourceLocationBase
        {
            public Location(string key, Type type) : base(key, key, AddressablesBridge.ProviderId, type) { }
        }

        private sealed class Locator : IResourceLocator
        {
            private readonly Dictionary<string, IResourceLocation> _cache = new Dictionary<string, IResourceLocation>();

            public string LocatorId => AddressablesBridge.LocatorId;

            public IEnumerable<object> Keys
            {
                get
                {
                    var keys = new List<object> { MetadataLabel };
                    foreach (var c in CosmeticRegistry.All)
                    {
                        keys.Add(c.PersistentGuid);
                        keys.Add(c.ModelKey);
                        keys.AddRange(c.Keyed.Keys);
                    }
                    return keys;
                }
            }

            public IEnumerable<IResourceLocation> AllLocations
            {
                get
                {
                    foreach (var c in CosmeticRegistry.All)
                    {
                        yield return Get(c.PersistentGuid, typeof(PlayerCosmeticsMetadata));
                        yield return Get(c.ModelKey, ModelType(c));
                        foreach (var k in c.Keyed) yield return Get(k.Key, k.Value != null ? k.Value.GetType() : typeof(UnityEngine.Object));
                    }
                }
            }

            private IResourceLocation Get(string key, Type t)
            {
                string cacheKey = key + "|" + t.FullName;
                if (!_cache.TryGetValue(cacheKey, out var loc)) _cache[cacheKey] = loc = new Location(key, t);
                return loc;
            }

            private static Type ModelType(CustomCosmetic c) =>
                CustomCosmetic.IsFaceFeature(c.Category) ? typeof(PlayerCosmeticFaceFeature) : typeof(GameObject);

            private static bool Fits(Type requested, Type actual) =>
                requested == null || requested == typeof(object) || requested.IsAssignableFrom(actual);

            public bool Locate(object key, Type type, out IList<IResourceLocation> locations)
            {
                locations = null;
                if (!(key is string s) || string.IsNullOrEmpty(s)) return false;

                if (s == MetadataLabel)
                {
                    if (!Fits(type, typeof(PlayerCosmeticsMetadata)) || CosmeticRegistry.All.Count == 0) return false;
                    locations = CosmeticRegistry.All.Where(c => !c.Disabled)
                        .Select(c => Get(c.PersistentGuid, typeof(PlayerCosmeticsMetadata))).ToList();
                    return locations.Count > 0;
                }

                if (CosmeticRegistry.ByGuid.TryGetValue(s, out var byGuid))
                {
                    if (!Fits(type, typeof(PlayerCosmeticsMetadata))) return false;
                    locations = new List<IResourceLocation> { Get(s, typeof(PlayerCosmeticsMetadata)) };
                    return true;
                }

                if (CosmeticRegistry.ByModelKey.TryGetValue(s, out var byModel))
                {
                    var t = ModelType(byModel);
                    if (!Fits(type, t)) return false;
                    locations = new List<IResourceLocation> { Get(s, t) };
                    return true;
                }

                if (CosmeticRegistry.KeyedOwner.TryGetValue(s, out var owner) && owner.Keyed.TryGetValue(s, out var asset) && asset != null)
                {
                    if (!Fits(type, asset.GetType())) return false;
                    locations = new List<IResourceLocation> { Get(s, asset.GetType()) };
                    return true;
                }
                return false;
            }
        }

        private sealed class Provider : IResourceProvider
        {
            public string ProviderId => AddressablesBridge.ProviderId;
            public ProviderBehaviourFlags BehaviourFlags => ProviderBehaviourFlags.None;

            public Type GetDefaultType(IResourceLocation location) => location?.ResourceType ?? typeof(UnityEngine.Object);

            public bool CanProvide(Type type, IResourceLocation location) =>
                location != null && location.ProviderId == ProviderId;

            public void Provide(ProvideHandle provideHandle)
            {
                object result = null;
                Exception error = null;
                try
                {
                    result = CosmeticRegistry.Resolve(provideHandle.Location.InternalId, provideHandle.Type);
                    if (result == null) error = new Exception("SBGCosmetics: nothing registered for key " + provideHandle.Location.InternalId);
                }
                catch (Exception e)
                {
                    error = e;
                    Plugin.Log.LogError($"Providing {provideHandle.Location?.InternalId} failed: {e}");
                }
                provideHandle.Complete(result, result != null, error);
            }

            // Assets stay loaded for the whole session (they live in our bundles / template holder).
            public void Release(IResourceLocation location, object asset) { }
        }
    }
}
