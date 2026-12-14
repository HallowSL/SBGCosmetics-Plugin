using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SBGCosmetics.Core
{
    /// <summary>
    /// The game swaps clothing by assigning a new sharedMesh to the player's existing body (64 bones) or shoes (67 bones)
    /// SkinnedMeshRenderer, so a clothing mesh's bone indices must follow that renderer's bone order.
    /// The SDK already bakes meshes in that order; this re-orders at runtime if the game's order ever changes,
    /// mapping unknown bones onto their closest known ancestor.
    /// </summary>
    public static class BodyMeshRemapper
    {
        private static readonly Dictionary<Mesh, Mesh> _cache = new Dictionary<Mesh, Mesh>();

        public static Mesh ForGame(CustomCosmetic c, Mesh mesh, bool shoes)
        {
            if (mesh == null) return null;
            var target = shoes ? (GameRigCache.ShoeBoneNames ?? GameBoneOrder.Shoes) : (GameRigCache.BodyBoneNames ?? GameBoneOrder.Body);
            var targetBind = shoes ? GameRigCache.ShoeBindposes : GameRigCache.BodyBindposes;
            var src = c.Manifest.BoneNames;

            if (src == null || src.Count == 0)
            {
                if (mesh.bindposes.Length != target.Length)
                    Plugin.Log.LogWarning($"{c.Id}: mesh has {mesh.bindposes.Length} bones but the game's {(shoes ? "shoes" : "body")} renderer has {target.Length} and the manifest has no bone names. It will deform wrongly; rebuild it with the SDK.");
                return mesh;
            }
            if (src.SequenceEqual(target)) return mesh;
            if (_cache.TryGetValue(mesh, out var cached)) return cached;
            if (!mesh.isReadable)
            {
                Plugin.Log.LogWarning($"{c.Id}: bone order differs from the game and the mesh isn't Read/Write enabled, can't remap. Rebuild with the current SDK.");
                return mesh;
            }

            var index = new Dictionary<string, int>();
            for (int i = 0; i < target.Length; i++) if (!index.ContainsKey(target[i])) index[target[i]] = i;

            var map = new int[src.Count];
            int fallbacks = 0;
            for (int i = 0; i < src.Count; i++)
            {
                string n = src[i];
                int guard = 0;
                while (n != null && !index.ContainsKey(n) && guard++ < 32)
                    n = GameBoneOrder.Parent.TryGetValue(n, out var p) && !string.IsNullOrEmpty(p) ? p : null;
                if (n == null || !index.TryGetValue(n, out map[i])) map[i] = index.TryGetValue("Root", out var r) ? r : 0;
                if (n != src[i]) fallbacks++;
            }

            var srcBind = mesh.bindposes;
            var bind = new Matrix4x4[target.Length];
            var assigned = new bool[target.Length];
            for (int i = 0; i < src.Count && i < srcBind.Length; i++)
            {
                if (src[i] != target[map[i]] || assigned[map[i]]) continue;
                bind[map[i]] = srcBind[i];
                assigned[map[i]] = true;
            }
            for (int j = 0; j < bind.Length; j++)
                if (!assigned[j]) bind[j] = targetBind != null && j < targetBind.Length ? targetBind[j] : Matrix4x4.identity;

            var copy = Object.Instantiate(mesh);
            copy.name = mesh.name + "_SBG";
            var weights = mesh.boneWeights;
            for (int v = 0; v < weights.Length; v++)
            {
                var w = weights[v];
                w.boneIndex0 = Map(map, w.boneIndex0);
                w.boneIndex1 = Map(map, w.boneIndex1);
                w.boneIndex2 = Map(map, w.boneIndex2);
                w.boneIndex3 = Map(map, w.boneIndex3);
                weights[v] = w;
            }
            copy.boneWeights = weights;
            copy.bindposes = bind;
            _cache[mesh] = copy;
            Plugin.Log.LogInfo($"{c.Id}: remapped {src.Count} bones onto the game's {(shoes ? "shoes" : "body")} order" + (fallbacks > 0 ? $" ({fallbacks} merged into parents)" : ""));
            return copy;
        }

        private static int Map(int[] map, int i) => i >= 0 && i < map.Length ? map[i] : 0;
    }
}
