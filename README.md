**English** | [Türkçe](README.tr.md)

# Procedural Level Generation: Rule-Based and Constraint-Driven Environments

A Unity dungeon generator that builds a map to the difficulty and structure you ask for,
then has an AI player test it.

![The bot takes the key, passes the door and reaches the exit](Screenshots/bot-plays.gif)

*The bot (blue) takes the key and reaches the exit. Shown at about twice the speed.*

- **Pick a difficulty, get a map that matches.** The generator makes candidates, ten bots play each one, and the closest match opens.
- **Every map can be finished.** A validator rejects broken maps, and the bot found no unfinishable map in 4000.
- **Same seed, same map.** On any computer, inside Unity or outside it.
- **The generator is plain C#.** It compiles and runs its tests without Unity.

## Results

| Measured | Result |
|---|---|
| Invalid maps in 1000 seeds | **0** |
| Average time to generate a map | **1.8 ms** (outside Unity) |
| Maps where the key is really needed | **500 of 500** (94 before the fix) |
| Searches that hit the requested difficulty | **129 of 132**, the other 3 were 10 points off |
| Different maps in 1000 seeds with the same settings | **1000** |

## How a map is made

The mission comes first: start, fights, key, locked door, treasure, boss. It is then laid out as
rooms on a grid. Each node on the left is the room with the same number on the right.

![Mission graph and the map made from it](Screenshots/graph_and_map.png)

```
1. Mission graph   what the player will do, with keys always before their doors
2. Rooms           nodes placed on the grid, in several shapes (L, U, plus, columns)
3. Corridors       A* over a cost field, then doors placed where they cut the map in two
4. Room types      depth from the start decides boss, treasure and danger
5. Walls           empty cells next to walkable ones
6. Placement       enemies by budget and depth, rewards, exit
                   -> validator: a broken map is thrown away and generated again
```

There is also a Classic mode, which places rooms at random and connects them with a Delaunay
triangulation and a minimum spanning tree. These 16 maps come from it:

![16 seeds, 16 maps](Screenshots/gallery_16_seeds.png)

The validator catches maps that cannot be played. Here one corridor is blocked on purpose:

![Validation before and after](Screenshots/validation_before_after.png)

## The bot

The bot plays by the game's rules, but without graphics, so one run takes about 5 ms. It finds the key,
opens the door, avoids enemies and heads for the exit. It turned up two problems that were hard to
see by playing:

**The lock did nothing on most maps.** On 406 of 500 maps the player could walk around the door.
Doors now go where they fully separate the exit, and a map whose key is not needed is rejected.

**Levels got longer, not harder.** The bot was caught equally often on all four. Testing settings one
by one showed that enemy speed mattered and enemy count hardly did. Each level now has a target,
and the measured value is within 1 point of it:

![Target and measured difficulty per level](docs/difficulty.png)

Details, limits and a comparison with the real game: [bot report](docs/BOT-REPORT.md).

## Asking for a map

The panel has sliders for difficulty, rooms, shortcuts and linearity. **Find a map this hard**
tries up to 40 candidates and stops as soon as one matches. Difficulty is measured, not guessed:
if 8 of 10 bots of different speeds are caught, the map is 80% hard.

![Asking for 80% and getting a map measured at 80%](Screenshots/find-a-map.gif)

The chart shows what the generator can produce. Each box counts maps with that linearity and
difficulty, 1000 maps on each side:

![Range of maps the generator can make](docs/variety.png)

## Run it

Needs **Unity 6000.3.25f1**. Open the project, open `Assets/Scenes/SampleScene`, press **Play** and
click to move.

| Key | What it does |
|---|---|
| **F1** | Control panel |
| **B** | Let the bot play |
| **G** | Switch between the dungeon view and plain cubes |
| **N** / **R** | Next level / rebuild this level |
| **L** | Map legend |

The dungeon models are not in this repository, because their licence does not allow sharing them.
The game works without them, using plain cubes. For the look in the screenshots:

1. Get the free [Low Poly Free Dungeon Pack](https://assetstore.unity.com/packages/3d/environments/dungeons/low-poly-free-dungeon-pack-191979) by GlassOfCoins.
2. Import it so that it sits in `Assets/DungeonAssetPack`.
3. Run **Tools → PCG → Set Up Dungeon Theme**.

![The dungeon with the models](Screenshots/dungeon-game.png)

Tests: **Window → General → Test Runner → EditMode**.

## Code

| Folder | What is in it |
|---|---|
| `Assets/Scripts/Core` | Generator, validator, bot and search. No `UnityEngine`; the compiler enforces it. |
| `Assets/Scripts/Game` | Turns the result into a scene: models, NavMesh, enemies, panel. |
| `Assets/Tests/EditMode` | 44 tests: determinism, solvable locks, bot, difficulty search. |

All randomness goes through one seeded generator, and each stage gets its own stream. Changing how
enemies are placed does not move the rooms.

## From v1 to v2

The first version (April 2026) scattered coins and enemies on a flat plane with `Random.Range`. The
enemy with its idle, chase and attack states comes from there. Version 2 replaces chance with rules:
the structure is planned, checked and measured. The old code and its README are in the
[first commits](https://github.com/Iremkrkmz7/PCG-Level-Generator/tree/db644d5).
