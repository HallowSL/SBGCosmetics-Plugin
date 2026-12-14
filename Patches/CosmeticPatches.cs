using HarmonyLib;
using SBGCosmetics.Core;
using SBGCosmetics.Costume;

namespace SBGCosmetics.Patches
{
    [HarmonyPatch(typeof(PlayerCosmeticsSwitcher), "Awake")]
    internal static class SwitcherAwakePatch
    {
        private static void Postfix(PlayerCosmeticsSwitcher __instance)
        {
            GameRigCache.Capture(__instance);
            if (__instance.GetComponent<CostumeController>() == null)
                __instance.gameObject.AddComponent<CostumeController>().Init(__instance);
            if (Plugin.CfgDumpGameData.Value)
            {
                GameDataDumper.DumpRig(__instance);
                GameDataDumper.DumpCosmetics();
            }
        }
    }

    /// <summary>Custom cosmetics are owned unless Shop.UseCredits is on (then they are bought with the game's credits).</summary>
    [HarmonyPatch(typeof(CosmeticsUnlocksManager), nameof(CosmeticsUnlocksManager.OwnsCosmetic), typeof(PlayerCosmeticsMetadata))]
    internal static class OwnsCosmeticPatch
    {
        private static bool Prefix(PlayerCosmeticsMetadata metadata, ref bool __result)
        {
            if (Plugin.CfgUseCredits.Value || !CosmeticRegistry.IsCustom(metadata)) return true;
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(CosmeticsUnlocksManager), "IsOwnedInternal")]
    internal static class IsOwnedInternalPatch
    {
        private static bool Prefix(string guid, ref bool __result)
        {
            if (Plugin.CfgUseCredits.Value || !CosmeticRegistry.IsCustomKey(guid)) return true;
            __result = true;
            return false;
        }
    }

    /// <summary>Re-apply the game's render features (stealth, hidden, outline) to a worn costume.</summary>
    [HarmonyPatch(typeof(PlayerCosmeticsSwitcher), nameof(PlayerCosmeticsSwitcher.UpdateVisibilityAndActiveRenderFeatures))]
    internal static class RenderFeaturesPatch
    {
        private static void Postfix(PlayerCosmeticsSwitcher __instance)
        {
            var c = __instance.GetComponent<CostumeController>();
            if (c != null && c.Instance != null) __instance.ApplyActiveRenderFeaturesToChildren(c.Instance);
        }
    }

    [HarmonyPatch(typeof(PlayerCosmeticsSwitcher), nameof(PlayerCosmeticsSwitcher.SetRenderingFeature))]
    internal static class SetRenderingFeaturePatch
    {
        private static void Postfix(PlayerCosmeticsSwitcher __instance)
        {
            var c = __instance.GetComponent<CostumeController>();
            if (c != null && c.Instance != null) __instance.ApplyActiveRenderFeaturesToChildren(c.Instance);
        }
    }
}
