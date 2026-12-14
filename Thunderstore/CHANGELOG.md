# Changelog

## Unreleased

### New
- **Random and Random Favorite** tiles for golf balls, golf clubs and costumes, plus two random skin-colour dots. During a match you get a new pick every hole. Random picks from everything you own; Random Favorite picks only from your starred items. The setting is saved per team and per loadout.
- **Favorite stars** on every cosmetic tile and skin-colour dot. Click a star to add or remove that item from your favorites.
- **Emission Strength** per material, so emissive maps can glow brighter or dimmer.

### Fixed
- Emissive maps now glow in game. The plugin turns on the game toon shader's Emissive toggle. Variations without their own emissive colour keep the base glow.
- Freeze bomb: wearing a costume no longer makes it explode at your feet. Held items now return to the game's real hand pose before gameplay code runs, so the bomb launches from your hand again.
- Random tiles no longer stay highlighted when you switch tabs.

### SDK (for cosmetic creators)
- **Preview placement:** move, rotate and scale head items, clubs and balls in Preview in Scene with Unity's own tools.
- **Fit to Head** button for head-slot items.
- **Rotate +90°** buttons, plus a Reset Placement button.
- **Load Golfer From Game** shows the real golfer on the reference rig. It reads the model from your own install, and none of the game's files are copied.
- The reference golfer now holds a placeholder club.
- **Build & Install** and **Build Thunderstore Zip** buttons on the Cosmetic Pack inspector.
- **Auto-prepare imported models:** materials and textures are extracted next to the model, materials switch to the toon shader, and character models get a Humanoid avatar.
- Clubs and balls are measured from their real vertices. Club previews match how they sit in game, which fixes clubs that showed up tiny.
- Transparent URP Lit materials stay on Lit, so glass-like materials keep their transparency.
- Model Scale can go very small (for models made in centimetres), and Validate no longer changes your scale.

## 1.0.0

- Custom cosmetics through the game's own customization menu: Hat, Hair, Head, Face, FaceLower, Clothing, Shoes, Club, Golf Ball, Eyes, Mouth, Brows, Cheeks.
- Costume slot: full-body Humanoid models that replace the golfer (Muscle or Follow Rig retarget), with its own tab in the Outfit row.
- Network sync through the game's own cosmetic keys (no extra messages).
- Name / description / author tooltips on custom cosmetic buttons.
