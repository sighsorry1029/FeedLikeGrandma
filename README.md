# FeedLikeGrandma

Hand-feed wild creatures to tame them, help their young grow, and raise the level of adult tames. Each meal can also restore health and extend the time a creature stays fed.

| Hand-feeding | Food and levels |
| --- | --- |
| <a href="https://i.ibb.co/bMwcTLQP/feedtotame.gif"><img src="https://i.ibb.co/bMwcTLQP/feedtotame.gif" alt="A player feeding a wild creature" width="320"></a><br>Offer a wild creature its usual food to advance taming. | <a href="https://i.ibb.co/mLRtDGb/feedwithhand.png"><img src="https://i.ibb.co/mLRtDGb/feedwithhand.png" alt="Food icons and progress above a creature" width="320"></a><br>Crouch and look at a creature to see which foods it accepts. |
| <a href="https://i.ibb.co/sddwcmmd/feedtogrow.gif"><img src="https://i.ibb.co/sddwcmmd/feedtogrow.gif" alt="A juvenile growing after a feed" width="320"></a><br>Feed a tamed juvenile to speed up growth. | <a href="https://i.ibb.co/XfLWnd4q/levelup.gif"><img src="https://i.ibb.co/XfLWnd4q/levelup.gif" alt="A tamed adult gaining a level after feeding" width="320"></a><br>Adults can gain levels up to the configured cap. |

| Feed Barrel | Taming Orb |
| --- | --- |
| <a href="https://i.ibb.co/9mjyJdDP/feedbarrel-craft.png"><img src="https://i.ibb.co/9mjyJdDP/feedbarrel-craft.png" alt="Feed Barrel selected in the Hammer build menu" width="320"></a><br>Find the barrel under Misc, Storage, or Food in the Hammer menu. | <a href="https://i.ibb.co/MxZKWv63/tamingorb.gif"><img src="https://i.ibb.co/MxZKWv63/tamingorb.gif" alt="A player capturing and releasing a tame" width="320"></a><br>Each orb carries one tame with its level, health, and inventory. |
| <a href="https://i.ibb.co/nq2MNX2m/autofeed.gif"><img src="https://i.ibb.co/nq2MNX2m/autofeed.gif" alt="A creature walking to food beside a Feed Barrel" width="320"></a><br>Leave a clear path so hungry creatures can reach the food. | <a href="https://i.ibb.co/7dfbBWQb/tamingorbs.png"><img src="https://i.ibb.co/7dfbBWQb/tamingorbs.png" alt="Filled Taming Orbs with different creature icons" width="320"></a><br>The icon shows which creature is inside. |

| BetterRiding dragons | Monstrum mounts |
| --- | --- |
| <a href="https://i.ibb.co/RpXMjN1x/dragonbiomerestriction.gif"><img src="https://i.ibb.co/RpXMjN1x/dragonbiomerestriction.gif" alt="A mounted dragon reaching a restricted biome" width="320"></a><br>Choose which biomes restrict dragon flight. | <a href="https://i.ibb.co/yFYKng0D/monstrumtamejump.gif"><img src="https://i.ibb.co/yFYKng0D/monstrumtamejump.gif" alt="A Monstrum mount jumping with its rider" width="320"></a><br>Stay in the saddle when a supported mount jumps. |

## Getting started

Install **BepInExPack Valheim 5.4.2360** and **FeedLikeGrandma** with your mod manager. For multiplayer, install the same FeedLikeGrandma version on the host or dedicated server and every client.

- **Feed by hand.** Put an accepted food on your hotbar, aim at a calm creature, and press the food’s hotbar key. One feed uses up to 10 items from that stack by default.
- **Feed from a barrel.** Stock it with food the animal accepts and keep it near the animal’s floor height. When a hungry, calm creature finds no suitable food on the ground, the barrel drops one portion for it to eat.
- **Use an orb.** Craft one at a workbench and use it on a living tame within 5 metres. To release it, aim at a nearby surface and use the filled orb from your hotbar. Each successful capture or release starts a 1-second cooldown shared by all your orbs.

## Settings

Enter a world once to generate the files under `BepInEx/config/`. In `sighsorry.FeedLikeGrandma.cfg` you can adjust the feed limit, creature level caps, breeding limits, saddle stamina and taming mead bonuses. To give a creature different foods, copy its block from `FeedLikeGrandma/feed.reference.yml` into `FeedLikeGrandma/feed.yml` and edit the copy. The server’s food rules apply in multiplayer.

When backing up a world, include `FeedLikeGrandma/orb-transactions/` from the host or server’s Valheim save folder. If an orb reports an unfinished action, use it again to check the saved result. [Orb recovery and backups](https://github.com/sighsorry1029/FeedLikeGrandma/blob/main/docs/user-guide.md#taming-orb)

## Compatibility

**AzuAutoStore** leaves barrel food on the ground for animals. With supported **EpicLoot** and **FineDining** versions, dropped stacks respect magic-item and freshness rules. Orbs preserve **ValheimCuisine** Lox milking cooldowns and **OdinHorse** armor, and respect configured **STUWard** restrictions.

[Full player guide](https://github.com/sighsorry1029/FeedLikeGrandma/blob/main/docs/user-guide.md) · [Food rule examples](https://github.com/sighsorry1029/FeedLikeGrandma/blob/main/docs/user-guide.md#yaml-configuration) · [Orb diagnostics](https://github.com/sighsorry1029/FeedLikeGrandma/blob/main/docs/user-guide.md#orb-diagnostics) · [Report an issue](https://github.com/sighsorry1029/FeedLikeGrandma/issues) · [Discord](https://discord.gg/jkcJCq2sK5)
