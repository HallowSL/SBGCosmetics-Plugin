using System;
using System.Collections.Generic;
using System.Linq;
using SBGCosmetics.Core;
using UnityEngine;
using UnityEngine.LowLevel;
using PL = UnityEngine.PlayerLoop;

namespace SBGCosmetics.Costume
{
    /// <summary>
    /// Builds (once per rig root name) the hidden T-posed proxy + Humanoid Avatar of the game rig, and runs every active
    /// costume right after all LateUpdates (after the game's animation and IK, before skinning and rendering).
    /// </summary>
    public static class CostumeSystem
    {
        public sealed class GameRig
        {
            public Transform Proxy;
            public Avatar Avatar;
        }

        private static readonly Dictionary<string, GameRig> _rigs = new Dictionary<string, GameRig>();
        internal static readonly HashSet<CostumeController> Active = new HashSet<CostumeController>();
        private static Transform _holder;
        private static bool _hooked;

        private struct SBGCostumeRestore { }
        private struct SBGCostumeRestoreEarly { }
        private struct SBGCostumeDrive { }

        public static void Install()
        {
            if (_hooked) return;
            try
            {
                var loop = PlayerLoop.GetCurrentPlayerLoop();
                bool a = Insert(ref loop, typeof(PL.PreLateUpdate), typeof(PL.PreLateUpdate.ScriptRunBehaviourLateUpdate), after: true,
                    new PlayerLoopSystem { type = typeof(SBGCostumeDrive), updateDelegate = DriveAll });
                bool b = Insert(ref loop, typeof(PL.Update), typeof(PL.Update.ScriptRunBehaviourUpdate), after: false,
                    new PlayerLoopSystem { type = typeof(SBGCostumeRestore), updateDelegate = RestoreAll });
                // also at the start of the frame, before physics (FixedUpdate): weapons like the freeze gun aim and fire
                // from the held item there, and must see it in the golfer's hand, not the costume's
                Insert(ref loop, typeof(PL.EarlyUpdate), null, after: false,
                    new PlayerLoopSystem { type = typeof(SBGCostumeRestoreEarly), updateDelegate = RestoreAll });
                PlayerLoop.SetPlayerLoop(loop);
                _hooked = a;
                if (!a || !b) Plugin.Log.LogWarning("Costume player-loop hooks partially failed; costumes may lag a frame.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Costume player-loop hook failed: " + e);
            }
        }

        private static bool Insert(ref PlayerLoopSystem root, Type phase, Type anchor, bool after, PlayerLoopSystem sys)
        {
            if (root.subSystemList == null) return false;
            for (int i = 0; i < root.subSystemList.Length; i++)
            {
                if (root.subSystemList[i].type != phase) continue;
                var list = root.subSystemList[i].subSystemList?.ToList() ?? new List<PlayerLoopSystem>();
                if (list.Any(s => s.type == sys.type)) return true;
                int idx = anchor == null ? -1 : list.FindIndex(s => s.type == anchor);
                if (anchor == null) { list.Insert(0, sys); root.subSystemList[i].subSystemList = list.ToArray(); return true; }
                if (idx < 0) list.Add(sys);
                else list.Insert(after ? idx + 1 : idx, sys);
                root.subSystemList[i].subSystemList = list.ToArray();
                return idx >= 0;
            }
            return false;
        }

        private static void DriveAll()
        {
            if (Active.Count == 0) return;
            foreach (var c in Active.ToArray())
            {
                if (c == null) { Active.Remove(c); continue; }
                try { c.Drive(); }
                catch (Exception e) { Plugin.Log.LogError("Costume drive: " + e); c.Fail(); }
            }
        }

        private static void RestoreAll()
        {
            if (Active.Count == 0) return;
            foreach (var c in Active)
                if (c != null) c.RestoreHeldItems();
        }

        private static Transform Holder
        {
            get
            {
                if (_holder == null)
                {
                    var go = new GameObject("SBGCosmetics_GameRigProxies");
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    go.hideFlags = HideFlags.HideAndDontSave;
                    go.transform.position = new Vector3(0, -10000, 0);
                    _holder = go.transform;
                }
                return _holder;
            }
        }

        /// <summary>Proxy + avatar for this rig (built from the body renderer's bind poses = the rig's rest pose).</summary>
        public static GameRig GetRig(PlayerCosmeticsSwitcher sw, Transform rigRoot)
        {
            if (_rigs.TryGetValue(rigRoot.name, out var cached) && cached.Proxy != null && cached.Avatar != null) return cached;

            var body = sw.bodyRenderer;
            var bones = body.bones;
            var bind = GameRigCache.BodyBindposes ?? body.sharedMesh?.bindposes;
            if (bones == null || bind == null || bind.Length != bones.Length)
                throw new InvalidOperationException("player body renderer has no usable bind poses");

            var rendererToRoot = rigRoot.worldToLocalMatrix * body.transform.localToWorldMatrix;
            var restInRoot = new Dictionary<Transform, Matrix4x4>();
            for (int i = 0; i < bones.Length; i++)
                if (bones[i] != null) restInRoot[bones[i]] = rendererToRoot * bind[i].inverse;

            Matrix4x4 InRoot(Transform t) => restInRoot.TryGetValue(t, out var m) ? m : rigRoot.worldToLocalMatrix * t.localToWorldMatrix;

            var rest = new List<RestBone>();
            var seen = new HashSet<Transform>();
            foreach (var bone in bones)
            {
                for (var t = bone; t != null && t != rigRoot; t = t.parent)
                {
                    if (!seen.Add(t)) break;
                    var parentInRoot = t.parent == rigRoot || t.parent == null ? Matrix4x4.identity : InRoot(t.parent);
                    var local = parentInRoot.inverse * InRoot(t);
                    rest.Add(new RestBone
                    {
                        path = PathFrom(rigRoot, t),
                        position = local.GetColumn(3),
                        rotation = local.rotation,
                        scale = local.lossyScale,
                    });
                }
            }

            if (cached?.Proxy != null) UnityEngine.Object.Destroy(cached.Proxy.gameObject);
            var proxy = GameHumanoid.BuildProxy(rigRoot.name, rest, Holder);
            proxy.localPosition = Vector3.zero;
            proxy.localRotation = Quaternion.identity;
            GameHumanoid.ApplyTPose(proxy);
            var avatar = GameHumanoid.BuildAvatar(proxy);
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
                throw new InvalidOperationException("could not build a Humanoid avatar for the game rig");

            var rig = new GameRig { Proxy = proxy, Avatar = avatar };
            _rigs[rigRoot.name] = rig;
            Plugin.Log.LogInfo($"Built Humanoid avatar for rig '{rigRoot.name}' ({rest.Count} transforms).");
            return rig;
        }

        public static string PathFrom(Transform root, Transform t)
        {
            var parts = new List<string>();
            for (var x = t; x != null && x != root; x = x.parent) parts.Add(x.name);
            parts.Reverse();
            return string.Join("/", parts);
        }

        public static Transform RigRootOf(PlayerCosmeticsSwitcher sw)
        {
            var rootBone = sw.bodyRenderer != null ? sw.bodyRenderer.rootBone : null;
            if (rootBone == null && sw.bodyRenderer != null && sw.bodyRenderer.bones.Length > 0) rootBone = sw.bodyRenderer.bones[0];
            // Root -> Bones -> rig root
            var bonesNode = rootBone != null ? rootBone.parent : null;
            if (bonesNode != null && bonesNode.parent != null) return bonesNode.parent;
            return sw.transform;
        }
    }
}
