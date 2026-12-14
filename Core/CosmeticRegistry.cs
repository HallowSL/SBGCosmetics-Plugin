using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json;
using SBGCosmetics.API;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace SBGCosmetics.Core
{
    /// <summary>Loads .sbgcos bundles, builds real PlayerCosmeticsMetadata for each cosmetic, and resolves Addressables keys.</summary>
    public static class CosmeticRegistry
    {
        public const string BundleExtension = ".sbgcos";

        public static readonly List<CustomCosmetic> All = new List<CustomCosmetic>();
        public static readonly Dictionary<string, CustomCosmetic> ById = new Dictionary<string, CustomCosmetic>(StringComparer.OrdinalIgnoreCase);
        public static readonly Dictionary<string, CustomCosmetic> ByGuid = new Dictionary<string, CustomCosmetic>();
        public static readonly Dictionary<string, CustomCosmetic> ByModelKey = new Dictionary<string, CustomCosmetic>();
        public static readonly Dictionary<string, CustomCosmetic> KeyedOwner = new Dictionary<string, CustomCosmetic>();
        private static readonly HashSet<PlayerCosmeticsMetadata> _metadata = new HashSet<PlayerCosmeticsMetadata>();
        private static readonly List<AssetBundle> _bundles = new List<AssetBundle>();

        private static Transform _templateHolder;

        private static readonly AccessTools.FieldRef<PlayerCosmeticsMetadata, string> PersistentGuidRef =
            AccessTools.FieldRefAccess<PlayerCosmeticsMetadata, string>("persistentGuid");
        private static readonly AccessTools.FieldRef<PlayerCosmeticFaceFeature, PlayerCosmeticFaceFeature.Flags> FaceFlagsRef =
            AccessTools.FieldRefAccess<PlayerCosmeticFaceFeature, PlayerCosmeticFaceFeature.Flags>("features");

        public static event Action<CustomCosmetic> Registered;

        public static bool IsCustom(PlayerCosmeticsMetadata m) => m != null && _metadata.Contains(m);
        public static bool IsCustomKey(string metadataKey) => metadataKey != null && ByGuid.ContainsKey(metadataKey);

        public static bool TryGetByMetadata(PlayerCosmeticsMetadata m, out CustomCosmetic c)
        {
            c = null;
            if (m == null) return false;
            var guid = PersistentGuidRef(m);
            return guid != null && ByGuid.TryGetValue(guid, out c) && c.Metadata == m;
        }

        public static Transform TemplateHolder
        {
            get
            {
                if (_templateHolder == null)
                {
                    var go = new GameObject("SBGCosmetics_Templates");
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    go.hideFlags = HideFlags.HideAndDontSave;
                    go.SetActive(false);
                    _templateHolder = go.transform;
                }
                return _templateHolder;
            }
        }

        // ------------------------------------------------------------------------------------- loading
        public static void ScanFolders(IEnumerable<string> folders)
        {
            var files = new List<string>();
            foreach (var f in folders.Where(f => !string.IsNullOrWhiteSpace(f) && Directory.Exists(f)).Distinct())
                files.AddRange(Directory.EnumerateFiles(f, "*" + BundleExtension, SearchOption.AllDirectories));
            foreach (var file in files.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                LoadBundle(file);
            Plugin.Log.LogInfo($"Loaded {All.Count} custom cosmetic(s) from {files.Count} bundle(s).");
        }

        public static int LoadBundle(string path)
        {
            AssetBundle bundle;
            try { bundle = AssetBundle.LoadFromFile(path); }
            catch (Exception e) { Plugin.Log.LogError($"{Path.GetFileName(path)}: {e.Message}"); return 0; }
            if (bundle == null)
            {
                Plugin.Log.LogError($"{Path.GetFileName(path)}: not an AssetBundle, built for another Unity version, or already loaded.");
                return 0;
            }
            _bundles.Add(bundle);

            int count = 0;
            foreach (var text in bundle.LoadAllAssets<TextAsset>())
            {
                if (text == null || !text.name.EndsWith(BundleExtension, StringComparison.OrdinalIgnoreCase)) continue;
                CosmeticManifest manifest;
                try { manifest = JsonConvert.DeserializeObject<CosmeticManifest>(text.text); }
                catch (Exception e) { Plugin.Log.LogError($"{Path.GetFileName(path)}/{text.name}: bad manifest ({e.Message})"); continue; }
                try
                {
                    if (Register(manifest, bundle, path) != null) count++;
                }
                catch (Exception e) { Plugin.Log.LogError($"{Path.GetFileName(path)}/{manifest?.Id}: {e}"); }
            }
            if (count == 0) Plugin.Log.LogWarning($"{Path.GetFileName(path)} contains no cosmetic manifests.");
            return count;
        }

        public static CustomCosmetic Register(CosmeticManifest m, AssetBundle bundle, string source)
        {
            if (m == null || string.IsNullOrWhiteSpace(m.Id)) { Plugin.Log.LogError($"{source}: manifest without id."); return null; }
            if (m.Format > CosmeticManifest.CurrentFormat)
                Plugin.Log.LogWarning($"{m.Id}: manifest format {m.Format} is newer than this plugin understands ({CosmeticManifest.CurrentFormat}). Update SBGCosmetics.");
            if (ById.ContainsKey(m.Id)) { Plugin.Log.LogWarning($"{m.Id}: duplicate id, skipped ({source})."); return null; }
            if (!CustomCosmetic.TryParseCategory(m.Category, out var category)) { Plugin.Log.LogError($"{m.Id}: unknown category '{m.Category}'."); return null; }

            var c = new CustomCosmetic
            {
                Manifest = m,
                Bundle = bundle,
                SourceFile = source,
                Category = category,
                PersistentGuid = CustomCosmetic.Key("sbgcos", m.Id),
                ModelKey = CustomCosmetic.Key("sbgcos-model", m.Id),
            };

            // ---- assets
            c.Icon = LoadSprite(bundle, m.Icon);
            if (c.Icon == null)
            {
                Plugin.Log.LogWarning($"{m.Id}: no icon in the bundle (use 'Render Icon' in the SDK).");
                if (category == CosmeticCategory.Costume) c.Icon = GeneratedIcons.Costume;
            }
            if (!CustomCosmetic.IsFaceFeature(category))
            {
                c.Prefab = Load<GameObject>(bundle, m.Prefab);
                if (c.Prefab == null) { Plugin.Log.LogError($"{m.Id}: prefab '{m.Prefab}' not found in bundle."); return null; }
            }
            else
            {
                var tex = Load<Texture2D>(bundle, m.Texture);
                if (tex == null) { Plugin.Log.LogError($"{m.Id}: face texture '{m.Texture}' not found."); return null; }
                var ff = ScriptableObject.CreateInstance<PlayerCosmeticFaceFeature>();
                ff.name = "SBG_" + m.Id;
                ff.hideFlags = HideFlags.DontUnloadUnusedAsset;
                ff.texture = tex;
                ff.mask = Load<Texture2D>(bundle, m.Mask);
                FaceFlagsRef(ff) = (PlayerCosmeticFaceFeature.Flags)m.FaceFlags;
                c.ModelAsset = ff;
            }

            // ---- metadata (a real game ScriptableObject)
            var md = ScriptableObject.CreateInstance<PlayerCosmeticsMetadata>();
            md.name = m.DisplayName ?? m.Id;
            md.hideFlags = HideFlags.DontUnloadUnusedAsset;
            md.model = new AssetReference(c.ModelKey);
            md.category = CustomCosmetic.ToGame(category);
            md.icon = c.Icon;
            md.cost = Plugin.CfgUseCredits.Value ? Math.Max(0, m.Cost) : 0;
            md.allowedTeams = ParseTeams(m.Teams);
            md.allowedInFreeForAll = m.AllowedInFreeForAll;
            // The menu only registers a tooltip for cosmetics with a credit line; a non-empty credit makes it call the
            // tooltip code our patch replaces with name / description / author.
            md.externalIpCredit = !string.IsNullOrWhiteSpace(m.Credit) ? m.Credit
                : Plugin.CfgTooltips.Value ? (string.IsNullOrWhiteSpace(m.Author) ? (m.DisplayName ?? m.Id) : m.Author) : "";
            md.unlockedByAchievment = false;
            md.allowedCosmetics = ParseSlots(m.AllowedCosmetics, PlayerCosmeticObject.ModelSlot.Head | PlayerCosmeticObject.ModelSlot.Hair |
                PlayerCosmeticObject.ModelSlot.Hat | PlayerCosmeticObject.ModelSlot.Face | PlayerCosmeticObject.ModelSlot.Ears | PlayerCosmeticObject.ModelSlot.FaceLower);
            PersistentGuidRef(md) = c.PersistentGuid;

            var variations = new List<PlayerCosmeticsMetadata.Variation>();
            for (int i = 0; i < (m.Variations?.Count ?? 0); i++)
            {
                var v = m.Variations[i];
                var gv = new PlayerCosmeticsMetadata.Variation
                {
                    materialIndex = v.MaterialIndex,
                    menuColor = Col(v.MenuColor, Color.white),
                    // an all-zero tint is an uninitialised SDK list entry, not a request for black
                    tintColor = v.Tint != null && v.Tint.All(x => x == 0f) ? Color.white : Col(v.Tint, Color.white),
                    emissiveColor = Col(v.Emissive, Color.black),
                    allowedTeams = ParseTeams(v.Teams),
                    allowedInFreeForAll = v.AllowedInFreeForAll,
                    overrideParticleSystemColor = false,
                    textureOverride = new AssetReferenceTexture2D(KeyTexture(c, bundle, v.Texture, $"v{i}")),
                    emissiveOverride = new AssetReferenceTexture2D(KeyTexture(c, bundle, v.EmissiveTexture, $"v{i}e")),
                };
                variations.Add(gv);

                var extras = new List<KeyValuePair<string, Texture2D>>();
                foreach (var x in v.OtherMaterials ?? new List<VariationTextureManifest>())
                {
                    if (x == null || string.IsNullOrWhiteSpace(x.Material) || string.IsNullOrWhiteSpace(x.Texture)) continue;
                    var tex = Load<Texture2D>(bundle, x.Texture);
                    if (tex == null) { Plugin.Log.LogWarning($"{c.Id}: variation {i} texture '{x.Texture}' not found."); continue; }
                    extras.Add(new KeyValuePair<string, Texture2D>(x.Material, tex));
                }
                c.VariationExtras.Add(extras);
            }
            md.variations = variations.ToArray();
            c.Metadata = md;

            All.Add(c);
            ById[m.Id] = c;
            ByGuid[c.PersistentGuid] = c;
            ByModelKey[c.ModelKey] = c;
            foreach (var k in c.Keyed.Keys) KeyedOwner[k] = c;
            _metadata.Add(md);

            Plugin.Log.LogInfo($"Registered {category} '{c.DisplayName}' ({m.Id}) key {c.PersistentGuid}");
            try { Registered?.Invoke(c); } catch (Exception e) { Plugin.Log.LogError(e); }
            return c;
        }

        /// <summary>Returns "" (no override) or the key of the texture, registering it for the locator.</summary>
        private static string KeyTexture(CustomCosmetic c, AssetBundle b, string path, string salt)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            var tex = Load<Texture2D>(b, path);
            if (tex == null) { Plugin.Log.LogWarning($"{c.Id}: texture '{path}' not found."); return ""; }
            var key = CustomCosmetic.Key("sbgcos-" + salt, c.Id);
            c.Keyed[key] = tex;
            return key;
        }

        // ------------------------------------------------------------------------------------- resolve
        /// <summary>Called by the Addressables provider on the main thread.</summary>
        public static object Resolve(string key, Type requested)
        {
            if (ByGuid.TryGetValue(key, out var byGuid)) return byGuid.Metadata;
            if (ByModelKey.TryGetValue(key, out var c))
            {
                if (c.ModelAsset == null) BuildModel(c);
                else if (!c.MaterialsFixed && GameRigCache.HasToonTemplate && c.ModelAsset is GameObject go)
                {
                    // built before the game's toon material was known: fix the materials in place
                    ShaderFixer.FixRenderers(go, c.Manifest.Materials);
                    if (c.IsCostume) ShaderFixer.FixRenderers(c.Prefab, c.Manifest.Materials);
                    c.MaterialsFixed = true;
                }
                return c.ModelAsset;
            }
            if (KeyedOwner.TryGetValue(key, out var owner) && owner.Keyed.TryGetValue(key, out var asset)) return asset;
            return null;
        }

        /// <summary>Builds what the game expects to load for the model key (see each category below).</summary>
        private static void BuildModel(CustomCosmetic c)
        {
            GameObject template;
            switch (c.Category)
            {
                case CosmeticCategory.Clothing:
                case CosmeticCategory.Shoes:
                    // The game copies sharedMesh + materials from the root SkinnedMeshRenderer onto the player's own
                    // body/shoes renderer, so the mesh must use that renderer's bone order.
                    template = SkinnedTemplate(c);
                    break;
                case CosmeticCategory.Costume:
                    // The body slot gets an empty mesh (the game hides its own body for us); the Humanoid costume
                    // itself is spawned by CostumeController when it sees this key in the body slot.
                    template = CostumeTemplate(c);
                    break;
                default:
                    template = UnityEngine.Object.Instantiate(c.Prefab, TemplateHolder, false);
                    template.name = c.Prefab.name;
                    BakeSkinnedRenderers(template, c.Id);
                    template.AddComponent<SBGCosmetics.Patches.SBGCustomModel>().CosmeticId = c.Id;
                    ApplyModelPlacement(template, c.Manifest.ModelCenter, c.Manifest.ModelRotation, c.Manifest.ModelOffset);
                    ApplyModelScale(template, c.Manifest.ModelScale);
                    if (CustomCosmetic.IsHeadSlot(c.Category)) SetupHeadSlot(c, template);
                    ShaderFixer.FixRenderers(template, c.Manifest.Materials);
                    break;
            }
            c.ModelAsset = template;
            c.MaterialsFixed = GameRigCache.HasToonTemplate;
        }

        /// <summary>
        /// The game recolours variations through GetComponentInChildren&lt;MeshRenderer&gt;() and throws when there is
        /// none, so skinned meshes (FBX exports often are) become static meshes in their current pose.
        /// The new renderer sits on a child of the root with the root's frame, so the result looks identical.
        /// </summary>
        private static void BakeSkinnedRenderers(GameObject template, string id)
        {
            var root = template.transform;
            foreach (var smr in template.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh == null) { UnityEngine.Object.DestroyImmediate(smr); continue; }
                var baked = new Mesh { name = smr.sharedMesh.name + "_baked" };
                smr.BakeMesh(baked, true); // SMR-local space, scale kept, position/rotation not

                var t = smr.transform;
                var verts = baked.vertices;
                var norms = baked.normals;
                var tans = baked.tangents;
                for (int i = 0; i < verts.Length; i++)
                    verts[i] = root.InverseTransformPoint(t.position + t.rotation * verts[i]);
                for (int i = 0; i < norms.Length; i++)
                    norms[i] = root.InverseTransformDirection(t.rotation * norms[i]).normalized;
                for (int i = 0; i < tans.Length; i++)
                {
                    var d = root.InverseTransformDirection(t.rotation * new Vector3(tans[i].x, tans[i].y, tans[i].z)).normalized;
                    tans[i] = new Vector4(d.x, d.y, d.z, tans[i].w);
                }
                baked.vertices = verts;
                if (norms.Length == verts.Length) baked.normals = norms;
                if (tans.Length == verts.Length) baked.tangents = tans;
                baked.RecalculateBounds();

                var go = new GameObject(smr.gameObject.name);
                go.layer = smr.gameObject.layer;
                go.SetActive(smr.gameObject.activeSelf);
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = baked;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = smr.sharedMaterials;
                mr.shadowCastingMode = smr.shadowCastingMode;
                mr.receiveShadows = smr.receiveShadows;
                UnityEngine.Object.DestroyImmediate(smr);
                Plugin.Log.LogInfo($"{id}: converted skinned mesh '{go.name}' to a static mesh (the game needs a MeshRenderer).");
            }
        }

        /// <summary>
        /// Moves (and for clubs turns) the model: root-space point p goes to rot * (p - center) + offset. Applied to the
        /// root's children, plus a copy of the root's own mesh (the root itself keeps its transform).
        /// </summary>
        private static void ApplyModelPlacement(GameObject template, float[] center, float[] rotation, float[] offset)
        {
            var c = center != null && center.Length >= 3 ? new Vector3(center[0], center[1], center[2]) : Vector3.zero;
            var r = rotation != null && rotation.Length >= 4 ? new Quaternion(rotation[0], rotation[1], rotation[2], rotation[3]) : Quaternion.identity;
            var o = offset != null && offset.Length >= 3 ? new Vector3(offset[0], offset[1], offset[2]) : Vector3.zero;
            if (c.sqrMagnitude < 1e-10f && o.sqrMagnitude < 1e-10f && Quaternion.Angle(r, Quaternion.identity) < 0.01f) return;
            r = Quaternion.Normalize(r);
            var root = template.transform;
            for (int i = 0; i < root.childCount; i++)
            {
                var ch = root.GetChild(i);
                ch.localPosition = r * (ch.localPosition - c) + o;
                ch.localRotation = r * ch.localRotation;
            }

            // a mesh on the root itself can't be moved without moving the root, so move a copy of its vertices
            var mf = root.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                var m = UnityEngine.Object.Instantiate(mf.sharedMesh);
                m.name = mf.sharedMesh.name;
                var v = m.vertices;
                for (int i = 0; i < v.Length; i++) v[i] = r * (v[i] - c) + o;
                m.vertices = v;
                var n = m.normals;
                for (int i = 0; i < n.Length; i++) n[i] = r * n[i];
                if (n.Length == v.Length) m.normals = n;
                var t = m.tangents;
                for (int i = 0; i < t.Length; i++) { var d = r * new Vector3(t[i].x, t[i].y, t[i].z); t[i] = new Vector4(d.x, d.y, d.z, t[i].w); }
                if (t.Length == v.Length) m.tangents = t;
                m.RecalculateBounds();
                mf.sharedMesh = m;
            }
        }

        /// <summary>
        /// Scales the model about its origin. The root keeps scale 1 (the game may set it on spawn), so the
        /// children are scaled instead, unless the root itself draws something.
        /// </summary>
        private static void ApplyModelScale(GameObject template, float scale)
        {
            if (scale <= 0f || Mathf.Approximately(scale, 1f)) return;
            var root = template.transform;
            if (root.GetComponent<Renderer>() != null || root.childCount == 0) { root.localScale *= scale; return; }
            for (int i = 0; i < root.childCount; i++)
            {
                var ch = root.GetChild(i);
                ch.localPosition *= scale;
                ch.localScale *= scale;
            }
        }

        private static void SetupHeadSlot(CustomCosmetic c, GameObject template)
        {
            if (!template.TryGetComponent<PlayerCosmeticObject>(out var obj)) obj = template.AddComponent<PlayerCosmeticObject>();
            obj.modelDisable = ParseSlots(c.Manifest.ModelDisable, PlayerCosmeticObject.ModelSlot.None);
            obj.allowedCosmetics = ParseSlots(c.Manifest.AllowedCosmetics, (PlayerCosmeticObject.ModelSlot)(-1));
            obj.baseTextureOverrides = obj.baseTextureOverrides ?? new PlayerCosmeticObject.TextureOverride[0];
            obj.requireSkinColorTint = c.Manifest.RequireSkinColorTint;
            obj.skinColorTintMaterialIndex = c.Manifest.SkinColorTintMaterialIndex;
        }

        private static GameObject SkinnedTemplate(CustomCosmetic c)
        {
            SkinnedMeshRenderer src = null;
            if (!string.IsNullOrEmpty(c.Manifest.Renderer))
            {
                var t = c.Prefab.transform.Find(c.Manifest.Renderer);
                if (t != null) src = t.GetComponent<SkinnedMeshRenderer>();
            }
            if (src == null) src = c.Prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
            var go = new GameObject(c.Prefab.name);
            go.transform.SetParent(TemplateHolder, false);
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            if (src == null) { Plugin.Log.LogError($"{c.Id}: no SkinnedMeshRenderer in the prefab."); return go; }

            bool shoes = c.Category == CosmeticCategory.Shoes;
            smr.sharedMesh = BodyMeshRemapper.ForGame(c, src.sharedMesh, shoes);
            var mats = src.sharedMaterials.Select(m => m == null ? null : new Material(m) { name = m.name }).ToArray();
            smr.sharedMaterials = mats;
            ShaderFixer.FixMaterials(mats, c.Manifest.Materials);
            return go;
        }

        private static GameObject CostumeTemplate(CustomCosmetic c)
        {
            var go = new GameObject(c.Prefab.name + "_BodySlot");
            go.transform.SetParent(TemplateHolder, false);
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            var mesh = new Mesh { name = "SBG_CostumeEmpty" };
            if (GameRigCache.BodyBindposes != null) mesh.bindposes = GameRigCache.BodyBindposes;
            smr.sharedMesh = mesh;
            smr.sharedMaterials = new[] { GameRigCache.ToonTemplate != null ? new Material(GameRigCache.ToonTemplate) : new Material(Shader.Find("Universal Render Pipeline/Lit")) };
            // the costume's own materials are fixed once, on the source prefab
            ShaderFixer.FixRenderers(c.Prefab, c.Manifest.Materials);
            return go;
        }

        // ------------------------------------------------------------------------------------- helpers
        public static T Load<T>(AssetBundle b, string path) where T : UnityEngine.Object
        {
            if (b == null || string.IsNullOrWhiteSpace(path)) return null;
            try
            {
                var a = b.LoadAsset<T>(path);
                if (a == null) a = b.LoadAsset<T>(path.ToLowerInvariant());
                if (a == null) a = b.LoadAsset<T>(Path.GetFileNameWithoutExtension(path));
                return a;
            }
            catch { return null; }
        }

        private static Sprite LoadSprite(AssetBundle b, string path)
        {
            var s = Load<Sprite>(b, path);
            if (s != null) return s;
            var t = Load<Texture2D>(b, path);
            if (t == null) return null;
            return Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), Mathf.Max(t.width, 1) / 1.44f);
        }

        private static Color Col(float[] v, Color def)
        {
            if (v == null || v.Length < 3) return def;
            return new Color(v[0], v[1], v[2], v.Length > 3 ? v[3] : 0f);
        }

        public static PlayerCosmeticsMetadata.TeamFlags ParseTeams(string s)
        {
            switch ((s ?? "both").Trim().ToLowerInvariant())
            {
                case "red": return PlayerCosmeticsMetadata.TeamFlags.Red;
                case "blue": return PlayerCosmeticsMetadata.TeamFlags.Blue;
                case "neither": case "none": return PlayerCosmeticsMetadata.TeamFlags.Neither;
                default: return PlayerCosmeticsMetadata.TeamFlags.Both;
            }
        }

        public static PlayerCosmeticObject.ModelSlot ParseSlots(List<string> names, PlayerCosmeticObject.ModelSlot def)
        {
            if (names == null || names.Count == 0) return def;
            var r = PlayerCosmeticObject.ModelSlot.None;
            foreach (var n in names)
                if (Enum.TryParse<PlayerCosmeticObject.ModelSlot>(n?.Trim(), true, out var v)) r |= v;
            return r;
        }

    }
}
