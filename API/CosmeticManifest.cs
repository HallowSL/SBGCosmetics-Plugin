using System.Collections.Generic;
using Newtonsoft.Json;

namespace SBGCosmetics.API
{
    /// <summary>
    /// The JSON contract stored as a TextAsset (<c>*.sbgcos.json</c>) inside a <c>.sbgcos</c> AssetBundle.
    /// Asset references are lower-case asset paths inside the bundle (what the SDK writes).
    /// </summary>
    public class CosmeticManifest
    {
        public const int CurrentFormat = 1;

        [JsonProperty("format")] public int Format = CurrentFormat;

        /// <summary>Globally unique id, e.g. "hallow.hat_tophat". Every client hashes it into the same network key.</summary>
        [JsonProperty("id")] public string Id;
        [JsonProperty("displayName")] public string DisplayName;
        [JsonProperty("description")] public string Description = "";
        [JsonProperty("author")] public string Author = "";
        [JsonProperty("version")] public string Version = "1.0.0";

        /// <summary>
        /// Head, Hat, Face, FaceLower, Hair, Clothing, Shoes, Club, Golfball, Eyes, Mouth, Brows, Cheeks, or Costume
        /// (Costume is a full-body Humanoid replacement; it uses the body slot on the network).
        /// </summary>
        [JsonProperty("category")] public string Category;

        /// <summary>Sprite (or Texture2D) shown on the cosmetic button. 128x128 like the base game.</summary>
        [JsonProperty("icon")] public string Icon;

        /// <summary>Prefab for model categories (head slots, clothing, shoes, club, golf ball, costume).</summary>
        [JsonProperty("prefab")] public string Prefab;

        /// <summary>Head slots / club / golf ball: size multiplier (the SDK fits balls to the game's 0.30 m).</summary>
        [JsonProperty("modelScale")] public float ModelScale = 1f;

        /// <summary>Golf ball: model-space point moved onto the origin before scaling (SDK "Center On Origin").</summary>
        [JsonProperty("modelCenter")] public float[] ModelCenter;
        /// <summary>Club auto-align: rotation (x,y,z,w) applied after subtracting ModelCenter, then ModelOffset is added (all before scaling).</summary>
        [JsonProperty("modelRotation")] public float[] ModelRotation;
        [JsonProperty("modelOffset")] public float[] ModelOffset;

        /// <summary>Clothing / Shoes: path of the SkinnedMeshRenderer inside the prefab (empty = first one found).</summary>
        [JsonProperty("renderer")] public string Renderer;

        /// <summary>Clothing / Shoes: bone name for every bone index of the mesh (the SDK bakes them in game order).</summary>
        [JsonProperty("boneNames")] public List<string> BoneNames;

        /// <summary>Face features (Eyes/Mouth/Brows/Cheeks): texture + mask.</summary>
        [JsonProperty("texture")] public string Texture;
        [JsonProperty("mask")] public string Mask;
        /// <summary>PlayerCosmeticFaceFeature.Flags (1 = Cyclops).</summary>
        [JsonProperty("faceFlags")] public int FaceFlags;

        [JsonProperty("cost")] public int Cost;
        /// <summary>"Both", "Red", "Blue", "Neither".</summary>
        [JsonProperty("teams")] public string Teams = "Both";
        [JsonProperty("allowedInFreeForAll")] public bool AllowedInFreeForAll = true;
        [JsonProperty("credit")] public string Credit;

        /// <summary>Head-slot models: which default parts this model hides (PlayerCosmeticObject.ModelSlot names: Head, Hair, Hat, Face, Ears, FaceLower).</summary>
        [JsonProperty("modelDisable")] public List<string> ModelDisable;
        /// <summary>Head-slot models: which other slots may stay equipped with this one. Null/empty = all.</summary>
        [JsonProperty("allowedCosmetics")] public List<string> AllowedCosmetics;
        [JsonProperty("requireSkinColorTint")] public bool RequireSkinColorTint;
        [JsonProperty("skinColorTintMaterialIndex")] public int SkinColorTintMaterialIndex = -1;

        [JsonProperty("variations")] public List<VariationManifest> Variations = new List<VariationManifest>();
        [JsonProperty("materials")] public List<MaterialManifest> Materials = new List<MaterialManifest>();

        [JsonProperty("costume")] public CostumeManifest Costume;

        [JsonProperty("localizedNames")] public Dictionary<string, string> LocalizedNames;
        [JsonProperty("localizedDescriptions")] public Dictionary<string, string> LocalizedDescriptions;
    }

    public class VariationManifest
    {
        [JsonProperty("menuColor")] public float[] MenuColor;
        [JsonProperty("tint")] public float[] Tint;
        [JsonProperty("emissive")] public float[] Emissive;
        [JsonProperty("texture")] public string Texture;
        [JsonProperty("emissiveTexture")] public string EmissiveTexture;
        [JsonProperty("materialIndex")] public int MaterialIndex = -1;
        /// <summary>Extra texture swaps for this variation, by material name (the game itself swaps only one texture).</summary>
        [JsonProperty("otherMaterials")] public List<VariationTextureManifest> OtherMaterials;
        [JsonProperty("teams")] public string Teams = "Both";
        [JsonProperty("allowedInFreeForAll")] public bool AllowedInFreeForAll = true;
    }

    public class VariationTextureManifest
    {
        [JsonProperty("material")] public string Material;
        [JsonProperty("texture")] public string Texture;
    }

