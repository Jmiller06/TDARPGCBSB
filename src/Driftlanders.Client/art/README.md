# Replacement art

PNGs dropped here replace the built-in placeholder art (they're copied next to
the exe on build). Straight (normal) alpha, transparent background.

| File | What | Suggested size | Anchor |
| --- | --- | --- | --- |
| `oak_small.png` | Small oak, 3/4 view | 32x40 | trunk base at bottom centre |
| `oak_medium.png` | Medium oak | 42x52 | trunk base at bottom centre |
| `oak_tall.png` | Tall oak | 52x66 | trunk base at bottom centre |
| `oak_sapling.png` | Planted acorn | 12x14 | base at bottom centre |
| `block_oak_log_top.png` | Top of a placed log block | 16x8 flat-top hex | |
| `terrain/oathstone_polished.png`, `_brick`, `_hex`, `_cobble` | Oathstone finishes (0.5.1): tiling textures laid over every piece of that finish; amber pixels glow at night | 64x64, tiles seamlessly | |
| `icon_drifters_hatchet.png` | Item icon | 16x16 | The hatchet everyone starts with (was the Worn Hatchet) |
| `icon_simple_axe.png` | Item icon | 16x16 | `icon_sky_ferium_axe` recoloured to plain stone |
| `icon_oak_log.png` | Item icon | 16x16 | |
| `icon_oak_acorn.png` | Item icon | 16x16 | |

Any size works: the game lines up the bottom centre of the image with the
trunk's spot on the ground, so leave about 2 px of space under the trunk base.
Missing files fall back to the placeholders.

## Player doll

The player is drawn in layers: a base body with hair, clothes and equipment
over it. Every piece uses the same square canvas as the body (36x36 now), so a
piece lines up with the body just by being drawn at the same spot.

Files go in `player/<layer>/` as `<piece>_<direction>.png`, with direction
`south`, `east`, `north` or `west` (west is its own art, not east mirrored).
`<piece>_walk_<direction>.png` holds the walk frames side by side, each one
canvas wide; `_run_`, `_crouch_` and `_crouch_walk_` likewise hold sprinting,
crouching (standing down to crouched; the last frame is held) and crouch-walking.
`_swing_` is the arm swinging a tool; `<piece>_swing_hands.txt` lists the fist
in each of its frames (see `player/body/base_swing_hands.txt`), where the tool's
handle is drawn. Layers, in drawing order: `back`, `body`, `bottoms`, `shoes`,
`top`, `waist`, `arms`, `hands`, `shoulders`, `hair`, `head` (the back layer
goes on top when the player faces north). The body piece is `base`. Without
`player/body/base_south.png` the old built-in placeholder is drawn.

## Creatures

The Doom Dropper uses `mobs/doom_dropper_<direction>.png` (48x48) and `mobs/doom_dropper_walk_<direction>.png` for its hop: six frames side by side (rest, squash, rise, top, fall, land).

`mobs/<name>_<direction>.png` is a creature standing, `<name>_walk_<direction>.png`
its walk and `<name>_root_<direction>.png` its rooting, frames side by side on a
square canvas. Directions as for the player; a missing west is east mirrored.
The Spork is `spork`. With no files a built-in placeholder is drawn.
`icon_raw_spam.png` replaces the Raw Spam icon.
`block_oak_platform.png` replaces the Oak Platform tile and `icon_oak_platform.png` its icon.

## Worn equipment (0.3.3)

`Outfits.cs` says which pieces each wearable item puts on. Gear can be its own
sprite, apart from the body's frames: `gear/<piece>/<layer>_<direction>.png`
is one picture on the standing body's 36x36 canvas, and
`<layer>_walk_<direction>.png` / `<layer>_run_<direction>.png` are optional
strips of the gear's own flutter, with as many frames as you like. The game
pins the picture to the body's neck in every frame it draws (so it bobs, runs
and swings along), and squashes it from the neck down when the body is shorter,
as in a crouch. Layers work as for the doll (`back` behind the body, or over it
facing north; `shoulders` over it).

The Grablin Fur Cloak is `gear/grablin_cloak/` (`back_*` the cloak, `shoulders_*`
the fur ruff), made by `tools/make_cloak_art.py <body folder> <out folder>`;
redraw any of it by hand if you like. `icon_grablin_fur_cloak.png` is its icon.

The Leather Tunic is `gear/leather_tunic/top_<direction>.png`, made by
`tools/make_tunic_art.py`. Anything worn on the `top` layer has the body's bare
arms drawn back over it (cut from the body's own frames), so arms swing in front
of a tunic. `icon_spork_leather.png` and `icon_leather_tunic.png` are the icons.

Leather Trousers have to move with the legs, so they are drawn frame for frame
with the body instead: `player/bottoms/leather_trousers[_<move>]_<direction>.png`,
made by `tools/make_trousers_art.py` (it recolours the body's shorts and legs).
`icon_leather_trousers.png` is the icon.

The Grablin Fur Hat is `gear/grablin_hat/head_<direction>.png` (a Phrygian cap,
laid out by hand in `tools/make_hat_art.py`). Gear on the `hair` and `head`
layers keeps its size when the body crouches.

Survivor Boots move with the feet, so like the trousers they are drawn frame for
frame: `player/shoes/survivor_boots[_<move>]_<direction>.png`, made by
`tools/make_boots_art.py` (it recolours the bare feet and ankles as leather with a
green fur cuff). `icon_survivor_boots.png` is the icon.
- `terrain/aetherite.png` (64x64, tiles seamlessly; PixelLab 0.4.2): Aetherite's stone. Tops, sides and the block icon sample it; without it the game draws its own veins.
- `terrain/cosmium.png` (64x64, tiles seamlessly; PixelLab 0.4.2): Cosmium. Platforms, floor slices and their icons sample it; the twinkling stars are drawn over it by the game. Without it the game draws its own violet.

## Herald of Serenity (0.4.3)
- `mobs/herald_{south,east,north}.png`: 72x72 standing frames (west is east mirrored). PixelLab character c1673614-3d47-4a36-915c-a137b18c09e7.
- `mobs/herald_idle_{south,east,north}.png`: 8-frame float strips, 72x72 frames, same registration as the standing frames; played at 5 frames a second.
- `portraits/herald.png`: 64x64 speech-box portrait (Miller picked candidate 2). `portraits/herald_smile.png`: candidate 1, kept as a second expression.

## Stone Node and Stone Hermit (0.4.4, PixelLab)
- `stone_node.png` (16x13): a Stone Node. The game makes the two hermit sizes from it by leaving out or doubling a column and a row, so there is nothing else to draw.
- `mobs/stone_hermit_{south,east,north}.png` (32x32, west is east mirrored) and `mobs/stone_hermit_walk_*.png` (4 frames): the hermit up on its legs. All feet touch down at row 30.
- `icon_raw_hermit_meat.png`, `icon_cooked_hermit_meat.png` (16x16).
