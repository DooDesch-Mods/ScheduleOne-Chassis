# Chassis - Vehicle Framework for Schedule I

> 🛟 **Need help or found a bug?** Get support at [support.doodesch.de/chassis](https://support.doodesch.de/chassis).

> 🕕 **Updates on Thunderstore:** To avoid flooding Thunderstore with small releases, I upload there at most once a day, so it can be a bit behind. If you want the newest version right away, get it from [Nexus Mods](https://www.nexusmods.com/schedule1/mods/2918) or [GitHub](https://github.com/DooDesch-Mods/ScheduleOne-Chassis/releases/latest).

📖 **API documentation:** [docs.doodesch.de/mods/chassis/api/](https://docs.doodesch.de/mods/chassis/api/)

> Drivers and passengers sit in the car where you can see them, with their hands on a steering
> wheel that turns. Chassis adds a first person view, a horn, indicators, locks and owners, and a
> base interior for the vanilla cars. Other mods build their vehicles on it.

![Version](https://img.shields.io/badge/version-1.17.0-blue)
![Game](https://img.shields.io/badge/game-Schedule%20I-purple)
![MelonLoader](https://img.shields.io/badge/MelonLoader-0.7.3+-green)
[![Discord](https://mods.doodesch.de/img/badge.svg)](https://mods.doodesch.de) [![Polyfill](https://polyfill.doomods.com/badge/chassis.svg)](https://polyfill.doomods.com/mod/chassis)

[![MLVScan Chassis.dll](https://mlvscan.com/attestations/att_RpMBzN_pPb9wXel2XAyAsPUz/badge.svg)](https://mlvscan.com/attestations/att_RpMBzN_pPb9wXel2XAyAsPUz)

![Chassis](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/header.jpg)

## Features

- Players and NPCs in a vehicle sit visibly in their seats, police included. The driver holds
  the steering wheel with both hands, and the wheel turns when you steer.
- Press V in a vehicle for a first person view from your seat. Your body stays visible below you.
  The next seat starts in the view you last used.
- Everyone seated in a vehicle turns their head where they look, in first person and in the
  chase view.
- Press G for the horn. H stays the headlights.
- The key hints at the bottom left show the vehicle's keys. While you push a vehicle they show
  Push and Let Go.
- The left and right arrow keys switch the indicators on vehicles that have indicator lamps.
  After the turn they switch off on their own.
- Each player-owned vehicle has an owner, and the owner can lock it. A locked vehicle lets in
  only its owner. Others can ride along while the owner sits inside. Other mods set the lock
  through the API. Vehicles from older saves belong to the host.
- The vanilla cars get a base interior: seats, a dashboard, a steering wheel and tinted glass,
  so you can see who sits inside.
- Every vanilla car gets a live rear-view mirror and two side mirrors. The Mirrors row in the
  graphics settings picks Off, Rear Only, Rear + Side (default) or + Nearby Cars, which also
  renders the mirrors of up to three cars within 15 m. Reflections sets how sharp they are.
- The speedometer and the rev counter move. In first person, look at a switch and left-click it:
  light switch, hazard lights, indicator stalk and the horn in the wheel centre.
- The cabin light fades on when someone gets in or out and while the car stands, and off when
  you drive. Click the dome lamp to switch between Auto, On and Off.
- Click the lid right of the centre console to open the glovebox, from the driver or the
  passenger seat. It holds 2 to 4 items, by car size, and is saved with the car.
- The vanilla cars flash their own amber indicator lamps outside. A rear without one flashes part
  of the brake light in red.
- Guns hit NPCs that sit in a car. A driver who goes down falls out, and the car stops.
- An officer who wants to search you in a car pulls you over and walks to your window. Tinted
  windows from Marco's Bodyshop lower the chance: Limo halves it, lighter tints lower it less.
- Riding and pushing the wheelchairs moved to its own mod, Rollin. Without Rollin the wheelchairs
  stay vanilla props.
- Gears, only for cars whose mod asks for them: automatic or manual, with a lever your driver's hand
  moves. All other cars drive as before. Gears were built by J1gno.
- In co-op, seats, horn, indicators, locks, owners, the cabin light, the glovebox and gears sync
  through the host.

## Controls

| Key | Action |
|---|---|
| `V` | First person view in a vehicle |
| `G` | Horn |
| `H` | Headlights (vanilla) |
| `Left arrow` / `Right arrow` | Indicator left / right. Press again to switch off. |
| `Left shift` / `C` | Gear up / down, in a car with a manual gearbox. |
| `U` | Switch a car with gears between manual and automatic. |
| `Left click` | In first person: use the switch you look at. |
| `Mouse wheel` | In first person: turn the knob or stalk you look at. |

## Screenshots

![Driver in the seat](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/01-seated-driver.jpg)

![Shifting gears](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/16-gear-first-person.jpg)

![Cabin light at night](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/11-cabin-light.jpg)

![Glovebox](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/12-glovebox.jpg)

![Working dashboard](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/09-dash.jpg)

![Indicators outside](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/10-indicators.jpg)

![First person view](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/02-first-person.jpg)

![Key hints](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/08-key-hints.jpg)

![Donk wheels from Marco's Bodyshop](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/13-donk.jpg)

## Requirements

- **Schedule I** `0.4.9f5` (IL2CPP) with **MelonLoader 0.7.3+**.
- Every player in a co-op session needs Chassis.

## Settings

`BaseInterior` (default `true`) in category `Chassis` of `UserData/MelonPreferences.cfg`. It
turns the base interior and the visible NPC drivers of the vanilla cars on or off.

`SpeedUnit` (default `kmh`) sets `kmh` or `mph` for the speedometer and the odometer.

`Mirrors` (default `2`) picks which mirrors render: `0` Off, `1` Rear Only, `2` Rear + Side,
`3` + Nearby Cars. `Reflections` (default `1`, `0` Low to `3` Ultra) sets how sharp chrome and the
mirrors reflect. Both are also in the game's graphics settings.

`GloveboxOwnStorage` (default `true`) gives the glovebox its own slots, saved in
`Chassis.glovebox`. `false` makes the lid open the vanilla trunk, and saves stay vanilla.

`StartInFirstPerson` (default `false`) starts every seat in first person. Without it, a seat starts
in the view you had when you last got out.

## For mod authors

Chassis has a public C# API in `Chassis.Api` (`ChassisApi`). With it you give a vehicle seat
profiles, a steering wheel, lids, lamps and a horn sound, sound the horn, set indicators, and
read or set owner and lock, and add your own keys to the key hints. Mods can also build their
own interior with working gauges and clickable switches, and read speed, rpm, lamps and the
odometer as telemetry, and keep an NPC that was shot slumped in its seat. A tuning API lets mods
fit parts with their own models and driving factors, set paint, rim colour, xenon, neon, window
tint, tyre smoke and horn, synced in co-op and saved with the vehicle. Profiles are JSON files in `UserData/Chassis/<vehicle code>.json`,
and a file there wins over a profile from code. Every type and member:
[API reference](https://docs.doodesch.de/mods/chassis/api/). Source:
[GitHub](https://github.com/DooDesch-Mods/ScheduleOne-Chassis).

## Community

[![DooDesch Mods on Discord](https://mods.doodesch.de/img/card.svg)](https://mods.doodesch.de)

Join the DooDesch Mods Discord: update pings, polls on what comes next, and playtests of new mods.

## License

DooDesch API License - build on the API, do not copy the code. See [LICENSE.md](https://github.com/DooDesch-Mods/ScheduleOne-Chassis/blob/main/LICENSE.md).

This mod is written with help from generative AI tools (Anthropic Claude, OpenAI Codex).

If you have fun with it, a like on the [Thunderstore page](https://thunderstore.io/c/schedule-i/p/DooDesch/Chassis/) really helps other people find it (thumbs up next to Download, you need to be logged in) - ty either way, and lemme know if anything breaks or you've got ideas