    public class MaterialManifest
    {
        /// <summary>Material name inside the prefab.</summary>
        [JsonProperty("material")] public string Material;
        /// <summary>"Toon" (game toon shader, default), "Lit" (game URP/Lit), "Keep", or any shader name to bind from the game.</summary>
        [JsonProperty("shader")] public string Shader = "Toon";
        /// <summary>Toon only: use the player's skin colour as tint (like the base game's skin-tinted parts).</summary>
        [JsonProperty("skinTint")] public bool SkinTint;
        /// <summary>Toon only: cut out pixels whose main-texture alpha is below <see cref="AlphaCutoff"/> (decals, eyes, leaves). Null = from the source material.</summary>
        [JsonProperty("alphaCutout")] public bool? AlphaCutout;
        [JsonProperty("alphaCutoff")] public float AlphaCutoff = 0.5f;
        /// <summary>Toon only: multiplies the glow colour (emissive map). 1 = as painted.</summary>
        [JsonProperty("emissionStrength")] public float EmissionStrength = 1f;
    }

    public class CostumeManifest
    {
        /// <summary>"Muscle" (Unity humanoid retarget, best for human-like bodies) or "FollowRig" (copies rotations, keeps the model's proportions).</summary>
        [JsonProperty("mode")] public string Mode = "Muscle";
        /// <summary>"Height" (match the golfer's overall height), "Hips", "Head" or "None".</summary>
        [JsonProperty("scaleMode")] public string ScaleMode = "Height";
        [JsonProperty("scale")] public float Scale = 1f;
        [JsonProperty("offset")] public float[] Offset;
        /// <summary>Move the club/held items onto the model's hands.</summary>
        [JsonProperty("heldItemsFollowHands")] public bool HeldItemsFollowHands = true;
        /// <summary>Rebuild the model's Humanoid avatar from a T-pose (fixes models exported in an A-pose or crouched).</summary>
        [JsonProperty("autoTPose")] public bool AutoTPose = true;
        /// <summary>"Game" (default): items keep the angle the game's animation gives them, only their position follows the
        /// costume's hand. "Hand": items turn with the costume's hand bone too.</summary>
        [JsonProperty("heldItemRotation")] public string HeldItemRotation = "Game";
        /// <summary>Keep the club visible (otherwise it is hidden while the costume is worn).</summary>
        [JsonProperty("showClub")] public bool ShowClub = true;
        /// <summary>Extra rotation offsets for the held items (euler, applied in the hand frame).</summary>
        [JsonProperty("rightHandRotation")] public float[] RightHandRotation;
        /// <summary>Extra held-item position offset in the hand's frame (metres at golfer scale).</summary>
        [JsonProperty("rightHandOffset")] public float[] RightHandOffset;
        [JsonProperty("leftHandOffset")] public float[] LeftHandOffset;
        [JsonProperty("leftHandRotation")] public float[] LeftHandRotation;

        /// <summary>Per skin-colour swatch (0-7, the colour dots in the customization menu): material / texture swaps.</summary>
        [JsonProperty("skinColors")] public List<SkinColorVariantManifest> SkinColors;
        /// <summary>Swatch that shows the costume's own materials.</summary>
        [JsonProperty("defaultSwatch")] public int DefaultSwatch;
        /// <summary>Optional colour of the default swatch's dot (rgba).</summary>
        [JsonProperty("defaultButtonColor")] public float[] DefaultButtonColor;
        /// <summary>Hide the colour dots this costume doesn't use (ignored when a material uses the game's skin tint).</summary>
        [JsonProperty("hideUnusedSkinColors")] public bool HideUnusedSkinColors = true;

        /// <summary>Spring-bone jiggle for parts the animation doesn't drive (tail, ears, hair).</summary>
        [JsonProperty("jiggleBones")] public List<JiggleBoneManifest> JiggleBones;
    }

    public class JiggleBoneManifest
    {
        [JsonProperty("bone")] public string Bone;
        [JsonProperty("stiffness")] public float Stiffness = 0.35f;
        [JsonProperty("damping")] public float Damping = 0.25f;
        [JsonProperty("gravity")] public float Gravity;
        [JsonProperty("maxAngle")] public float MaxAngle = 40f;
        [JsonProperty("inertia")] public float Inertia = 0.35f;
        [JsonProperty("includeChildren")] public bool IncludeChildren = true;
    }

    public class SkinColorVariantManifest
    {
        /// <summary>PlayerCosmeticsSwitcher.CurrentSkinColorIndex (0 = first swatch).</summary>
        [JsonProperty("index")] public int Index;
        /// <summary>Optional colour of this swatch's dot in the menu while the costume is worn (rgba).</summary>
        [JsonProperty("buttonColor")] public float[] ButtonColor;
        [JsonProperty("swaps")] public List<MaterialSwapManifest> Swaps = new List<MaterialSwapManifest>();
    }

    public class MaterialSwapManifest
    {
        /// <summary>Name of the costume material to change.</summary>
        [JsonProperty("material")] public string Material;
        /// <summary>Optional replacement material (asset path in the bundle).</summary>
        [JsonProperty("replacement")] public string Replacement;
        /// <summary>Optional main texture override (asset path).</summary>
        [JsonProperty("texture")] public string Texture;
        /// <summary>Optional colour override (rgba).</summary>
        [JsonProperty("color")] public float[] Color;
    }
}
