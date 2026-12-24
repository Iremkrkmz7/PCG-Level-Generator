**English** | [Türkçe](BOT-REPORT.tr.md)

# Bot report: 4000 maps

Mission graph mode, seeds 1 to 1000 for each level. For a smaller run inside Unity:
**Tools → PCG → Bot Report (1000 maps)**.

| Level | Maps | Invalid | Finished | Target caught | Measured caught | Unfinishable | Time (median) | Time (slowest 10%) | Times seen | Time being chased | Rooms visited | Example caught seeds |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | 1000 | 0 | 95.1% | 5% | 4.9% | 0 | 21.5 s | 33.1 s+ | 6.7 | 45% | 49% | 11, 12, 34, 50, 59 |
| 2 | 1000 | 0 | 90.8% | 10% | 9.2% | 0 | 25.1 s | 37.9 s+ | 8.0 | 41% | 48% | 12, 33, 34, 42, 75 |
| 3 | 1000 | 0 | 84.7% | 15% | 15.3% | 0 | 28.4 s | 42.7 s+ | 8.4 | 37% | 46% | 12, 28, 29, 42, 45 |
| 4 | 1000 | 0 | 79.1% | 20% | 20.9% | 0 | 31.8 s | 44.8 s+ | 9.0 | 37% | 47% | 11, 12, 22, 25, 29 |

![Target and measured difficulty](difficulty.png)

- **Times seen:** how often an enemy started a chase, average per run.
- **Time:** finished runs only. One run in ten took longer than the "slowest 10%" value.

## Findings

1. **Every map can be finished.** The bot never got stuck. When it lost, it was caught.
2. **The key room is where it gets caught.** In 300 maps each of levels 1 and 4, 29 of 30 and 37 of 39
   catches happened within 3 cells of the key, while the bot was picking it up and turning back.
3. **Levels used to get longer but not harder. That is fixed.** With an enemy speed of 2.2 on every
   level, the bot was caught on 11.5 to 13% of maps on all four. Trying settings one at a time
   (300 maps each) showed why: on level 4, doubling the enemy budget barely moved the number
   (13.3% → 13.7%), while raising speed to 2.8 took it to 49.3%. Speed now rises with the level
   (`LevelSpeedScale`), and each level lands within 1 point of its target (`LevelTargetCaught`).

The targets (5, 10, 15, 20%) are a design choice, and the speed factors were tuned to meet them.
Finding 2 was measured with the old speeds.

## Limits

The bot knows the whole map and does not lure enemies. It takes the least dangerous route to its goal.
The comparison below covers only 30 maps of level 1.

## Compared with the real game

> This table was made before the speed change, with enemy speed 2.2. With the new speed (1.69) the run
> was stopped by hand after 19 maps: 17 of 19 had the same outcome. The game finished 17 and the
> simulation 19 (seeds 3 and 5 differed).

The same bot also played 30 maps of level 1 in Unity, with NavMesh, real enemies and 3x speed.
**Tools → PCG → Measure Bot In Game (30 maps)**.

| | In game | In simulation |
|---|---|---|
| Finished | 26 / 30 | 28 / 30 |
| Same outcome | 24 / 30 | |
| Time (maps finished in both) | 1.12x the simulated time | 1 |

- **The overall rate is close, single maps are not always.** Six maps ended differently
  (seeds 3, 4, 5, 16, 23, 24). A frame or two can decide a catch.
- **The game does not play out identically every time,** because physics depends on frame rate.
  Use these numbers as an average over many maps, not as a verdict on one.
- The simulation is slightly optimistic: the game takes 12% longer and finishes a little less often.
