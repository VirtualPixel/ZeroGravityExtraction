# ZeroGravityExtraction

*Zero-gravity extraction pads for R.E.P.O. Flip a pad and your whole haul floats up the chute, so you stack loot vertically instead of fighting for floor space. Host-only, the rest of the lobby needs nothing.*

Extraction points are cramped. You've got a pile of loot to hand in and a tiny pad to balance it on, and half of it tumbles off while you're wrestling the next valuable into place. This mod hands you the rest of the room: flip a pad to zero gravity and your haul floats straight up the extraction chute, so you stack it *vertically* instead of fighting over floor space.

Anything standing in an active pad lifts off and drifts with the same shimmer the zero-gravity staff leaves behind: loot, props, Semibots, enemies, all of it. Step out of the pad and it settles back down.

**Only the host needs the mod.** The host runs the physics, so the rest of the lobby watches things float whether they've installed anything or not.

![An extraction pad flipped to zero gravity](https://raw.githubusercontent.com/VirtualPixel/ZeroGravityExtraction/main/docs/extraction-zerog.gif)

## Turning a pad on

There's one small spot at the pad's grab point, and it takes two kinds of input:

- **Touch it with a head.** Hold or toss a dead Semibot head onto the spot and the pad flips. Only heads count, so a stray tumble or a chucked valuable can't trip it by accident. No mod required on your end, so this is how an unmodded lobby flips the switch. (You can turn this off in the config if you'd rather keep it grab-only.)
- **Grab it.** If you've got the mod, that same spot reads as a button. Grab it the way you'd grab the extraction button and it toggles.

The head is the key: carry it to the switch or toss it onto the spot, and a touch is enough.

## Vanilla+

Want to earn it instead? Turn on **Vanilla+**. Now the pad won't float on its own; you power it with a zero-gravity drone. Deploy one near the pad and let it clamp onto the grab point; while it's latched on with battery to spare, the pad floats and the drone drains the way it always does. Switch the drone off or run it dry and the zone drops.

![Powering a pad with a latched zero-gravity drone](https://raw.githubusercontent.com/VirtualPixel/ZeroGravityExtraction/main/docs/drone-zone.gif)

## What floats

Five toggles, all on by default: Valuables, Items, Weapons, Players (Semibots) and Enemies. Switch off whatever you'd rather keep nailed to the floor.

## Config

- **Enabled**: master switch for the mod.
- **Vanilla+**: off by default; on swaps the touch/grab pad for the drone-powered zone.
- **Non-host button**: lets anyone flip a pad by touching the spot with a dead Semibot head. On by default; turn it off to keep toggling to modded players grabbing it.
- **Valuables / Items / Weapons / Players / Enemies**: what gets lifted.
- **LogLevel**: Off unless you're chasing a problem.

## Contact

| Purpose | Where |
|---|---|
| Bug reports and suggestions | [GitHub Issues](https://github.com/VirtualPixel/ZeroGravityExtraction/issues) |
| Questions, test builds, or just hanging out | [Vippy's Discord](https://discord.gg/kKqhck2NrP) |
| R.E.P.O. modding in general | [R.E.P.O. Modding Server](https://discord.gg/9fDzZ9sk95) |

Everything I make stays free. If one of these mods made your runs better and you feel like
saying thanks, there is a [Ko-fi](https://ko-fi.com/vippydev).
