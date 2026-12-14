# SBGCosmetics

Custom cosmetics for **Super Battle Golf**, added through the game's own cosmetic system.

- Custom hats, hair, heads, face items, beards, clothing, shoes, clubs, golf balls and face features show up in the customization menu next to the base game's. You pick them like any other cosmetic and they go into your loadouts.
- **Costume slot:** a full-body Humanoid model replaces your whole golfer and follows your animation. It has its own tab in the Outfit row.
- **Multiplayer:** other players with SBGCosmetics and the same cosmetic pack see your custom cosmetics. Players without the mod see your previous or default item.
- Install cosmetic packs (`.sbgcos` files) anywhere under `BepInEx/plugins`.

Make your own with the SBGCosmetics SDK (Unity 6000.3).

## Config (`BepInEx/config/com.hallow.sbgcosmetics.cfg`)

| Key | Default | |
|---|---|---|
| `Shop.UseCredits` | false | Custom cosmetics cost credits and must be bought |
| `UI.Tooltips` | true | Name / description / author tooltips |
| `Costume.Enabled` | true | Spawn costumes |
| `Costume.MenuTab` | true | Costume tab in the Outfit row |
| `Costume.ScaleMultiplier` | 1 | Local size multiplier |
| `Costume.HeldItemsFollowHands` | true | Club follows the costume's hands |
| `Developer.DumpGameData` | false | Dump rig data for the SDK |
