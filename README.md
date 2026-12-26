# Nuclear Option Cosmetic Enhancement

An unofficial fan mod, not made or endorsed by Shockfront Studios.

> **Work in progress.** This mod is still being developed. So far it covers four aircraft, their cockpits and the munitions listed below. The other aircraft, vehicles, ships and buildings still look as they do in the game. Nothing is final: things that are already in may still change.
>
> **Made entirely by AI.** The models, paint, code, sounds, pictures and texts of this mod were all made by AI assistants. A person chose the direction, gave feedback and decided what went in.

![The Vortex, Chicane, Vagrant and Brawler](docs/img/banner.jpg)

Free mods that change looks and sound only: four aircraft with their cockpits, the missiles, bombs and rockets, their smoke and their motors. The game (on a server, the server) still decides flight, weapons, sensors, damage and hits, and other players need nothing.

**[Download everything (one zip)](../../releases/latest/download/NuclearOption_CosmeticEnhancement.zip)**

## Before and after

Left is the game, right is the mod. All pictures are Blender renders, with the same camera and light for both. **[Compare them with a slider on the project page](https://randomrandomrando.github.io/NuclearOption-CosmeticEnhancement/)**.

![Chicane, the game on the left, the mod on the right](docs/img/ba_chicane_mid.jpg)
![Vortex, the game on the left, the mod on the right](docs/img/ba_vortex_nose.jpg)
![Brawler, the game on the left, the mod on the right](docs/img/ba_brawler_nose.jpg)
![Vagrant, the game on the left, the mod on the right](docs/img/ba_vagrant_nose.jpg)

### Flare doors

On the Chicane and the Vortex the dispenser sits behind two doors. They snap open when you drop flares, and the cells empty as you use them.

![Chicane flare dispenser, the game's painted grid on the left, shut doors on the right](docs/img/ba_chicane_door.jpg)
![The open doors of the Chicane and the Vortex, with full cells](docs/img/doors_open.jpg)

### Cockpits

![Chicane cockpit, before and after](docs/img/ba_pit_chicane.jpg)
![Vortex cockpit, before and after](docs/img/ba_pit_vortex.jpg)
![Brawler cockpit, before and after](docs/img/ba_pit_brawler.jpg)
![Vagrant cockpit, before and after](docs/img/ba_pit_vagrant.jpg)

### Smoke

- **Launch smoke:** StratoLance R9 launchers on land fill their surroundings with smoke that is simulated live. The exhaust strikes the ground and spreads, tears up dust in the colour of the soil, and drifts with the wind. It flows around buildings, clouds from several launches roll into each other, and rotors blow it away. The sun lights it from one side and leaves it dark underneath.
- **Missile trails:** many modern missiles burn propellant that leaves little smoke, so most trails are thin and fade fast. At altitude they grow thicker.
- **Explosions high up:** where the air is thin, warheads make a short flash and a clear bubble instead of rolling smoke.

The launch smoke has its own settings, for example fewer puffs for slower PCs: `BepInEx/config`, in the file for launch smoke.

### Munitions, all to one scale

![29 missiles, rockets and bombs in side view with their lengths](docs/img/munitions.jpg)

<details><summary>Every munition, before and after</summary>

![Larger missiles, before and after](docs/img/ba_munitions_1.jpg)
![Smaller missiles and rockets, before and after](docs/img/ba_munitions_2.jpg)
![Bombs, before and after](docs/img/ba_munitions_3.jpg)

</details>

## What is in it

| Folder | What it does |
| --- | --- |
| ChicaneHD, ChicaneCockpit | SAH-46 Chicane, outside and both seats |
| VortexHD, VortexCockpit | Vortex, outside and cockpit |
| BrawlerHD, BrawlerCockpit | A-19 Brawler, outside and cockpit |
| VagrantHD, VagrantCockpit | Vagrant, outside and both seats |
| MissilesHD, MunitionsHD | missiles, bombs and rockets, with smoke trails and motor sounds after their real counterparts; quieter blasts high up; flares light up their surroundings at night, on every aircraft; smoother turning of other players' missiles on your screen |
| LaunchSmoke | live simulated smoke and dust at StratoLance R9 launchers |

Want only one aircraft? Copy just its two folders. Each works alone.

## Install

1. Download [BepInEx 5 (x64)](https://github.com/BepInEx/BepInEx/releases) and unpack it into the game folder. Start the game once, then close it.
2. Copy the folders inside `plugins` of the zip into `Nuclear Option\BepInEx\plugins`.
3. Start the game.

**First start:** the plugins build the finished parts from your own copy of the game, once, into a folder named `built` beside each plugin. Until that is done you see the game's own, for up to about a minute per aircraft. Do not share the `built` folders: they contain Shockfront's work.

**Update:** delete the old mod folders, then copy the new ones. **Remove:** delete the folders. In flight, Ctrl+F5 to Ctrl+F11 switch each mod off and on.

Blueprinter is not needed. If you use it, both work together from version 0.9.1 on.

## Good to know

- **Tested with** game version 0.35.4 and BepInEx 5.4.23.4 on Windows, in single player. A game update can break parts of the mod; those parts then show the game's own look until the mod is updated.
- **Disk space:** about 5 GB for everything, half of it built on first start.
- **Performance:** the models and pictures are much larger than the game's. On a PC with little memory, install only the aircraft you fly.
- **Something looks wrong?** Open an issue on the project's GitHub page. Name the aircraft and paint scheme, say what you see, and attach `BepInEx\LogOutput.log` and a screenshot. Your Windows user name can appear in that log, so remove it first if you want.

## Whose is what

The download holds none of the game's own model, picture or sound files. The aircraft and weapons are Shockfront's designs, and our panel lines and markings, redrawn or sharpened, follow the game's layout. Everything based on those designs remains Shockfront's, as section 5.3 of the game's licence says; we claim nothing in it. Our own work is the added parts, the added paint and the plugin code.

## Licence

Our own work: share it, change it, give credit, do not sell it. Models and paint are under CC BY-NC 4.0, the code under PolyForm Noncommercial 1.0.0. Details and limits: LICENSE.md.

This project is an unofficial community modification and is not affiliated with, sponsored by, or endorsed by Shockfront Studios Pty Ltd. Original Nuclear Option assets, vehicle designs, audio, and code are Copyright Shockfront Studios Pty Ltd 2026. All rights reserved. Nuclear Option, the Nuclear Option logo, Shockfront Studios, the Shockfront Studios logo, and all associated logos, illustrations, images, names, vehicles, aircraft, locations, weapons, characters, and the distinctive likeness thereof, are either ® or ™, and/or © Shockfront Studios Pty Ltd, variably registered around the world. Developed and published by Shockfront Studios Pty Ltd. All other trademarks, logos, and copyrights are property of their respective owners.

BepInEx (LGPL-2.1) is a separate download and not included.
