using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SBGCosmetics.Core;
using UnityEngine;

namespace SBGCosmetics.Costume
{
    /// <summary>
    /// Lives on every PlayerCosmeticsSwitcher (players, the customization preview). Watches the body slot: when it holds a
    /// costume key, spawns the costume's Humanoid model under the rig, hides the golfer and drives the model from the rig.
    /// The body slot is a client-authoritative SyncVar in the game, so every modded client sees the same costume.
    /// </summary>
    public sealed class CostumeController : MonoBehaviour
    {
        private static readonly AccessTools.FieldRef<PlayerCosmeticsSwitcher, Mesh> BodyDefaultMesh =
            AccessTools.FieldRefAccess<PlayerCosmeticsSwitcher, Mesh>("bodyDefaultMesh");
        private static readonly AccessTools.FieldRef<PlayerCosmeticsSwitcher, Material> BodyDefaultMaterial =
            AccessTools.FieldRefAccess<PlayerCosmeticsSwitcher, Material>("bodyDefaultMaterial");

        private PlayerCosmeticsSwitcher _sw;
        private Transform _rigRoot;
        private string _key;
        private CustomCosmetic _costume;
        private GameObject _instance;
        private CostumeRig _rig;
        private static readonly Dictionary<string, Avatar> TPoseCache = new Dictionary<string, Avatar>();
        private SpringBones _jiggle;
        private CostumeSkinColors _skin;
        private readonly HashSet<Renderer> _own = new HashSet<Renderer>();
        private readonly Dictionary<Renderer, bool> _hidden = new Dictionary<Renderer, bool>();
        private float _nextScan;

        private sealed class Held
        {
            public Vector3 frameLocalPos;    // the anchor's animated local pose this frame, captured before moving it
            public Quaternion frameLocalRot;
            public bool captured;
            public Transform tool;
            public Vector3 localPos;
            public Quaternion localRot;
            public HumanBodyBones hand;
            public Quaternion extra;
            public bool followHandRotation;
            public Vector3 offset;           // extra position offset in the hand frame (metres, golfer scale)
            public HumanBodyBones[] fingers; // to measure hand size
        }
        private readonly List<Held> _held = new List<Held>();
        private bool _heldMoved;

        public bool HasCostume => _instance != null;
        public bool HeldItemsMoved => _heldMoved;
        public CustomCosmetic Costume => _costume;
        public GameObject Instance => _instance;

        /// <summary>The customization menu's preview golfer.</summary>
        internal static CostumeController Preview;
        public PlayerCosmeticsSwitcher Switcher => _sw;

        public void Init(PlayerCosmeticsSwitcher sw)
        {
            _sw = sw;
            if (sw.isCharacterPreview) Preview = this;
            _rigRoot = CostumeSystem.RigRootOf(sw);
        }

        private void LateUpdate()
        {
            if (_sw == null) return;
            string key = null;
            try { key = _sw.CurrentBodyRuntimeKey?.metadataKey; } catch { }
            if (key == _key) return;
            _key = key;
            CosmeticRegistry.ByGuid.TryGetValue(key ?? "", out var c);
            if (c != null && c.IsCostume && Plugin.CfgCostumesEnabled.Value) Spawn(c);
            else Despawn();
        }

        private void OnDisable() => CostumeSystem.Active.Remove(this);
        private void OnEnable()
        {
            if (_instance != null) CostumeSystem.Active.Add(this);
            if (_sw != null && _sw.isCharacterPreview) Preview = this;
        }
        private void OnDestroy() => Despawn();

