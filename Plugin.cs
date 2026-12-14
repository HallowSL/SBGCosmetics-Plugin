using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using SBGCosmetics.Core;
using SBGCosmetics.Costume;

namespace SBGCosmetics
{
    /// <summary>
    /// SBGCosmetics: custom cosmetics for Super Battle Golf through the game's own cosmetic system
    /// (Addressables catalog + PlayerCosmeticsMetadata + the networked CosmeticKey SyncVars), plus a Costume slot
    /// for full-body Humanoid models.
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    [BepInProcess("Super Battle Golf.exe")]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.hallow.sbgcosmetics";
        public const string Name = "SBGCosmetics";
        public const string Version = "1.0.0";

        internal static ManualLogSource Log;
        internal static Plugin Instance;

        internal static ConfigEntry<bool> CfgUseCredits;
        internal static ConfigEntry<bool> CfgTooltips;
        internal static ConfigEntry<string> CfgTooltipFormat;
        internal static ConfigEntry<bool> CfgFixParticleShaders;
        internal static ConfigEntry<bool> CfgCostumesEnabled;
        internal static ConfigEntry<bool> CfgCostumeTab;
        internal static ConfigEntry<float> CfgCostumeScale;
        internal static ConfigEntry<bool> CfgHeldItemsFollowHands;
        internal static ConfigEntry<string> CfgScaleModeOverride;
        internal static ConfigEntry<bool> CfgCostumeDebug;
        internal static ConfigEntry<bool> CfgDumpGameData;
        internal static ConfigEntry<string> CfgExtraFolder;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            CfgUseCredits = Config.Bind("Shop", "UseCredits", false,
                "false: custom cosmetics are free and always owned. true: they cost their 'cost' in the game's credits and are bought in the menu like base cosmetics.");
            CfgTooltips = Config.Bind("UI", "Tooltips", true, "Show name / description / author tooltips on custom cosmetic buttons.");
            CfgTooltipFormat = Config.Bind("UI", "TooltipFormat", "{description}\\n<size=80%>by {author}</size>",
                "Second tooltip line. Tokens: {description} {author} {version} {category}. \\n = new line.");
            CfgFixParticleShaders = Config.Bind("Materials", "FixParticleShaders", true, "Re-bind particle materials to the game's shaders when a shader of the same name exists.");
            CfgCostumesEnabled = Config.Bind("Costume", "Enabled", true, "Spawn full-body costumes. When off, players wearing one look like they wear no clothing.");
            CfgCostumeTab = Config.Bind("Costume", "MenuTab", true, "Add a Costume tab next to the Outfit tabs (otherwise costumes appear in the Clothing tab).");
            CfgCostumeScale = Config.Bind("Costume", "ScaleMultiplier", 1f, "Extra size multiplier for every costume (local only).");
            CfgHeldItemsFollowHands = Config.Bind("Costume", "HeldItemsFollowHands", true, "Move the club and held items onto the costume's hands.");
            CfgScaleModeOverride = Config.Bind("Costume", "ScaleModeOverride", "",
                "Force a scale mode for every costume: Height, Hips, Head or None. Empty = use each costume's own setting.");
            CfgCostumeDebug = Config.Bind("Developer", "CostumeDebug", false, "Log costume renderer state every few seconds (visibility troubleshooting).");
            CfgDumpGameData = Config.Bind("Developer", "DumpGameData", false, "Write player_rig.json / game_cosmetics.json / shaders.txt to BepInEx/SBGCosmetics_Dump for the SDK.");
            CfgExtraFolder = Config.Bind("Developer", "ExtraCosmeticFolder", "", "Extra folder scanned for .sbgcos bundles (e.g. your SDK Builds folder).");

            var folders = new List<string> { Paths.PluginPath };
            if (!string.IsNullOrWhiteSpace(CfgExtraFolder.Value)) folders.Add(CfgExtraFolder.Value.Trim().Trim('"'));
            CosmeticRegistry.ScanFolders(folders);

            try
            {
                var harmony = new Harmony(Guid);
                harmony.PatchAll(typeof(Plugin).Assembly);
            }
            catch (Exception e) { Log.LogError("Harmony patching failed: " + e); }

            AddressablesBridge.Install();
            CostumeSystem.Install();
            RandomLoadouts.Install();
            if (CfgDumpGameData.Value) Log.LogInfo("DumpGameData is on: dumping to " + GameDataDumper.Folder);
        }
    }
}
