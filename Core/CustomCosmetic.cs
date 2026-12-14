using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using SBGCosmetics.API;
using UnityEngine;

namespace SBGCosmetics.Core
{
    /// <summary>Our categories. Costume is a full-body Humanoid replacement that travels over the network in the body slot.</summary>
    public enum CosmeticCategory
    {
        Head, Hat, Face, FaceLower, Hair, Clothing, Shoes, Club, Golfball, Eyes, Mouth, Brows, Cheeks, Costume
    }

    /// <summary>A loaded custom cosmetic and everything the Addressables bridge serves for it.</summary>
    public sealed class CustomCosmetic
    {
        public string Id => Manifest.Id;
        public CosmeticManifest Manifest;
        public string SourceFile;
        public AssetBundle Bundle;
        public CosmeticCategory Category;
        public bool IsCostume => Category == CosmeticCategory.Costume;

        /// <summary>PlayerCosmeticsMetadata.persistentGuid = the network key (CosmeticKey.metadataKey).</summary>
        public string PersistentGuid;
        /// <summary>Addressables key of the model (PlayerCosmeticsMetadata.model).</summary>
        public string ModelKey;

        public PlayerCosmeticsMetadata Metadata;
        public Sprite Icon;
        public GameObject Prefab;
        /// <summary>What Addressables returns for <see cref="ModelKey"/> (built on first request).</summary>
        public UnityEngine.Object ModelAsset;
        public bool MaterialsFixed;
        /// <summary>Hidden from the menu (config), still resolvable so other players' picks render.</summary>
        public bool Disabled;

        /// <summary>Extra keyed assets (variation textures).</summary>
        public readonly Dictionary<string, UnityEngine.Object> Keyed = new Dictionary<string, UnityEngine.Object>();
        /// <summary>Per variation: extra (material name → texture) swaps the plugin applies on top of the game's one.</summary>
        public readonly List<List<KeyValuePair<string, Texture2D>>> VariationExtras = new List<List<KeyValuePair<string, Texture2D>>>();

        public string DisplayName => string.IsNullOrWhiteSpace(Manifest.DisplayName) ? Manifest.Id : Manifest.DisplayName;

        public string LocalizedName(string locale)
        {
            if (!string.IsNullOrEmpty(locale) && Manifest.LocalizedNames != null)
            {
                if (Manifest.LocalizedNames.TryGetValue(locale, out var n) && !string.IsNullOrWhiteSpace(n)) return n;
                int dash = locale.IndexOf('-');
                if (dash > 0 && Manifest.LocalizedNames.TryGetValue(locale.Substring(0, dash), out n) && !string.IsNullOrWhiteSpace(n)) return n;
            }
            return DisplayName;
        }

        public string LocalizedDescription(string locale)
        {
            if (!string.IsNullOrEmpty(locale) && Manifest.LocalizedDescriptions != null)
            {
                if (Manifest.LocalizedDescriptions.TryGetValue(locale, out var n) && !string.IsNullOrWhiteSpace(n)) return n;
                int dash = locale.IndexOf('-');
                if (dash > 0 && Manifest.LocalizedDescriptions.TryGetValue(locale.Substring(0, dash), out n) && !string.IsNullOrWhiteSpace(n)) return n;
            }
            return Manifest.Description ?? "";
        }

        /// <summary>
        /// Deterministic 32-hex-digit key. Every client derives the same keys from the cosmetic id, so the game's own
        /// SyncVars carry custom cosmetics without any extra networking. The format parses as a Guid, which
        /// AssetReference.RuntimeKeyIsValid requires.
        /// </summary>
        public static string Key(string salt, string id)
        {
            using (var md5 = MD5.Create())
            {
                var bytes = md5.ComputeHash(Encoding.UTF8.GetBytes(salt + ":" + id));
                var sb = new StringBuilder(32);
                foreach (var b in bytes) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        public static bool TryParseCategory(string s, out CosmeticCategory c)
        {
            c = CosmeticCategory.Hat;
            if (string.IsNullOrWhiteSpace(s)) return false;
            switch (s.Trim().ToLowerInvariant())
            {
                case "body": case "outfit": c = CosmeticCategory.Clothing; return true;
                case "golfball": case "ball": c = CosmeticCategory.Golfball; return true;
                case "fullbody": case "full body": case "costume": c = CosmeticCategory.Costume; return true;
            }
            return Enum.TryParse(s.Trim(), true, out c);
        }

        public static PlayerCosmeticsMetadata.Category ToGame(CosmeticCategory c)
        {
            switch (c)
            {
                case CosmeticCategory.Head: return PlayerCosmeticsMetadata.Category.Head;
                case CosmeticCategory.Hat: return PlayerCosmeticsMetadata.Category.Hat;
                case CosmeticCategory.Face: return PlayerCosmeticsMetadata.Category.Face;
                case CosmeticCategory.FaceLower: return PlayerCosmeticsMetadata.Category.FaceLower;
                case CosmeticCategory.Hair: return PlayerCosmeticsMetadata.Category.Hair;
                case CosmeticCategory.Clothing: return PlayerCosmeticsMetadata.Category.Clothing;
                case CosmeticCategory.Costume: return PlayerCosmeticsMetadata.Category.Clothing;
                case CosmeticCategory.Shoes: return PlayerCosmeticsMetadata.Category.Shoes;
                case CosmeticCategory.Club: return PlayerCosmeticsMetadata.Category.Club;
                case CosmeticCategory.Golfball: return PlayerCosmeticsMetadata.Category.Golfball;
                case CosmeticCategory.Eyes: return PlayerCosmeticsMetadata.Category.Eyes;
                case CosmeticCategory.Mouth: return PlayerCosmeticsMetadata.Category.Mouth;
                case CosmeticCategory.Brows: return PlayerCosmeticsMetadata.Category.Brows;
                case CosmeticCategory.Cheeks: return PlayerCosmeticsMetadata.Category.Cheeks;
            }
            return PlayerCosmeticsMetadata.Category.Hat;
        }

        public static bool IsHeadSlot(CosmeticCategory c) =>
            c == CosmeticCategory.Head || c == CosmeticCategory.Hat || c == CosmeticCategory.Face ||
            c == CosmeticCategory.FaceLower || c == CosmeticCategory.Hair;

        public static bool IsFaceFeature(CosmeticCategory c) =>
            c == CosmeticCategory.Eyes || c == CosmeticCategory.Mouth || c == CosmeticCategory.Brows || c == CosmeticCategory.Cheeks;

        public static bool IsSkinned(CosmeticCategory c) => c == CosmeticCategory.Clothing || c == CosmeticCategory.Shoes;
    }
}
