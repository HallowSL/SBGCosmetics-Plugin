// SBGRetargetCore.cs
// Shared between the SBGCosmetics plugin and the SBGCosmeticsSDK (Unity editor preview).
// Keep the two copies identical apart from the namespace line.
//
// Super Battle Golf's player rig is a *generic* 64-bone skeleton (Bones/Root/Spine1/...), its Animator has no Avatar.
// To put a Humanoid model on it we:
//   1. rebuild the game rig's rest pose as a hidden proxy skeleton (same names/paths as the live rig),
//   2. straighten the proxy's arms/legs into a T-pose (the game's rest is an A-pose with bent elbows),
//   3. build a Humanoid Avatar for it at runtime (AvatarBuilder),
//   4. every frame either copy the human pose in muscle space (Muscle) or copy bone rotations with
//      per-bone offsets measured in a shared neutral pose (FollowRig, keeps the model's own proportions).

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SBGCosmetics.Costume
{
    public enum RetargetMode { Muscle = 0, FollowRig = 1 }
    public enum CostumeScaleMode { Hips = 0, Head = 1, None = 2, Height = 3 }

    /// <summary>One transform of the game rig in its rest pose, path relative to the rig root ("Bones/Root/Spine1").</summary>
    public struct RestBone
    {
        public string path;
        public Vector3 position;
        public Quaternion rotation;
        public Vector3 scale;
    }

    public static class GameHumanoid
    {
        /// <summary>Height of the golfer to the top of the head (the chibi head ends around 1.8 m in the rest pose).</summary>
        public const float GolferHeight = 1.8f;

        /// <summary>Top of the model's geometry above its root, in the root's local units (skinned meshes are baked in their current pose).</summary>
        public static float MeasureHeight(Transform root)
        {
            float top = float.NegativeInfinity;
            var baked = new Mesh();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null)
                {
                    smr.BakeMesh(baked, true);
                    var verts = baked.vertices;
                    var m = root.worldToLocalMatrix * smr.transform.localToWorldMatrix;
                    for (int i = 0; i < verts.Length; i += 3) top = Mathf.Max(top, m.MultiplyPoint3x4(verts[i]).y);
                }
                else if (r is MeshRenderer)
                {
                    top = Mathf.Max(top, root.InverseTransformPoint(r.bounds.max).y);
                }
            }
            UnityEngine.Object.DestroyImmediate(baked);
            return float.IsNegativeInfinity(top) ? 0f : top;
        }

        /// <summary>Humanoid bone -> Super Battle Golf bone name. Game fingers have 4 joints; the 4th (tip) is unmapped.</summary>
        public static readonly KeyValuePair<HumanBodyBones, string>[] Map =
        {
            P(HumanBodyBones.Hips, "Root"),
            P(HumanBodyBones.Spine, "Spine1"),
            P(HumanBodyBones.Chest, "Spine2"),
            P(HumanBodyBones.UpperChest, "Chest"),
            P(HumanBodyBones.Neck, "Neck"),
            P(HumanBodyBones.Head, "Head"),

            P(HumanBodyBones.LeftShoulder, "L_Clav"),
            P(HumanBodyBones.LeftUpperArm, "L_Shoulder"),
            P(HumanBodyBones.LeftLowerArm, "L_Forearm"),
            P(HumanBodyBones.LeftHand, "L_Wrist"),
            P(HumanBodyBones.RightShoulder, "R_Clav"),
            P(HumanBodyBones.RightUpperArm, "R_Shoulder"),
            P(HumanBodyBones.RightLowerArm, "R_Forearm"),
            P(HumanBodyBones.RightHand, "R_Wrist"),

            P(HumanBodyBones.LeftUpperLeg, "L_Thigh"),
            P(HumanBodyBones.LeftLowerLeg, "L_Knee"),
            P(HumanBodyBones.LeftFoot, "L_Ankle"),
            P(HumanBodyBones.LeftToes, "L_Toe"),
            P(HumanBodyBones.RightUpperLeg, "R_Thigh"),
            P(HumanBodyBones.RightLowerLeg, "R_Knee"),
            P(HumanBodyBones.RightFoot, "R_Ankle"),
            P(HumanBodyBones.RightToes, "R_Toe"),

            P(HumanBodyBones.LeftThumbProximal, "L_Thumb1"), P(HumanBodyBones.LeftThumbIntermediate, "L_Thumb2"), P(HumanBodyBones.LeftThumbDistal, "L_Thumb3"),
            P(HumanBodyBones.LeftIndexProximal, "L_Index1"), P(HumanBodyBones.LeftIndexIntermediate, "L_Index2"), P(HumanBodyBones.LeftIndexDistal, "L_Index3"),
            P(HumanBodyBones.LeftMiddleProximal, "L_Middle1"), P(HumanBodyBones.LeftMiddleIntermediate, "L_Middle2"), P(HumanBodyBones.LeftMiddleDistal, "L_Middle3"),
            P(HumanBodyBones.LeftRingProximal, "L_Ring1"), P(HumanBodyBones.LeftRingIntermediate, "L_Ring2"), P(HumanBodyBones.LeftRingDistal, "L_Ring3"),
            P(HumanBodyBones.LeftLittleProximal, "L_Pinky1"), P(HumanBodyBones.LeftLittleIntermediate, "L_Pinky2"), P(HumanBodyBones.LeftLittleDistal, "L_Pinky3"),
            P(HumanBodyBones.RightThumbProximal, "R_Thumb1"), P(HumanBodyBones.RightThumbIntermediate, "R_Thumb2"), P(HumanBodyBones.RightThumbDistal, "R_Thumb3"),
            P(HumanBodyBones.RightIndexProximal, "R_Index1"), P(HumanBodyBones.RightIndexIntermediate, "R_Index2"), P(HumanBodyBones.RightIndexDistal, "R_Index3"),
            P(HumanBodyBones.RightMiddleProximal, "R_Middle1"), P(HumanBodyBones.RightMiddleIntermediate, "R_Middle2"), P(HumanBodyBones.RightMiddleDistal, "R_Middle3"),
            P(HumanBodyBones.RightRingProximal, "R_Ring1"), P(HumanBodyBones.RightRingIntermediate, "R_Ring2"), P(HumanBodyBones.RightRingDistal, "R_Ring3"),
            P(HumanBodyBones.RightLittleProximal, "R_Pinky1"), P(HumanBodyBones.RightLittleIntermediate, "R_Pinky2"), P(HumanBodyBones.RightLittleDistal, "R_Pinky3"),
        };

        private static KeyValuePair<HumanBodyBones, string> P(HumanBodyBones b, string n) => new KeyValuePair<HumanBodyBones, string>(b, n);

        public static string GameBoneFor(HumanBodyBones b)
        {
            foreach (var kv in Map) if (kv.Key == b) return kv.Value;
            return null;
        }

        /// <summary>Creates the rest-pose hierarchy under a new root. Paths are relative to the root ("Bones/Root").</summary>
        public static Transform BuildProxy(string rootName, IList<RestBone> bones, Transform parent)
        {
            var root = new GameObject(rootName).transform;
            if (parent != null) root.SetParent(parent, false);
            var byPath = new Dictionary<string, Transform> { [""] = root };
            foreach (var b in bones.OrderBy(b => b.path.Count(c => c == '/')))
            {
                if (string.IsNullOrEmpty(b.path) || byPath.ContainsKey(b.path)) continue;
                int slash = b.path.LastIndexOf('/');
                string parentPath = slash < 0 ? "" : b.path.Substring(0, slash);
                if (!byPath.TryGetValue(parentPath, out var p)) p = EnsurePath(byPath, parentPath, root);
                var t = new GameObject(slash < 0 ? b.path : b.path.Substring(slash + 1)).transform;
                t.SetParent(p, false);
                t.localPosition = b.position;
                t.localRotation = b.rotation;
                t.localScale = b.scale == Vector3.zero ? Vector3.one : b.scale;
                byPath[b.path] = t;
            }
            return root;
        }

        private static Transform EnsurePath(Dictionary<string, Transform> byPath, string path, Transform root)
        {
            if (byPath.TryGetValue(path, out var t)) return t;
            int slash = path.LastIndexOf('/');
            var parent = slash < 0 ? root : EnsurePath(byPath, path.Substring(0, slash), root);
            t = new GameObject(slash < 0 ? path : path.Substring(slash + 1)).transform;
            t.SetParent(parent, false);
            byPath[path] = t;
            return t;
        }

        public static Transform FindDeep(Transform root, string name)
        {
            if (root == null || string.IsNullOrEmpty(name)) return null;
            if (root.name == name) return root;
            // breadth first so the shallowest match wins
            var q = new Queue<Transform>();
            q.Enqueue(root);
            while (q.Count > 0)
            {
                var t = q.Dequeue();
                if (t.name == name) return t;
                for (int i = 0; i < t.childCount; i++) q.Enqueue(t.GetChild(i));
            }
            return null;
        }

        /// <summary>
        /// Straightens the proxy into a T-pose: arms along ±X (character's left is -X, the rig faces +Z),
        /// legs straight down. Unity's muscle space assumes the avatar's rest pose is a T-pose.
        /// </summary>
        public static void ApplyTPose(Transform proxyRoot)
        {
            foreach (var side in new[] { "L_", "R_" })
            {
                var dir = proxyRoot.TransformDirection(side == "L_" ? Vector3.left : Vector3.right);
                Align(proxyRoot, side + "Shoulder", side + "Forearm", dir);
                Align(proxyRoot, side + "Forearm", side + "Wrist", dir);
                Align(proxyRoot, side + "Wrist", side + "Middle1", dir);
                var down = proxyRoot.TransformDirection(Vector3.down);
                Align(proxyRoot, side + "Thigh", side + "Knee", down);
                Align(proxyRoot, side + "Knee", side + "Ankle", down);
            }
        }

        private static void Align(Transform root, string bone, string child, Vector3 targetDir)
        {
            var b = FindDeep(root, bone);
            var c = FindDeep(root, child);
            if (b == null || c == null) return;
            var cur = c.position - b.position;
            if (cur.sqrMagnitude < 1e-10f) return;
            b.rotation = Quaternion.FromToRotation(cur, targetDir) * b.rotation;
        }

        /// <summary>Builds a Humanoid Avatar for a (T-posed) proxy of the game rig.</summary>
        public static Avatar BuildAvatar(Transform proxyRoot)
        {
            var human = new List<HumanBone>();
            foreach (var kv in Map)
            {
                if (FindDeep(proxyRoot, kv.Value) == null) continue;
                var hb = new HumanBone { boneName = kv.Value, humanName = HumanTrait.BoneName[(int)kv.Key] };
                hb.limit.useDefaultValues = true;
                human.Add(hb);
            }

            var skeleton = new List<SkeletonBone>();
            void Add(Transform t)
            {
                skeleton.Add(new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale });
                for (int i = 0; i < t.childCount; i++) Add(t.GetChild(i));
            }
            Add(proxyRoot);

            var desc = new HumanDescription
            {
                human = human.ToArray(),
                skeleton = skeleton.ToArray(),
                upperArmTwist = 0.5f,
                lowerArmTwist = 0.5f,
                upperLegTwist = 0.5f,
                lowerLegTwist = 0.5f,
                armStretch = 0.05f,
                legStretch = 0.05f,
                feetSpacing = 0f,
                hasTranslationDoF = false,
            };
            var avatar = AvatarBuilder.BuildHumanAvatar(proxyRoot.gameObject, desc);
            avatar.name = "SBG_GameRig_" + proxyRoot.name;
            return avatar;
        }

        /// <summary>
        /// Rebuilds a costume model's Humanoid avatar from a T-pose: arms straight out to the sides, legs straight down,
        /// using the bone mapping of the model's own avatar. Unity builds imported avatars from the file's bind pose, and
        /// a model exported in an A-pose (or crouched) then retargets hunched and bow-legged. Same idea as Unity's
        /// "Enforce T-Pose", done automatically. The model's pose is restored afterwards; returns null if it can't be done.
        /// </summary>
        public static Avatar TPoseAvatar(Transform modelRoot, Avatar source)
        {
            if (modelRoot == null || source == null || !source.isHuman) return null;
            var hd = source.humanDescription;
            var byHuman = new Dictionary<string, Transform>();
            foreach (var hb in hd.human)
            {
                var t = FindDeep(modelRoot, hb.boneName);
                if (t != null) byHuman[hb.humanName] = t;
            }
            Transform B(HumanBodyBones b) => byHuman.TryGetValue(HumanTrait.BoneName[(int)b], out var t) ? t : null;
            var hips = B(HumanBodyBones.Hips);
            var head = B(HumanBodyBones.Head) ?? B(HumanBodyBones.Neck);
            var lArm = B(HumanBodyBones.LeftUpperArm);
            var rArm = B(HumanBodyBones.RightUpperArm);
            if (hips == null || head == null || lArm == null || rArm == null) return null;

            var all = modelRoot.GetComponentsInChildren<Transform>(true);
            var saved = new Quaternion[all.Length];
            for (int i = 0; i < all.Length; i++) saved[i] = all[i].localRotation;
            try
            {
                var up = (head.position - hips.position).normalized;
                var left = lArm.position - rArm.position;
                left = (left - Vector3.Dot(left, up) * up).normalized;
                if (left.sqrMagnitude < 0.5f) return null;

                void Aim(HumanBodyBones bone, HumanBodyBones child, Vector3 dir)
                {
                    var b = B(bone); var c = B(child);
                    if (b == null || c == null) return;
                    var cur = c.position - b.position;
                    if (cur.sqrMagnitude < 1e-12f) return;
                    b.rotation = Quaternion.FromToRotation(cur, dir) * b.rotation;
                }
                foreach (var side in new[] { 1, -1 })
                {
                    bool l = side > 0;
                    var dir = left * side;
                    Aim(l ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm, l ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm, dir);
                    Aim(l ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm, l ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand, dir);
                    var finger = B(l ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal) != null
                        ? (l ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal)
                        : (l ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
                    Aim(l ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand, finger, dir);
                    Aim(l ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg, l ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg, -up);
                    Aim(l ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg, l ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot, -up);
                }

                var skeleton = new List<SkeletonBone>();
                foreach (var t in all)
                    skeleton.Add(new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale });
                hd.skeleton = skeleton.ToArray();
                var avatar = AvatarBuilder.BuildHumanAvatar(modelRoot.gameObject, hd);
                if (avatar == null || !avatar.isValid || !avatar.isHuman) return null;
                avatar.name = source.name + " (T-pose)";
                return avatar;
            }
            catch { return null; }
            finally
            {
                for (int i = 0; i < all.Length; i++) if (all[i] != null) all[i].localRotation = saved[i];
            }
        }

        /// <summary>Maps humanoid bones of a model through its avatar's HumanDescription (works without an active Animator).</summary>
        public static Dictionary<HumanBodyBones, Transform> ModelBones(Transform modelRoot, Avatar avatar, Animator animator = null)
        {
            var result = new Dictionary<HumanBodyBones, Transform>();
            if (animator != null && animator.avatar == avatar && animator.isHuman)
            {
                for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
                {
                    Transform t = null;
                    try { t = animator.GetBoneTransform((HumanBodyBones)i); } catch { }
                    if (t != null) result[(HumanBodyBones)i] = t;
                }
                if (result.Count > 0) return result;
            }
            var names = HumanTrait.BoneName;
            foreach (var hb in avatar.humanDescription.human)
            {
                int idx = Array.IndexOf(names, hb.humanName);
                if (idx < 0 || idx >= (int)HumanBodyBones.LastBone) continue;
                var t = FindDeep(modelRoot, hb.boneName);
                if (t != null) result[(HumanBodyBones)idx] = t;
            }
            return result;
        }
    }

    /// <summary>Drives a Humanoid model from the live game rig. Create once per spawned costume; call Drive() each frame after animation.</summary>
    public sealed class CostumeRig : IDisposable
    {
        private struct Link
        {
            public HumanBodyBones bone;
            public Transform game;
            public Transform model;
            public Quaternion offset;
            public int depth;
        }

        public readonly RetargetMode Mode;
        public readonly float Scale;
        public readonly Transform GameRoot;
        public readonly Transform ModelRoot;

        private readonly HumanPoseHandler _gameHandler;
        private readonly HumanPoseHandler _modelHandler;
        private HumanPose _pose;
        private readonly List<Link> _links = new List<Link>();
        private readonly Dictionary<HumanBodyBones, Link> _byBone = new Dictionary<HumanBodyBones, Link>();
        private readonly Transform _gameHips, _modelHips;
        private readonly Link _hipsLink;
        private readonly float _hipsRatio;
        private readonly Vector3 _offset;
        private readonly float _baseSkeletonScale;
        private float _appliedSkeletonScale = 1f;

        // Skinned bones that hang off the rig beside the hips instead of under them (e.g. a "cog" bone carrying coat tails).
        // Nothing would move them, so they're pinned to the hips with their bind-pose offset.
        private struct Follower { public Transform bone; public Vector3 pos; public Quaternion rot; }
        private readonly List<Follower> _followers = new List<Follower>();

        /// <param name="gameRoot">Live rig root (the transform that has "Bones" as child).</param>
        /// <param name="gameAvatar">Avatar from <see cref="GameHumanoid.BuildAvatar"/>.</param>
        /// <param name="gameProxyRoot">The T-posed proxy the avatar was built from (used to measure the neutral pose).</param>
        /// <param name="modelRoot">Costume instance root (child of gameRoot, will be reset to identity).</param>
        public CostumeRig(Transform gameRoot, Avatar gameAvatar, Transform gameProxyRoot, Transform modelRoot, Avatar modelAvatar,
                          RetargetMode mode, CostumeScaleMode scaleMode, float scaleMultiplier, Vector3 offset, Animator modelAnimator = null)
        {
            Mode = mode;
            GameRoot = gameRoot;
            ModelRoot = modelRoot;
            _offset = offset;
            if (gameAvatar == null || !gameAvatar.isHuman) throw new ArgumentException("game avatar is not a valid humanoid");
            if (modelAvatar == null || !modelAvatar.isHuman) throw new ArgumentException("costume model has no valid Humanoid avatar");

            modelRoot.localPosition = Vector3.zero;
            modelRoot.localRotation = Quaternion.identity;
            modelRoot.localScale = Vector3.one;

            FindFollowers(modelRoot, GameHumanoid.ModelBones(modelRoot, modelAvatar, modelAnimator));

            _modelHandler = new HumanPoseHandler(modelAvatar, modelRoot);
            _pose = new HumanPose { muscles = new float[HumanTrait.MuscleCount] };

            // ---- neutral pose on both sides (all muscles 0, hips at 1 human-scale up)
            var neutral = new HumanPose { bodyPosition = Vector3.up, bodyRotation = Quaternion.identity, muscles = new float[HumanTrait.MuscleCount] };
            using (var proxyHandler = new HumanPoseHandler(gameAvatar, gameProxyRoot))
                proxyHandler.SetHumanPose(ref neutral);
            _modelHandler.SetHumanPose(ref neutral);

            var modelBones = GameHumanoid.ModelBones(modelRoot, modelAvatar, modelAnimator);
            float gHips = 0, gHead = 0, mHips = 0, mHead = 0;
            foreach (var kv in GameHumanoid.Map)
            {
                var proxyBone = GameHumanoid.FindDeep(gameProxyRoot, kv.Value);
                var liveBone = GameHumanoid.FindDeep(gameRoot.Find("Bones") ?? gameRoot, kv.Value);
                if (proxyBone == null || liveBone == null || !modelBones.TryGetValue(kv.Key, out var mb)) continue;

                var gRel = Quaternion.Inverse(gameProxyRoot.rotation) * proxyBone.rotation;
                var mRel = Quaternion.Inverse(modelRoot.rotation) * mb.rotation;
                var link = new Link { bone = kv.Key, game = liveBone, model = mb, offset = Quaternion.Inverse(gRel) * mRel, depth = Depth(mb, modelRoot) };
                _links.Add(link);
                _byBone[kv.Key] = link;

                if (kv.Key == HumanBodyBones.Hips)
                {
                    gHips = gameProxyRoot.InverseTransformPoint(proxyBone.position).y;
                    mHips = modelRoot.InverseTransformPoint(mb.position).y;
                }
                else if (kv.Key == HumanBodyBones.Head)
                {
                    gHead = gameProxyRoot.InverseTransformPoint(proxyBone.position).y;
                    mHead = modelRoot.InverseTransformPoint(mb.position).y;
                }
            }
            _links.Sort((a, b) => a.depth.CompareTo(b.depth));

            float s = 1f;
            if (scaleMode == CostumeScaleMode.Hips && mHips > 1e-4f && gHips > 1e-4f) s = gHips / mHips;
            else if (scaleMode == CostumeScaleMode.Head && mHead > 1e-4f && gHead > 1e-4f) s = gHead / mHead;
            else if (scaleMode == CostumeScaleMode.Height)
            {
                float h = GameHumanoid.MeasureHeight(modelRoot);
                if (h > 1e-3f) s = GameHumanoid.GolferHeight / h;
            }
            Scale = Mathf.Max(0.001f, s * (scaleMultiplier <= 0 ? 1f : scaleMultiplier));
            modelRoot.localScale = Vector3.one * Scale;
            modelRoot.localPosition = offset;

            if (_byBone.TryGetValue(HumanBodyBones.Hips, out var hips))
            {
                _gameHips = hips.game;
                _modelHips = hips.model;
                _hipsLink = hips;
                _hipsRatio = gHips > 1e-4f ? (mHips * Scale) / gHips : 1f;
            }
            _baseSkeletonScale = SkeletonScale();

            if (mode == RetargetMode.Muscle)
                _gameHandler = new HumanPoseHandler(gameAvatar, gameRoot);
        }

        private void FindFollowers(Transform modelRoot, Dictionary<HumanBodyBones, Transform> bones)
        {
            if (!bones.TryGetValue(HumanBodyBones.Hips, out var hips) || hips == null) return;
            var human = new HashSet<Transform>(bones.Values);
            var skinned = new HashSet<Transform>();
            foreach (var smr in modelRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                foreach (var b in smr.bones) if (b != null) skinned.Add(b);

            // walk up from the hips: siblings of each ancestor are outside the humanoid tree
            for (var anc = hips; anc != null && anc != modelRoot && anc.parent != null; anc = anc.parent)
            {
                foreach (Transform sib in anc.parent)
                {
                    if (sib == anc || human.Contains(sib) || !Drives(sib, skinned, human)) continue;
                    _followers.Add(new Follower
                    {
                        bone = sib,
                        pos = hips.InverseTransformPoint(sib.position),
                        rot = Quaternion.Inverse(hips.rotation) * sib.rotation
                    });
                }
            }
        }

        // true if the subtree holds skinned bones and no humanoid bones
        private static bool Drives(Transform t, HashSet<Transform> skinned, HashSet<Transform> human)
        {
            bool any = false;
            foreach (var c in t.GetComponentsInChildren<Transform>(true))
            {
                if (human.Contains(c)) return false;
                if (skinned.Contains(c)) any = true;
            }
            return any;
        }

        private void MoveFollowers()
        {
            if (_modelHips == null) return;
            for (int i = 0; i < _followers.Count; i++)
            {
                var f = _followers[i];
                if (f.bone == null) continue;
                f.bone.SetPositionAndRotation(_modelHips.TransformPoint(f.pos), _modelHips.rotation * f.rot);
            }
        }

        public int FollowerCount => _followers.Count;

        private static int Depth(Transform t, Transform root)
        {
            int d = 0;
            while (t != null && t != root) { d++; t = t.parent; }
            return d;
        }

        public int LinkCount => _links.Count;

        /// <summary>Model bone for a humanoid bone, plus the rotation offset that maps the game bone's frame onto it.</summary>
        public bool TryGetLink(HumanBodyBones bone, out Transform gameBone, out Transform modelBone, out Quaternion offset)
        {
            if (_byBone.TryGetValue(bone, out var l)) { gameBone = l.game; modelBone = l.model; offset = l.offset; return true; }
            gameBone = modelBone = null; offset = Quaternion.identity;
            return false;
        }

        /// <summary>
        /// Scale of the game skeleton relative to the rig root. Items like the Jumbo Burger resize the golfer by
        /// scaling a transform between the root and the hips, which the costume (a child of the root) doesn't inherit.
        /// </summary>
        private float SkeletonScale()
        {
            var p = _gameHips != null ? _gameHips.parent : null;
            if (p == null || GameRoot == null) return 1f;
            float root = GameRoot.lossyScale.y;
            return root > 1e-6f ? p.lossyScale.y / root : 1f;
        }

        private void FollowSkeletonScale()
        {
            if (_baseSkeletonScale <= 1e-6f) return;
            float k = SkeletonScale() / _baseSkeletonScale;
            if (Mathf.Abs(k - _appliedSkeletonScale) < 1e-4f) return;
            _appliedSkeletonScale = k;
            ModelRoot.localScale = Vector3.one * (Scale * k);
            ModelRoot.localPosition = _offset * k;
        }

        public void Drive()
        {
            if (ModelRoot == null || GameRoot == null) return;
            FollowSkeletonScale();
            if (Mode == RetargetMode.Muscle && _gameHandler != null)
            {
                _gameHandler.GetHumanPose(ref _pose);
                _modelHandler.SetHumanPose(ref _pose);
                // HumanPose body position/rotation are not reliably relative to the handler roots (they drift with the
                // rig's world position), so place the hips explicitly; the limbs keep their muscle-space pose.
                if (_hipsLink.game != null && _hipsLink.model != null)
                {
                    _hipsLink.model.rotation = _hipsLink.game.rotation * _hipsLink.offset;
                    var local = GameRoot.InverseTransformPoint(_hipsLink.game.position);
                    _hipsLink.model.position = GameRoot.TransformPoint(local * _hipsRatio + _offset * _appliedSkeletonScale);
                }
                MoveFollowers();
                return;
            }
            for (int i = 0; i < _links.Count; i++)
            {
                var l = _links[i];
                if (l.game == null || l.model == null) continue;
                l.model.rotation = l.game.rotation * l.offset;
            }
            if (_gameHips != null && _modelHips != null)
            {
                var local = GameRoot.InverseTransformPoint(_gameHips.position);
                _modelHips.position = GameRoot.TransformPoint(local * _hipsRatio + _offset * _appliedSkeletonScale);
            }
            MoveFollowers();
        }

        public void Dispose()
        {
            _gameHandler?.Dispose();
            _modelHandler?.Dispose();
        }
    }

    /// <summary>One jiggle setting: a bone and (optionally) everything below it. Values are 0..1 (SDK presets).</summary>
    public struct SpringBoneSettings
    {
        public string bone;
        public float stiffness;    // how hard it springs back to its rest shape
        public float damping;      // how quickly the wobble dies down (low = bouncy)
        public float gravity;      // downward pull
        public float maxAngle;     // degrees away from rest (0 = unlimited)
        public float inertia;      // 0 = carried with the body, 1 = full world-space lag
        public bool includeChildren;
    }

    /// <summary>
    /// Spring bones for costume parts the golfer's animation doesn't drive (tails, ears, hair, cloth): a Verlet tip per bone,
    /// length-constrained, solved from the bone's rest rotation every step so it never drifts. Fixed 60 Hz steps (same feel
    /// at any frame rate); a bone that jumps more than half a metre in one frame resets (teleports). Same model as the
    /// HANDS OVER SDK's jiggle, so presets carry over.
    /// </summary>
    public sealed class SpringBones
    {
        private const float Step = 1f / 60f;
        private const int MaxSteps = 4;

        private sealed class Joint
        {
            public Transform t;
            public Quaternion restLocal;
            public Vector3 tip;          // child offset in the bone's own space at rest
            public float s, d, g, maxAngle, carry;
            public Vector3 cur, prev, lastPos;
            public bool init;
        }

        private readonly List<Joint> _joints = new List<Joint>();
        private float _acc;

        public int Count => _joints.Count;

        /// <param name="excluded">Bones driven by the retarget (humanoid bones); never jiggled.</param>
        public SpringBones(Transform modelRoot, IEnumerable<SpringBoneSettings> settings, ICollection<Transform> excluded = null)
        {
            var seen = new HashSet<Transform>();
            foreach (var s in settings)
            {
                if (string.IsNullOrEmpty(s.bone)) continue;
                var start = GameHumanoid.FindDeep(modelRoot, s.bone);
                if (start != null) Add(start, s, seen, excluded);
            }
        }

        private void Add(Transform t, SpringBoneSettings s, HashSet<Transform> seen, ICollection<Transform> excluded)
        {
            if (t == null || !seen.Add(t)) return;
            // a body bone ends the chain: never jiggle it or anything under it (legs under a 'hip' helper, …)
            if (excluded != null && excluded.Contains(t)) return;
            {
                Vector3 tip;
                if (t.childCount > 0) tip = t.GetChild(0).localPosition;
                else tip = Quaternion.Inverse(t.localRotation) * t.localPosition * 0.5f; // leaf: guess half the parent bone, same direction
                if (tip.sqrMagnitude > 1e-12f)
                    _joints.Add(new Joint
                    {
                        t = t, restLocal = t.localRotation, tip = tip,
                        s = Mathf.Lerp(0.01f, 0.5f, Mathf.Clamp01(s.stiffness)),
                        d = Mathf.Lerp(0.02f, 0.6f, Mathf.Clamp01(s.damping)),
                        g = Mathf.Clamp01(s.gravity),
                        maxAngle = s.maxAngle > 0f ? Mathf.Clamp(s.maxAngle, 1f, 180f) : 180f,
                        carry = 1f - Mathf.Clamp01(s.inertia),
                    });
            }
            if (s.includeChildren)
                for (int i = 0; i < t.childCount; i++) Add(t.GetChild(i), s, seen, excluded);
        }

        /// <summary>Back to the rest shape (spawn, teleport).</summary>
        public void Reset()
        {
            foreach (var j in _joints) { j.init = false; if (j.t != null) j.t.localRotation = j.restLocal; }
            _acc = 0f;
        }

        /// <summary>Call once per frame after the costume has been posed.</summary>
        public void Update(float dt)
        {
            if (_joints.Count == 0) return;
            _acc += Mathf.Clamp(dt, 0f, 0.1f);
            int n = 0;
            while (_acc >= Step && n < MaxSteps) { Tick(true); _acc -= Step; n++; }
            if (n == MaxSteps) _acc = 0f;
            if (n == 0) Tick(false);
        }

        /// <summary>Keeps the tip at bone length and within maxAngle of the rest direction.</summary>
        private static Vector3 Constrain(Vector3 tip, Vector3 pos, Vector3 restOff, float len, float maxAngle, Vector3 restTip)
        {
            var dir = tip - pos;
            if (dir.sqrMagnitude < 1e-12f) return restTip;
            if (maxAngle < 180f && Vector3.Angle(restOff, dir) > maxAngle)
                dir = Vector3.RotateTowards(restOff, dir, maxAngle * Mathf.Deg2Rad, 0f);
            return pos + dir.normalized * len;
        }

        private void Tick(bool integrate)
        {
            foreach (var j in _joints) // parents first (added depth-first)
            {
                var t = j.t;
                if (t == null) continue;
                var p = t.parent;
                var restRot = (p != null ? p.rotation : Quaternion.identity) * j.restLocal;
                var pos = t.position;
                var restOff = restRot * Vector3.Scale(j.tip, t.lossyScale);
                float len = restOff.magnitude;
                if (len < 1e-6f) continue;
                var restTip = pos + restOff;
                float jump = 0.5f * Mathf.Max(1f, t.lossyScale.y);

                if (!j.init || (pos - j.lastPos).sqrMagnitude > jump * jump) { j.cur = j.prev = restTip; j.init = true; j.lastPos = pos; }
                // carry part of the body's own movement along, so running/jumping doesn't whip everything around
                var moved = (pos - j.lastPos) * j.carry;
                j.cur += moved;
                j.prev += moved;
                j.lastPos = pos;

                if (integrate)
                {
                    var vel = (j.cur - j.prev) * (1f - j.d);
                    // gravity as a droop amount: balances the spring at about gravity × bone length below rest
                    // (0.3 ≈ 17°), whatever the stiffness, so it's actually visible
                    var next = j.cur + vel + (restTip - j.cur) * j.s + Vector3.down * (j.g * j.s * len);
                    j.prev = j.cur;
                    j.cur = Constrain(next, pos, restOff, len, j.maxAngle, restTip);
                }
                else j.cur = Constrain(j.cur, pos, restOff, len, j.maxAngle, restTip);
                t.rotation = Quaternion.FromToRotation(restOff, j.cur - pos) * restRot;
            }
        }
    }
}
