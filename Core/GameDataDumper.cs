using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using SBGCosmetics.Costume;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace SBGCosmetics.Core
{
    /// <summary>
    /// Developer.DumpGameData: writes what the SDK needs after a game update to BepInEx/SBGCosmetics_Dump
    /// (player_rig.json, game_cosmetics.json, shaders.txt). In the SDK: SBG Cosmetics ▸ Import Game Dump.
    /// Nothing from the game's art is exported, only names, numbers and bone transforms.
    /// </summary>
    public static class GameDataDumper
    {
        private static bool _rigDone, _cosmeticsStarted;

        public static string Folder => Path.Combine(BepInEx.Paths.BepInExRootPath, "SBGCosmetics_Dump");

        public static void DumpRig(PlayerCosmeticsSwitcher sw)
        {
            if (_rigDone || sw == null || sw.bodyRenderer == null) return;
            if (sw.isCharacterPreview) return; // the real player prefab
            _rigDone = true;
            try
            {
                Directory.CreateDirectory(Folder);
                var rigRoot = CostumeSystem.RigRootOf(sw);
                var bonesRoot = rigRoot.Find("Bones");
                var skeleton = new JArray();
                void Rec(Transform t, string parent, string path)
                {
                    string p = string.IsNullOrEmpty(path) ? t.name : path + "/" + t.name;
                    skeleton.Add(new JObject
                    {
                        ["name"] = t.name,
                        ["parent"] = parent,
                        ["path"] = p,
                        ["pos"] = new JArray(t.localPosition.x, t.localPosition.y, t.localPosition.z),
                        ["rot"] = new JArray(t.localRotation.x, t.localRotation.y, t.localRotation.z, t.localRotation.w),
                        ["scale"] = new JArray(t.localScale.x, t.localScale.y, t.localScale.z),
                    });
                    for (int i = 0; i < t.childCount; i++) Rec(t.GetChild(i), t.name, p);
                }
                if (bonesRoot != null) Rec(bonesRoot, null, "");

                // rest pose from bind poses (the live transforms are animated)
                var bind = new JArray();
                var body = sw.bodyRenderer;
                var bp = GameRigCache.BodyBindposes ?? body.sharedMesh.bindposes;
                var toRoot = rigRoot.worldToLocalMatrix * body.transform.localToWorldMatrix;
                for (int i = 0; i < body.bones.Length && i < bp.Length; i++)
                {
                    var m = toRoot * bp[i].inverse;
                    var pos = (Vector3)m.GetColumn(3);
                    var rot = m.rotation;
                    bind.Add(new JObject { ["name"] = body.bones[i].name, ["pos"] = new JArray(pos.x, pos.y, pos.z), ["rot"] = new JArray(rot.x, rot.y, rot.z, rot.w) });
                }

                var j = new JObject
                {
                    ["game"] = Application.productName,
                    ["version"] = Application.version,
                    ["unity"] = Application.unityVersion,
                    ["skeleton"] = skeleton,
                    ["bodyBones"] = new JArray(body.bones.Select(b => (object)b.name).ToArray()),
                    ["shoeBones"] = sw.shoesRenderer != null ? new JArray(sw.shoesRenderer.bones.Select(b => (object)b.name).ToArray()) : new JArray(),
                    ["restInRoot"] = bind,
                    ["headCosmeticsRoot"] = sw.headRoot != null ? CostumeSystem.PathFrom(rigRoot, sw.headRoot) : null,
                };
                File.WriteAllText(Path.Combine(Folder, "player_rig.json"), j.ToString());

                var shaders = Resources.FindObjectsOfTypeAll<Shader>().Select(s => s.name).Where(n => !string.IsNullOrEmpty(n)).Distinct().OrderBy(n => n);
                File.WriteAllLines(Path.Combine(Folder, "shaders.txt"), shaders);
                Plugin.Log.LogInfo("Dumped player rig to " + Folder);
            }
            catch (Exception e) { Plugin.Log.LogError("Rig dump failed: " + e); }
        }

        public static void DumpCosmetics()
        {
            if (_cosmeticsStarted) return;
            _cosmeticsStarted = true;
            var op = Addressables.LoadResourceLocationsAsync(AddressablesBridge.MetadataLabel, typeof(PlayerCosmeticsMetadata));
            op.Completed += h =>
            {
                try
                {
                    var arr = new JArray();
                    var pending = h.Result?.Count ?? 0;
                    if (pending == 0) return;
                    foreach (var loc in h.Result)
                    {
                        var key = loc.PrimaryKey;
                        Addressables.LoadAssetAsync<PlayerCosmeticsMetadata>(key).Completed += m =>
                        {
                            var md = m.Result;
                            if (md != null)
                                arr.Add(new JObject
                                {
                                    ["name"] = md.name,
                                    ["category"] = md.category.ToString(),
                                    ["guid"] = md.PersistentGuid,
                                    ["model"] = md.model != null ? md.model.AssetGUID : "",
                                    ["cost"] = md.cost,
                                    ["variations"] = md.variations?.Length ?? 0,
                                    ["custom"] = CosmeticRegistry.IsCustom(md),
                                });
                            if (--pending == 0)
                            {
                                Directory.CreateDirectory(Folder);
                                File.WriteAllText(Path.Combine(Folder, "game_cosmetics.json"), arr.ToString());
                                Plugin.Log.LogInfo($"Dumped {arr.Count} cosmetic metadata entries.");
                            }
                        };
                    }
                }
                catch (Exception e) { Plugin.Log.LogError("Cosmetics dump failed: " + e); }
            };
        }
    }
}