        // ---------------------------------------------------------------------------------------------- spawn
        private void Spawn(CustomCosmetic c)
        {
            if (_costume == c && _instance != null) return;
            Despawn();
            if (c.Prefab == null) return;
            try
            {
                var rig = CostumeSystem.GetRig(_sw, _rigRoot);
                var cm = c.Manifest.Costume ?? new API.CostumeManifest();

                _instance = Instantiate(c.Prefab, _rigRoot, false);
                _instance.name = "SBGCostume_" + c.Id;
                _instance.transform.localPosition = Vector3.zero;
                _instance.transform.localRotation = Quaternion.identity;
                _instance.transform.localScale = Vector3.one;

                var animator = _instance.GetComponentsInChildren<Animator>(true).FirstOrDefault(a => a.avatar != null && a.avatar.isHuman);
                if (animator == null) throw new InvalidOperationException("the costume prefab has no Animator with a Humanoid avatar");
                var avatar = animator.avatar;
                if (cm.AutoTPose)
                {
                    // A-posed / crouched exports retarget hunched: rebuild the avatar from a T-pose (cached per costume)
                    if (!TPoseCache.TryGetValue(c.Id, out var tposed))
                    {
                        tposed = GameHumanoid.TPoseAvatar(animator.transform, avatar);
                        TPoseCache[c.Id] = tposed;
                        Plugin.Log.LogInfo(tposed != null ? $"Costume '{c.Id}': built a T-pose avatar." : $"Costume '{c.Id}': couldn't T-pose the avatar; using the model's own.");
                    }
                    if (tposed != null) avatar = tposed;
                }
                animator.enabled = false; // the rig drives the bones
                foreach (var other in _instance.GetComponentsInChildren<Animator>(true)) other.enabled = false;

                // match layers & rendering layers so the costume shows in every camera that shows the golfer
                int layer = _sw.bodyRenderer != null ? _sw.bodyRenderer.gameObject.layer : _rigRoot.gameObject.layer;
                foreach (var t in _instance.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
                _own.Clear();
                foreach (var r in _instance.GetComponentsInChildren<Renderer>(true))
                {
                    _own.Add(r);
                    if (_sw.bodyRenderer != null) r.renderingLayerMask = _sw.bodyRenderer.renderingLayerMask;
                    if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
                }

                Enum.TryParse(cm.Mode ?? "Muscle", true, out RetargetMode mode);
                var scaleName = string.IsNullOrWhiteSpace(Plugin.CfgScaleModeOverride.Value) ? (cm.ScaleMode ?? "Height") : Plugin.CfgScaleModeOverride.Value;
                if (!Enum.TryParse(scaleName.Trim(), true, out CostumeScaleMode scaleMode)) scaleMode = CostumeScaleMode.Height;
                var offset = cm.Offset != null && cm.Offset.Length >= 3 ? new Vector3(cm.Offset[0], cm.Offset[1], cm.Offset[2]) : Vector3.zero;
                _rig = new CostumeRig(_rigRoot, rig.Avatar, rig.Proxy, animator.transform, avatar, mode, scaleMode,
                                      cm.Scale * Plugin.CfgCostumeScale.Value, offset, animator);
                _costume = c;

                SetupHeld(cm);
                SetupJiggle(cm, animator, avatar);
                _skin = new CostumeSkinColors(_sw, c, _instance);
                _skin.Update(true);
                HideGolfer(true);
                try { _sw.ApplyActiveRenderFeaturesToChildren(_instance); } catch { }
                CostumeSystem.Active.Add(this);
                _rig.Drive();
                Plugin.Log.LogInfo($"Costume '{c.DisplayName}' on {_rigRoot.name} ({mode}, {scaleMode} scale {_rig.Scale:0.###}, {_rig.LinkCount} bones, {_rig.FollowerCount} loose bones pinned to hips, layer {LayerMask.LayerToName(layer)}).");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Costume '{c.Id}' failed: {e.Message}");
                Fail();
            }
        }

        /// <summary>Removes the costume and gives the golfer back their default body so nobody turns invisible.</summary>
        public void Fail()
        {
            Despawn();
            if (_sw != null && _sw.bodyRenderer != null && BodyDefaultMesh(_sw) != null)
            {
                _sw.bodyRenderer.sharedMesh = BodyDefaultMesh(_sw);
                if (BodyDefaultMaterial(_sw) != null) _sw.bodyRenderer.sharedMaterial = BodyDefaultMaterial(_sw);
            }
        }

        private void Despawn()
        {
            CostumeSystem.Active.Remove(this);
            RestoreHeldItems();
            _held.Clear();
            HideGolfer(false);
            _rig?.Dispose();
            _rig = null;
            _jiggle = null;
            _skin?.Dispose();
            _skin = null;
            if (_instance != null) Destroy(_instance);
            _instance = null;
            _costume = null;
            _own.Clear();
        }

        // ---------------------------------------------------------------------------------------------- per frame
        internal void Drive()
        {
            if (_instance == null || _rig == null) return;
            _rig.Drive();
            _jiggle?.Update(Time.deltaTime);
            _skin?.Update();
            MoveHeldItems();
            if (Time.unscaledTime >= _nextScan) { _nextScan = Time.unscaledTime + 0.5f; ScanGolferRenderers(); }
            foreach (var r in _hidden.Keys) if (r != null) r.forceRenderingOff = true; // the game re-enables them in ApplyActiveRenderFeatures
            if (Plugin.CfgCostumeDebug.Value && Time.unscaledTime >= _nextDebug) { _nextDebug = Time.unscaledTime + 3f; LogDebugState(); }
        }

        private float _nextDebug;

        private void LogDebugState()
        {
            var cam = Camera.main;
            foreach (var r in _own)
            {
                if (r == null) continue;
                var b = r.bounds;
                Plugin.Log.LogInfo($"[CostumeDebug] {_rigRoot.name}/{r.name}: active={r.gameObject.activeInHierarchy} enabled={r.enabled} forceOff={r.forceRenderingOff} " +
                    $"layer={LayerMask.LayerToName(r.gameObject.layer)} visibleToCamera={(cam != null && (cam.cullingMask & (1 << r.gameObject.layer)) != 0)} " +
                    $"isVisible={r.isVisible} bounds={b.center:F2} size={b.size:F2} camDist={(cam != null ? Vector3.Distance(cam.transform.position, b.center).ToString("0.00") : "-")} " +
                    $"mats={string.Join(",", r.sharedMaterials.Select(m => m == null ? "null" : m.shader.name))}");
            }
        }

        // ---------------------------------------------------------------------------------------------- hiding
        private void HideGolfer(bool hide)
        {
            if (hide) { ScanGolferRenderers(); return; }
            foreach (var kv in _hidden) if (kv.Key != null) kv.Key.forceRenderingOff = kv.Value;
            _hidden.Clear();
            try { _sw?.UpdateVisibilityAndActiveRenderFeatures(); } catch { }
        }

        private void ScanGolferRenderers()
        {
            var roots = new List<Transform>();
            var geometry = _rigRoot.Find("Geometry");
            if (geometry != null) roots.Add(geometry);
            if (_sw.headRoot != null) roots.Add(_sw.headRoot);
            foreach (var r in new Renderer[] { _sw.bodyRenderer, _sw.shoesRenderer, _sw.headRenderer, _sw.mouthRenderer })
                if (r != null) roots.Add(r.transform);
            var cm = _costume?.Manifest.Costume;
            if (cm != null && !cm.ShowClub)
            {
                if (_sw.rightHand != null) roots.Add(_sw.rightHand.transform);
                if (_sw.leftHand != null) roots.Add(_sw.leftHand.transform);
            }
            foreach (var root in roots)
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                    if (!_own.Contains(r) && !_hidden.ContainsKey(r) && !IsInCostume(r.transform))
                        _hidden[r] = r.forceRenderingOff;
        }

        private bool IsInCostume(Transform t) => _instance != null && t.IsChildOf(_instance.transform);

        // ---------------------------------------------------------------------------------------------- jiggle
        private void SetupJiggle(API.CostumeManifest cm, Animator animator, Avatar avatar)
        {
            _jiggle = null;
            if (cm.JiggleBones == null || cm.JiggleBones.Count == 0) return;
            // humanoid bones are driven by the retarget every frame; never let the springs fight it
            var human = new HashSet<Transform>();
            foreach (HumanBodyBones b in Enum.GetValues(typeof(HumanBodyBones)))
            {
                if (b == HumanBodyBones.LastBone) continue;
                var t = animator != null && animator.isHuman ? animator.GetBoneTransform(b) : null;
                if (t != null) human.Add(t);
            }
            var settings = cm.JiggleBones.Where(j => j != null && !string.IsNullOrWhiteSpace(j.Bone)).Select(j => new SpringBoneSettings
            {
                bone = j.Bone, stiffness = j.Stiffness, damping = j.Damping, gravity = j.Gravity, includeChildren = j.IncludeChildren,
                maxAngle = j.MaxAngle, inertia = j.Inertia,
            });
            _jiggle = new SpringBones(_instance.transform, settings, human);
            if (_jiggle.Count == 0) { Plugin.Log.LogWarning($"Costume '{_costume?.Id}': no jiggle bones found."); _jiggle = null; return; }
            _jiggle.Reset();
            Plugin.Log.LogInfo($"Costume jiggle: {_jiggle.Count} bones.");
        }

        // ---------------------------------------------------------------------------------------------- held items
        private void SetupHeld(API.CostumeManifest cm)
        {
            _held.Clear();
            if (!cm.HeldItemsFollowHands || !Plugin.CfgHeldItemsFollowHands.Value) return;
            void Add(Component c, HumanBodyBones hand, float[] euler)
            {
                if (c == null) return;
                var extra = euler != null && euler.Length >= 3 ? Quaternion.Euler(euler[0], euler[1], euler[2]) : Quaternion.identity;
                bool handRot = string.Equals(cm.HeldItemRotation, "Hand", StringComparison.OrdinalIgnoreCase);
                var off = hand == HumanBodyBones.RightHand ? cm.RightHandOffset : cm.LeftHandOffset;
                var fingers = hand == HumanBodyBones.RightHand
                    ? new[] { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightIndexProximal, HumanBodyBones.RightRingProximal, HumanBodyBones.RightLittleProximal }
                    : new[] { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftLittleProximal };
                _held.Add(new Held
                {
                    tool = c.transform, localPos = c.transform.localPosition, localRot = c.transform.localRotation, hand = hand, extra = extra,
                    followHandRotation = handRot, fingers = fingers,
                    offset = off != null && off.Length >= 3 ? new Vector3(off[0], off[1], off[2]) : Vector3.zero,
                });
            }
            Add(_sw.rightHand, HumanBodyBones.RightHand, cm.RightHandRotation);
            Add(_sw.leftHand, HumanBodyBones.LeftHand, cm.LeftHandRotation);
        }

        private void MoveHeldItems()
        {
            if (_held.Count == 0) return;
            foreach (var h in _held)
            {
                if (h.tool == null || !_rig.TryGetLink(h.hand, out var gameHand, out var modelHand, out var offset)) continue;
                if (h.tool.parent == null) continue;
                // remember the anchor's animated pose this frame (the game animates it per item: the freeze bomb's throw
                // pose differs from idle), so the restore puts back exactly what the game had, not a stale setup value
                if (!_heldMoved || !h.captured) // never capture our own moved pose
                {
                    h.frameLocalPos = h.tool.localPosition;
                    h.frameLocalRot = h.tool.localRotation;
                    h.captured = true;
                }
                // Game: the game hand's own rotation (matches the golfer's animation whatever the model's hand bones do);
                // Hand: the game hand's frame carried by the model hand
                var frame = h.followHandRotation ? modelHand.rotation * Quaternion.Inverse(offset) : gameHand.rotation;
                var parentScale = h.tool.parent.lossyScale;
                // the grip sits further from the wrist on big hands: scale the game's wrist→grip offset by hand size
                float k = HandScale(h, gameHand, modelHand);
                h.tool.position = modelHand.position + frame * (Vector3.Scale(h.frameLocalPos, parentScale) * k + Vector3.Scale(h.offset, parentScale));
                h.tool.rotation = frame * h.frameLocalRot * h.extra;
            }
            _heldMoved = true;
        }

        /// <summary>Model hand length / game hand length (wrist to first finger joint), clamped; 1 when it can't be measured.</summary>
        private float HandScale(Held h, Transform gameHand, Transform modelHand)
        {
            if (h.fingers == null) return 1f;
            foreach (var f in h.fingers)
            {
                if (!_rig.TryGetLink(f, out var gameFinger, out var modelFinger, out _)) continue;
                float g = (gameFinger.position - gameHand.position).magnitude;
                float m = (modelFinger.position - modelHand.position).magnitude;
                if (g > 1e-4f && m > 1e-4f) return Mathf.Clamp(m / g, 0.5f, 4f);
            }
            return 1f;
        }

        /// <summary>Puts held-item anchors back before the game's Update so gameplay code sees the normal rig.</summary>
        internal void RestoreHeldItems()
        {
            if (!_heldMoved) return;
            foreach (var h in _held)
            {
                if (h.tool == null || !h.captured) continue;
                h.tool.localPosition = h.frameLocalPos;
                h.tool.localRotation = h.frameLocalRot;
            }
            _heldMoved = false;
        }
    }
}
