# SBGCosmetics (plugin)

A BepInEx 5 plugin for **Super Battle Golf** that adds custom cosmetics through the game's **own** cosmetic system: hats, hair, face items, clothing, shoes, clubs, golf balls, face features, and full-body **costumes** that replace the whole golfer and follow its animation.

- Custom items show up in the customization menu next to the base game's, live in your loadouts, and sync over the network through the game's existing cosmetic keys.
- A **Costume** tab is added to the Outfit row.
- Cosmetic packs are `.sbgcos` files placed anywhere under `BepInEx/plugins/`.

Make cosmetics with the **[SBGCosmetics SDK](https://github.com/HallowSL/SBGCosmetics-SDK)** (Unity 6000.3.27f2). Guides are on the [SDK wiki](https://github.com/HallowSL/SBGCosmetics-SDK/wiki).

```
API/          CosmeticsAPI, CosmeticManifest (the .sbgcos JSON contract)
Core/         Addressables bridge, registry, mesh remapper, shader fixer, game-data dumper
Costume/      runtime Humanoid avatar for the game rig, costume controller, retarget core (shared with the SDK)
Patches/      Harmony patches (menus, variations, ownership, costume tab, tooltips, render features)
Examples/     example manifests
Thunderstore/ README / CHANGELOG / icon for the Thunderstore package
```

## Build

1. Install **BepInEx 5** (`BepInEx_win_x64_5.4.23.x`) into `D:\SteamGames\steamapps\common\Super Battle Golf`, then start the game once.
2. From this folder, run `dotnet build -c Release` with the game closed. Use `-p:GameDir="…"` if the game is somewhere else.
   - References come from the game's `Managed` folder and `BepInEx\core`. No NuGet packages are needed.
   - The DLL is copied to `BepInEx/plugins/SBGCosmetics/`.
   - Release builds also write `Plugin/bin/Thunderstore/<Author>-SBGCosmetics-<Version>.zip`. Set `-p:ThunderstoreAuthor=…` and `-p:ThunderstoreDeps=…`.
3. Put `.sbgcos` files anywhere under `BepInEx/plugins/`. The SDK's **Build & Install** uses `BepInEx/plugins/SBGCosmetics_Custom/`.

## How it works

1. At startup it scans `BepInEx/plugins/**` for `*.sbgcos` AssetBundles. Each bundle holds one or more JSON manifests (`*.sbgcos.json` TextAssets) plus plain Unity assets: the prefab/FBX, materials, textures and icon.
2. For each cosmetic it builds a real `PlayerCosmeticsMetadata` and gives it deterministic keys:
   - `persistentGuid = MD5("sbgcos:" + id)`
   - model key `= MD5("sbgcos-model:" + id)`
   - one key per variation texture
3. It registers its own Addressables **resource locator and provider**. The game's own calls then find custom cosmetics:
   - the `cosmetics-metadata` label lists them in the menu (the menu merges every locator's results);
   - `LoadAssetAsync` and `InstantiateAsync` with their keys return the metadata, models, face features and textures.
   - No part of the game's pipeline is replaced.
4. **Networking needs nothing extra.** The game sends `CosmeticKey.metadataKey` (our 32-hex key) in its own SyncVars, and every client with the same pack derives the same keys.
   - Players without the mod fail to load an unknown key, and the game keeps the previous or default item for them.
5. Model templates are built the first time the game asks for them:
   - **Head slots:** the prefab is cloned, and a `PlayerCosmeticObject` is added with `modelDisable`/`allowedCosmetics` from the manifest.
   - **Clothing/Shoes:** a root `SkinnedMeshRenderer` with the mesh in the game's 64/67-bone order. The SDK bakes it that way, and the plugin re-maps it if the live order ever differs.
   - **Club/Golf ball:** the prefab.
   - **Face features:** a `PlayerCosmeticFaceFeature` (texture + mask).
6. **Shaders:** materials using the SDK's `Custom/ToonShader` proxy, URP/Lit or Standard are switched to the game's real toon shader. The plugin copies the game body material's toon settings, then re-applies the cosmetic's own textures and colours.
   - Per material you can choose `Lit`, `Keep`, or any game shader name.
   - Skin tint (`_TintMask`) is opt-in per material.
7. **Ownership:** custom cosmetics are always owned (`Shop.UseCredits = false`). With `UseCredits = true` they cost their `cost` in credits and are bought in the menu.
8. **Tooltips:** hovering a custom cosmetic shows its name, description and author. Translations are taken from the manifest for the selected game locale.

### Costume slot (full body)

A costume is a Humanoid model (Mixamo, VRoid/VRM, any rig Unity imports as Humanoid) that replaces the whole golfer.

- **Network:** costumes travel in the **body (Clothing) slot**. The body slot gets an empty mesh, so the game hides its own body for us. `CostumeController`, added to every `PlayerCosmeticsSwitcher` including the menu preview, sees a costume key in the body slot and spawns the model.
- **Menu:** a **Costume** tab is cloned into the Outfit row. It shows the Clothing category filtered to costumes, and the normal Clothing tab shows everything else. Picking **None** in the Costume tab gives you the default clothes.
- **Humanoid on a generic rig:** the plugin rebuilds the game rig's rest pose from the body renderer's bind poses as a hidden proxy, straightens it into a T-pose, and builds a Humanoid **Avatar** for it at runtime with `AvatarBuilder`.
- **Retarget modes:**
  - `Muscle` (default): Unity Humanoid retargeting. `HumanPoseHandler` reads the golfer's human pose and writes it to the model. Best for human-shaped bodies.
  - `FollowRig`: each model bone copies its game bone's rotation, with an offset measured in a shared neutral pose. The hips follow the game hips, scaled. This keeps the model's own proportions, so use it for creatures, chibis and mascots.
- **Scale:** `Hips` (default) matches hip heights, `Head` matches head heights, `None` keeps the model's size. Each is multiplied by the costume's `scale` and the local `Costume.ScaleMultiplier`.
- **Timing:** the costume is driven from a PlayerLoop system inserted right after `LateUpdate`, after the game's animation and before skinning and rendering, so there's no one-frame lag.
- **Hiding the golfer:** body, shoes, head, face planes and head cosmetics are force-hidden every frame, because the game re-enables renderers in its render-feature code.
- **Render features:** the game's stealth, hidden and outline features are re-applied to the costume (`ApplyActiveRenderFeaturesToChildren`).
- **Held items:** the club and held items (`Tool1`/`Tool2`) are moved onto the model's hands for rendering, then put back before the game's `Update`, so gameplay code sees the normal rig. You can add extra hand rotations, or turn this off.
- **Skin colours:** the 8 colour dots (`PlayerCosmeticsSwitcher.CurrentSkinColorIndex`, synced by the game) work with costumes in two ways:
  - **Costume ▸ Skin Colors:** per swatch, swap any costume material for another material, a different main texture, and/or a colour.
  - Materials with **Skin Tint** (Look ▸ Materials) are tinted by the game's own swatch colour (`_Color` through `_TintMask`).
  - Each spawned costume gets its own material copies, so players with different swatches don't affect each other.
- **If a costume fails to load** (no Humanoid avatar, an exception), the golfer gets their default body back instead of going invisible.

### Random and favorites

Golf balls, clubs, costumes and skin colours get two extra choices in the customization menu, right after **None** (for skin colours, two extra dots after the colours):

- **Random** (die): a random owned item, re-rolled every hole during a match.
- **Random Favorite** (die + star): the same, but only from items you starred. With no favorites yet it picks from everything.

Every tile and skin dot has a **star** in its corner: click it to add or remove a favorite. Choices are saved per loadout (team + loadout number) in `BepInEx/config/SBGCosmetics_Random.json`. Picking a normal tile turns Random off again. Rerolls go through the game's own equip path, so other players see the new pick.

### Config (`BepInEx/config/com.hallow.sbgcosmetics.cfg`)

| Key | Default | |
|---|---|---|
| `Shop.UseCredits` | false | Custom cosmetics cost credits and must be bought |
| `UI.Tooltips` / `TooltipFormat` | true / `{description}\n<size=80%>by {author}</size>` | Tokens: `{description} {author} {version} {category}` |
| `Materials.FixParticleShaders` | true | Re-bind particle materials to same-named game shaders |
| `Costume.Enabled` | true | Spawn costumes |
| `Costume.MenuTab` | true | Costume tab in the Outfit row |
| `Costume.ScaleMultiplier` | 1 | Local size multiplier for all costumes |
| `Costume.HeldItemsFollowHands` | true | Club follows the costume's hands |
| `Developer.DumpGameData` | false | Writes `player_rig.json`, `game_cosmetics.json`, `shaders.txt` to `BepInEx/SBGCosmetics_Dump` |
| `Developer.ExtraCosmeticFolder` | | Extra folder scanned for `.sbgcos`, e.g. your SDK `Builds/` |

## API for other mods

```csharp
[BepInDependency(SBGCosmetics.Plugin.Guid)]
CosmeticsAPI.LoadBundle(path);                       // explicit bundle
CosmeticsAPI.Register(manifest, bundle);             // manifest built in code, assets from your bundle
CosmeticsAPI.TryGet("yourname.hat_tophat", out var c);
CosmeticsAPI.NetworkKeyFor(id); CosmeticsAPI.IsCustomKey(metadataKey);
CosmeticsAPI.GetWornCostume(switcher); CosmeticsAPI.GetCostumeInstance(switcher);
CosmeticsAPI.CosmeticRegistered += c => …;
```

See [`Examples/`](Examples) for an example hat manifest and an example costume manifest.
