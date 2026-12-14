using System.Linq;
using UnityEngine;

namespace SBGCosmetics.Core
{
    /// <summary>What the plugin learns from the first player rig it sees (body bone order, bind poses, the game's toon materials).</summary>
    public static class GameRigCache
    {
        public static string[] BodyBoneNames;
        public static Matrix4x4[] BodyBindposes;
        public static string[] ShoeBoneNames;
        public static Matrix4x4[] ShoeBindposes;

        /// <summary>A game material using Custom/ToonShader (the default body material). New toon materials copy its settings.</summary>
        public static Material ToonTemplate;
        /// <summary>The head/skin material (skin-tinted toon).</summary>
        public static Material SkinTemplate;

        public static bool HasToonTemplate => ToonTemplate != null;

        public static void Capture(PlayerCosmeticsSwitcher sw)
        {
            if (sw == null) return;
            var body = sw.bodyRenderer;
            if (BodyBoneNames == null && body != null && body.sharedMesh != null && body.bones != null && body.bones.Length > 0)
            {
                BodyBoneNames = body.bones.Select(b => b != null ? b.name : "").ToArray();
                BodyBindposes = body.sharedMesh.bindposes;
            }
            var shoes = sw.shoesRenderer;
            if (ShoeBoneNames == null && shoes != null && shoes.sharedMesh != null && shoes.bones != null && shoes.bones.Length > 0)
            {
                ShoeBoneNames = shoes.bones.Select(b => b != null ? b.name : "").ToArray();
                ShoeBindposes = shoes.sharedMesh.bindposes;
            }
            if (ToonTemplate == null && body != null && body.sharedMaterial != null && body.sharedMaterial.shader != null &&
                body.sharedMaterial.shader.name == ShaderFixer.ToonShaderName)
            {
                ToonTemplate = new Material(body.sharedMaterial) { name = "SBG_ToonTemplate", hideFlags = HideFlags.DontUnloadUnusedAsset };
                Plugin.Log.LogInfo("Captured the game's toon material for custom cosmetics.");
            }
            if (SkinTemplate == null && sw.headRenderer != null && sw.headRenderer.sharedMaterial != null)
                SkinTemplate = new Material(sw.headRenderer.sharedMaterial) { name = "SBG_SkinTemplate", hideFlags = HideFlags.DontUnloadUnusedAsset };
        }
    }
}
