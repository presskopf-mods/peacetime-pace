# Peacetime Pace

Your colonists, colony mechs and colony animals walk several times faster while their map is safe. As soon as the mod
finds a threat on a map, everyone there walks at normal speed again. Only walking is faster; work, combat and aiming
keep their normal time.

- Version: 2.0.0
- Package id: `senorpresskopf.peacetimepace`
- Game: RimWorld 1.7 only
- Requires: [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077), loaded before this mod. No DLC
  is needed.

## Status

This is a free hobby project, provided as is. We offer no voluntary warranty and make no promise of support, updates or
compatibility with future versions. Use it at your own risk and back up your saves first. Nothing here limits liability
that cannot be excluded or limited by law, for example for intentional misconduct or gross negligence.

**Known problems:** None known.

## What gets faster

- The time a pawn needs to step into the next cell is divided by the **pace factor**, 8 by default. You can set it from 1
  (nothing is sped up) to 20. The game needs at least one tick per cell, so very high factors add less and less.
- The short waits that only pace a walk shrink to match: tying a rope, a led animal catching up, the wait at the pen,
  and with Giddy-Up 2 the talk to a mount before riding. A setting turns this off.
- **Sped up:** your colonists, mechs and animals and, by default, guests, traders and others who are not hostile to you.
- **Not sped up:** hostile pawns, wild animals and other pawns without a faction. Pen animals on your home map are sped up
  only while somebody leads them on a rope.

A faster colony gets more done: less time goes into hauling and long trips, so the game becomes easier.

## When a map counts as unsafe

The mod checks every map on its own, every 30 game ticks (half a second at normal speed). These count as a threat:

- enemies that can still fight, and hostile buildings such as turrets;
- a raid, siege or other hostile group until its last member is down or has left the map, even while it flees;
- sleeping enemies such as dormant mech clusters, and insects far from any hive (one setting each);
- anyone in a murderous rage, berserk or on a slaughter spree, whatever their faction, and manhunting animals. Social
  fights and tantrums do not count.

Enemies under fog, for example in sealed ruins, are left out until the fog lifts (setting).

A drafted colonist also stops the speed-up on their map until you undraft them (setting). While the game forces normal speed,
for example when a raid arrives, it pauses on all maps.

Up to one check can pass before a new threat takes effect, and a step that has begun keeps its shorter time.

## Button and key

- The button beside the play settings (bottom right) and the key **5** switch the speed-up off and on. You can change the
  key in the game's keyboard options ("Toggle Peacetime Pace") and hide the button in the settings.
- The button is red while the map you look at is not sped up. Its tooltip says why.
- If you switch the speed-up off, it stays off until you switch it on again.
- Normally a map is sped up again by itself once it is safe, and a fight on one map does not slow down the others. With
  "After a fight, wait for me to switch it back on", a threat on any map with your pawns or guests stops the speed-up on all
  maps until they are safe **and** you switch it back on.

## Settings

| Setting | Default |
|---|---|
| A drafted colonist puts its map on alert | on |
| Insects far from any hive count | on |
| Leave out enemies under fog | on |
| Sleeping enemies count (mech clusters, dormant garrisons) | on |
| After a fight, wait for me to switch it back on | off |
| Show the on/off button beside the play settings | on |
| Shorten rope and mount waits to match | on |
| Speed up guests of friendly factions too | on |
| Walking pace on a quiet map | 8 times normal |
| Write details to the log | off |
| While paused, check maps every … of real time | 30/60 s |
| Re-check a map for threats every … ticks | 30 |

The game names the settings file after the mod's folder. If you move from a manual copy to the Workshop version, the mod
therefore starts with default settings. To keep yours, close the game and copy `Mod_<old folder>_SpeedModMod.xml` in the
game's `Config` folder to `Mod_<new folder>_SpeedModMod.xml`.

## Compatibility

| | |
|---|---|
| Game versions | RimWorld 1.7 |
| Required mods and DLC | Harmony. No DLC is needed; tested with all of them and with none |
| Tested together with | Giddy-Up 2 - Continued, Vanilla Expanded Framework, Big and Small (Framework, Genes & More), and a list of more than 300 mods |
| Known conflicts | Out of Combat Move Speed Boost (`Murmur.OOCMoveSpeedBoost`) does the same; use one of them |
| Adding it to a running game | Possible at any time |
| Removing it from a running game | Possible. The first load without the mod logs two red errors about `OOCSpeedBoost.OOCGameComponent`; after you save once, they are gone |

Not tested: multiplayer. The mod is in English only.

When the game starts, the mod checks the places it hooks into. If a game update or another mod broke one that the speed-up
needs, the mod switches itself off, and the button's tooltip says so. The game's log names the part.

## Performance

Measured on a desktop PC with a small colony: the mod's own code takes about 3 microseconds of a game tick, which took about
a millisecond in all. Checking a map with 75 to 125 pawns and animals takes about 0.05 milliseconds, by default every 30
ticks. Pawns that arrive sooner also start their next job sooner, so the game itself has a little more to compute.

## AI usage

Claude Opus 5.5 and 5.6 (Anthropic) and gpt-6.3-astra (OpenAI) wrote the code and the texts. The preview image and the button icon were generated with GPT Image 2.5 Flare (OpenAI) through fal.ai. The maintainer chose the images, decides on features and releases, approves the texts and plays the mod in their own colony.

## Credit

The idea comes from Murmur's [Out of Combat Move Speed Boost](https://steamcommunity.com/sharedfiles/filedetails/?id=2146654275).
Peacetime Pace began as a private update of that mod. Before publication, all code, text and art that came from it was
replaced. Murmur has not reviewed this mod and does not endorse it.

## License and rights

Code we wrote is licensed under [0BSD](LICENSES/0BSD.txt), everything else we made under
[CC0 1.0](LICENSES/CC0-1.0.txt). See
[`REUSE.toml`](https://github.com/presskopf-mods/peacetime-pace/blob/main/REUSE.toml) for the license of individual files.

These licenses cover only our own material. RimWorld belongs to Ludeon Studios, and using or passing on this mod is also
subject to the [RimWorld EULA](https://rimworldgame.com/eula/). Among other things, nobody may charge for the mod.

> Portions of the materials used to create this content/mod are trademarks and/or copyrighted works of Ludeon Studios Inc. All rights reserved by Ludeon. This content/mod is not official and is not endorsed by Ludeon.

**Third-party material:** None. Harmony is a separate mod and is not included.

## Support

Bugs, questions and ideas go to the [GitHub issues](https://github.com/presskopf-mods/peacetime-pace/issues). We do not read
comments on the Steam Workshop. Security problems: see the
[security policy](https://github.com/presskopf-mods/peacetime-pace/blob/main/SECURITY.md). How to build the mod:
[BUILDING.md](https://github.com/presskopf-mods/peacetime-pace/blob/main/BUILDING.md).
