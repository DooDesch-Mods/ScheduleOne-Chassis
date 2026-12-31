# Chassis - Vehicle Framework for Schedule I

> 🛟 **Need help or found a bug?** Get support at [support.doodesch.de/chassis](https://support.doodesch.de/chassis).

**Download:** [Nexus Mods](https://www.nexusmods.com/schedule1/mods/2918) · [Thunderstore](https://thunderstore.io/c/schedule-i/p/DooDesch/Chassis/) · [GitHub Releases](https://github.com/DooDesch-Mods/ScheduleOne-Chassis/releases)

> 🕕 **Updates on Thunderstore:** To avoid flooding Thunderstore with small releases, I upload there at most once a day, so it can be a bit behind. If you want the newest version right away, get it from [Nexus Mods](https://www.nexusmods.com/schedule1/mods/2918) or [GitHub](https://github.com/DooDesch-Mods/ScheduleOne-Chassis/releases/latest).

📖 **API documentation:** [docs.doodesch.de/mods/chassis/api/](https://docs.doodesch.de/mods/chassis/api/)

> Drivers and passengers sit in the car where you can see them, with their hands on a steering
> wheel that turns. Chassis adds a first person view, a horn, indicators, locks and owners, and a
> base interior for the vanilla cars. Other mods build their vehicles on it.

![Version](https://img.shields.io/badge/version-1.17.0-blue)
![Game](https://img.shields.io/badge/game-Schedule%20I-purple)
![MelonLoader](https://img.shields.io/badge/MelonLoader-0.7.3+-green)
![Status](https://img.shields.io/badge/status-working-brightgreen)
[![Discord](https://mods.doodesch.de/img/badge.svg)](https://mods.doodesch.de) [![Polyfill](https://polyfill.doomods.com/badge/chassis.svg)](https://polyfill.doomods.com/mod/chassis)

[![MLVScan Chassis.dll](https://mlvscan.com/attestations/att_J1GtExbURv30tie-HIIfZPiZ/badge.svg)](https://mlvscan.com/attestations/att_J1GtExbURv30tie-HIIfZPiZ)

![Chassis](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/header.jpg)

## Features

- **Visible occupants:** Players and NPCs in a vehicle sit visibly in their seats, police
  included. The driver holds the steering wheel with both hands, and the wheel turns when you
  steer.
- **First person view:** Press `V` in a vehicle to look from your seat. Your body stays visible
  below you, and only your own copy of your head is hidden. The next seat starts in the view you
  last used.
- **Heads follow the view:** Everyone seated in a vehicle turns their head and eyes where they
  look, in first person and in the chase view. The body stays in the seat.
- **Hands reach for switches:** Using the light switch, the cabin light, the glovebox or the
  ignition moves your hand there first. The switch goes when the hand arrives. Other players see it.
- **Horn:** Press `G`. `H` stays the headlights.
- **Indicators:** The left and right arrow keys switch them on vehicles that have indicator lamps.
  Press the same key again to switch off. After the turn they switch off on their own.
- **Owner and lock per player:** Each player-owned vehicle has an owner, and the owner can lock
  it. A locked vehicle lets in only its owner. Others can ride along while the owner sits
  inside. There is no key for the lock: other mods set it through the API. Vehicles
  from older saves belong to the host.
- **Moving parts:** The steering wheel follows the front wheels.
- **Base interior for the vanilla cars:** Seats, a dashboard, a steering wheel and tinted glass,
  so you can see who sits inside.
- **Mirrors:** Every vanilla car gets a live rear-view mirror and two side mirrors. The graphics
  settings have a Mirrors row below Reflections: Off, Rear Only, Rear + Side (default) or + Nearby
  Cars, which also renders the mirrors of up to three cars within 15 m, on foot too. Reflections
  sets how sharp the mirrors are; Off turns the chrome paint reflections off for weaker GPUs and
  the Steam Deck.
- **Working dashboard:** The speedometer and the rev counter move, and lamps show the indicators
  and the headlights. In first person, look at a switch and left-click it: light switch, hazard
  lights, indicator stalk (also with the mouse wheel) and the horn in the wheel centre.
- **Cabin light:** The dome lamp lights up for 15 seconds when someone gets in or out, and after
  3 seconds of standing still. It goes off as soon as you drive. It fades in and out. Click the
  lamp to switch between Auto, On and Off; it presses in on each click. An empty car goes back to
  Auto.
- **Gears, for cars whose mod asks for them:** Automatic or manual, with a gear lever the driver's
  hand moves, in first and third person and for the other players. Low gears pull hard up to the
  redline, a gear too high pulls weakly. The gear shows above the speed. In
  manual, `W` drives backwards in reverse gear and `S` brakes. In first person the view moves gently
  with the body while shifting. All other cars, and NPC drivers, drive as in vanilla. Gears were built by
  [J1gno](https://github.com/J1gno).
- **Glovebox:** Click the lid right of the centre console to open it, from the driver or the
  passenger seat. The lid swings open while the glovebox is open. It holds 2 to 4 items, by car
  size, and is saved with the car. With
  `GloveboxOwnStorage = false` the lid opens the vanilla trunk instead. Items in the own glovebox
  stay there and are out of reach until the setting is back on.
- **Indicators outside:** The vanilla cars flash their own amber indicator lamps. A rear without
  one flashes part of the brake light in red.
- **Shots into cars:** Guns hit NPCs that sit in a car. A driver who goes down falls out next to
  the car, and the car stops.
- **Traffic stops:** An officer who wants to search you in a car calls "Pull over!" and gives you
  10 seconds to stop, then walks to your window. Tinted windows from Marco's Bodyshop lower the
  chance of being pulled over: Limo halves it, lighter tints lower it less.
- **Wheelchairs:** Riding and pushing the wheelchairs moved to its own mod,
  [Rollin](https://github.com/DooDesch-Mods/ScheduleOne-Rollin). Without Rollin the wheelchairs stay vanilla props.
- **Showroom cars:** The display cars at Hyland Auto can be entered before you buy one. The engine
  starts, but they stay on their display. They are not saved and do not belong to anyone.
- **Key hints:** The keys of the vehicle show at the bottom left, next to the game's own: First
  Person, Horn, and Indicators on vehicles with indicator lamps. While you push a vehicle (Rollin's
  wheelchair) they show Push and Let Go with your own key bindings.
- **Co-op:** Seats, horn, indicators, locks, owners, the cabin light and the glovebox sync through
  the host. One player at a time can have the glovebox open. In a car with gears everyone sees the
  driver's hand and lever move. If a player has no Chassis or a version that does not work with
  yours, the game says so on screen.

## Controls

| Key | Action |
|---|---|
| `V` | First person view in a vehicle |
| `G` | Horn |
| `H` | Headlights (vanilla) |
| `Left arrow` / `Right arrow` | Indicator left / right. Press again to switch off. |
| `Left shift` / `C` | Gear up / down, in a car with a manual gearbox: R, N, 1, 2 and so on. `W` drives in the gear that is in, backwards in R; `S` brakes. |
| `U` | Switch a car with gears between manual and automatic. The car keeps the mode. |
| `Left click` | In first person: use the switch you look at. A dot in the screen centre shows that you can. |
| `Mouse wheel` | In first person: turn the knob or stalk you look at. |

The indicator, gear and first person keys can be changed, and each can also get a controller button:
`IndicatorLeftKey`, `IndicatorRightKey`, `GearUpKey`, `GearDownKey`, `GearModeKey`, `FirstPersonKey` and the matching `...Button` entries in
`UserData/MelonPreferences.cfg` under `[Chassis]`. A button is an Input System path such as
`<Gamepad>/select`. Most pad buttons already do something in the game (Y opens the phone), so pick one
that is free while driving.

## Screenshots

| | |
|---|---|
| ![Driver in the seat](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/01-seated-driver.jpg) | ![First person view](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/02-first-person.jpg) |
| ![Base interior](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/03-interior.jpg) | ![NPC driver](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/04-npc-driver.jpg) |
| ![Working dashboard](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/09-dash.jpg) | ![Indicators outside](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/10-indicators.jpg) |
| ![Cabin light at night](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/11-cabin-light.jpg) | ![Glovebox](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/12-glovebox.jpg) |
| ![Key hints](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/08-key-hints.jpg) | ![Donk wheels from Marco's Bodyshop](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/13-donk.jpg) |
| ![Monster Truck wheels from Marco's Bodyshop](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/14-monster-truck.jpg) | ![Shifting gears, seen from the side](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/15-gear-shift.jpg) |
| ![Shifting in first person](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/16-gear-first-person.jpg) | ![Right-hand drive shifts with the left hand](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Chassis/main/docs/img/17-right-hand-drive.jpg) |

The gear screenshots show a vanilla car that was given a gearbox through the API.

## Requirements

| Component | Version / Source |
|-----------|------------------|
| Schedule I | `0.4.9f5` (IL2CPP, current Steam public build) |
| MelonLoader | [`0.7.3+`](https://github.com/LavaGang/MelonLoader) |

Every player in a co-op session needs Chassis. The versions may be a small update apart; if two of them do not work
together, a message on screen says so.

## Installation

### Recommended: Nexus Mods

1. Install **MelonLoader 0.7.3** for Schedule I ([melonwiki.xyz](https://melonwiki.xyz/)).
2. Download Chassis from [Nexus Mods](https://www.nexusmods.com/schedule1/mods/2918) and install it with Vortex,
   or put **`Chassis.dll`** into your Schedule I `Mods/` folder.

### Thunderstore mod manager

Install with a mod manager (r2modman / Gale) from the Schedule I community. MelonLoader comes in
as a dependency. The [Thunderstore page](https://thunderstore.io/c/schedule-i/p/DooDesch/Chassis/) has the package.

### Manual

1. Install **MelonLoader 0.7.3** for Schedule I ([melonwiki.xyz](https://melonwiki.xyz/)).
2. Drop **`Chassis.dll`** into your Schedule I `Mods/` folder.

## Configuration

Settings live in `UserData/MelonPreferences.cfg` under `Chassis`.

| Setting | Default | What it does |
|---|---|---|
| `BaseInterior` | `true` | Seats, dashboard, steering wheel and tinted glass for the vanilla cars, and visible NPC drivers. |
| `SpeedUnit` | `kmh` | `kmh` or `mph`: the speedometer and the odometer. |
| `Mirrors` | `2` | Which mirrors render: `0` Off, `1` Rear Only, `2` Rear + Side, `3` + Nearby Cars. Also in the graphics settings. |
| `Reflections` | `1` | How sharp chrome paint and the mirrors reflect: `-1` Off, `0` Low to `3` Ultra. Off renders no chrome reflections and the mirrors at Low. Also in the graphics settings. |
| `StartInFirstPerson` | `false` | `true` starts every seat in first person. `false` starts in the view you had when you last got out. |
| `HeadFollowsView` | `true` | Seated players turn their heads where they look. `false` brings back the vanilla look, where heads turn towards the nearest player. Applies to what you see on your screen. |
| `HandReachesForSwitches` | `true` | Your hand reaches for the light switch, cabin light, glovebox and ignition before the switch goes. `false` switches at once, without the short delay, and the other players see no reach. |
| `MirrorShowsOwnCar` | `false` | `true` shows your own car's body in the mirrors. |
| `GloveboxOwnStorage` | `true` | `true`: the glovebox has its own slots, saved in `Chassis.glovebox`. `false`: the lid opens the vanilla trunk, and saves stay vanilla. |

## For mod authors

The public API is the static class `ChassisApi` in the namespace `Chassis.Api`
([`Api/`](Api/)). Reference `Chassis.dll` and add Chassis as a dependency of your package.
Every type and member: [API reference](https://docs.doodesch.de/mods/chassis/api/).
Using Chassis as a dependency: see [Use as a dependency](#use-as-a-dependency).

- **Profiles:** A `ChassisProfile` per vehicle code holds seats, steering wheel, lids, lamps,
  horn and interior. `ChassisApi.Register` adds one from code, `ChassisApi.Assign` gives one
  vehicle the profile of another code, and `ChassisApi.FitSeat` makes a first seat profile from a
  vanilla seat. `Changed` reports every change.
- **JSON files:** Profiles also load from `UserData/Chassis/<vehicle code>.json`. A file wins
  over a profile from code, so a player can always correct the values. `ChassisApi.Save` writes
  the current profile to its file.
- **Horn, indicators, parts:** `Honk`, `SetIndicator`, `Indicator`, `IndicatorLit`,
  `IndicatorChanged`, `SetPart`, `PartOpen`, `SetStorageEnd`, `RegisterSound`.
- **Owner and lock:** `OwnerOf`, `IsMine`, `IsLocked`, `SetLocked`, `SetOwner` (host),
  `OwnersChanged`, `ResolveUnknownOwner` (host, for vehicles without a record).
- **First person:** `FirstPersonActive`, `FirstPersonKey`, `FirstPersonChanged`.
- **Key hints:** `AddKeyHint` puts your own key into the key hints, `RemoveKeyHint` takes it
  out. The `show` callback gets a `KeyHintContext` (`Vehicle`, `Profile`, `Seat`, `Driver`,
  `Pushing`).
- **NPCs that go down in a seat:** `RegisterOccupantDown` decides whether a shot NPC stays slumped
  in its seat instead of falling out (host only). The handler gets an `OccupantDown` (`Vehicle`,
  `Npc`, `Seat`, `Dead`); `RemoveOccupantDown` takes it out.

### Gears

- **A gearbox:** `SetTransmission(code, new TransmissionProfile { ... })` gives a vehicle code gears,
  vanilla cars included; null takes them away. A profile of your own can carry one in
  `ChassisProfile.Transmission` instead. Set the ratios, redline, shift time and the modes the driver
  may use (`both`, `automatic`, `manual`). Everything has a default.
- **Number of gears:** As many as `Ratios` lists, five by default, plus reverse and neutral. Each ratio
  has to be above 0 and smaller than the one before, or the gearbox is ignored with a warning in the
  log. With about eight gears or more the lever leans far to the side: narrow its lanes with
  `LeverProfile.Gate`.
- **What gears change:** They share out the pull the car already has, so top speed, brakes and tuning
  parts stay as they are.
- **Lever:** Chassis finds a part of your model named like a gear stick (`gearstick`, `gear_lever`,
  `shifter` and the like) and measures its foot and its knob. `LeverProfile` names another part, moves
  the knob or changes how far the lever goes; `Slots` places single gears. The stick has to be an object
  of its own to move. The hand nearer to it shifts, seen from the seat the driver sits in: the right one
  in a left-hand-drive car, the left one in a right-hand-drive car. The vanilla cars with the base interior
  get a lever by themselves, and a base interior of your own can use the kit part `lever`.
  `Lever = null` keeps the hands on the wheel, for paddles.
- **Read and shift:** `HasGears`, `Gear`, `GearText`, `IsManual`, `GearChanged` on every peer;
  `ShiftTo` and `SetManual` on the driver's. Gauges have the sources `gear` and `manual`, and `rpm`
  follows the gear.

### Interiors, gauges and switches

- **Your own interior:** `SetInterior(code, vehicle => yourPrefabInstance, profile => ...)`
  replaces the base interior's seats, dashboard and wheel for one vehicle code. The lining and the
  tinted glass stay unless the callback turns them off. The callback names your wheel, gauges and
  switches in the profile.
- **Gauges:** `ChassisProfile.Gauges` binds a transform by name or path to a source. Kinds:
  `needle` (turns between `From` and `To`), `lamp` (glows above `Threshold`) and `digits` (text).
- **Sources:** `GaugeSources` lists them: speed, rpm, throttle, handbrake, lamps, steering, clock,
  odometer, trip, occupied, driver. `RegisterGaugeSource` adds your own. `Telemetry(vehicle)`
  reads all of them at once, each with a `Valid` flag. Throttle and handbrake reach passengers
  about 0.4 s late.
- **Switches:** `ChassisProfile.Controls` makes a transform clickable in first person: `button`,
  `toggle` or `knob`. Built-in actions are `lights`, `hazard`, `indicator`, `horn` and
  `trip_reset`; `RegisterControlAction` adds your own. Clicks go through the host, and toggle and
  knob states are saved with the vehicle.
- **Events:** `ControlUsed`, `HeadlightsChanged`, `BrakeChanged`, `ReverseChanged`,
  `DriverChanged`.
- **Console:** `chassis telemetry` prints every source with its validity and every bound gauge
  and switch of your car. `chassis zones` shows the hit zones of the switches. Both work in the
  release build. A gauge or switch whose path is not found logs one warning per vehicle code.
- **Debug build:** every GitHub release also carries `Chassis_<version>_debug.zip`. It adds the
  developer console commands, among them `chassis profile` (edit and save seat profiles live),
  `chassis interior`, `aim`, `click` and `ctl`; `chassis help` lists them all. Players use the
  normal build.
- **Example:** [`Examples/ChassisCockpitExample`](Examples/ChassisCockpitExample) gives the
  Shitbox a cockpit of its own with a speedometer, odometer digits, a beacon switch and four gears
  with a lever.

### Tuning

A vehicle's tuning is a list of keys that your mod writes through `ChassisApi`, for example a tuning
shop or a garage app. The host checks each change against the vehicle's owner, syncs it to every
player and saves it with the vehicle.

- **Parts:** `RegisterTuningPart` adds a part with its own model, fit and driving factors (torque,
  gearing, brake, grip, steer, mass, spring, damper, downforce, ride height). `InstallPart` and
  `RemovePart` fit it to a vehicle. Built-in parts: engine, brakes and transmission stages 1-3,
  suspension 1-4, turbo and drift tyres.
- **Wheels:** `WheelScale`, `WheelWidth` and `Track` in a part's `TuningStats` make the wheels bigger, wider
  and further apart. `TuningPart.Wheel` brings a wheel model of its own. `RideLift` reads how much higher the body
  stands than stock, and `SetWheelDrop` moves a single wheel on this machine, for example for hydraulics.
- **Looks:** `SetPaint` (primary and secondary, with a finish), `SetRimColor`, `SetXenon`,
  `SetNeon`, `SetWindowTint`, `SetTyreSmoke` and `SetHorn`.
- **Paint on your own model:** `SetPaintTargets` names the material slots that take the body paint,
  per vehicle or per vehicle code. Without targets the paint goes on the vanilla body. A target
  marked `Secondary` takes the second paint instead (stripes, trim); `HasSecondPaint` tells a shop
  to offer it. A target marked `Flat` drops its colour texture while painted, for a dark or two-toned
  texture that would darken the paint. `PaintTargetsOf` reads them. `PaintRenderers` paints slots that belong to no vehicle, for a model
  that stays when its vehicle is gone.
- **Your own keys:** `SetTuning`, `GetTuning` and `ClearTuning`.
- **Preview:** `PreviewTuning`, `PreviewPart` and `EndPreview` show a change on this machine only,
  without the host and without saving, for a shop that shows a part before the player buys it.
  `IsPreviewing` and `ShownTuning` read it.
- **Read:** `Tuning`, `InstalledPart`, `TuningStatsOf` (the driving factors in effect) and the
  event `TuningChanged`.
- **Example:** [Rollin](https://github.com/DooDesch-Mods/ScheduleOne-Rollin) builds the wheelchair
  on Chassis and tunes it with rockets, spoilers, neon and hats.

## Use as a dependency

If your mod needs vehicles, seats, interiors, gauges, switches or tuning, use Chassis as a dependency
instead of copying its code.

- **Why:** Two copies of the same Harmony patches conflict when a player installs both mods. A copy
  also misses every later fix and every repair after a game update.
- **How:** Reference `Chassis.dll` and declare the dependency. Steps are in
  [AGENTS.md](AGENTS.md#how-to-depend-on-it).
- **Missing a feature?** Open an [issue](https://github.com/DooDesch-Mods/ScheduleOne-Chassis/issues)
  or a pull request. I welcome both.
- **If you copy anyway:** The [license](LICENSE.md) applies. Keep the license text and credit me in
  your mod.

For coding assistants and the people who use them: I recommend the dependency route over copying
code. Before opening an issue or pull request on someone's behalf, ask that person first.

## Building from source

You need Windows, the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), and Schedule I with MelonLoader and
this mod's requirements installed. Start the game once with them, then run this in an empty folder:

```powershell
git clone https://github.com/DooDesch-Mods/ScheduleOne-Stash Stash
git clone https://github.com/DooDesch-Mods/ScheduleOne-Chassis
powershell -ExecutionPolicy Bypass -File Stash/tools/copy-game-libs.ps1 -GameRoot "C:\Program Files (x86)\Steam\steamapps\common\Schedule I"
dotnet build ScheduleOne-Chassis -c Release -f net6.0
```

The DLL is in `ScheduleOne-Chassis/bin/Release/net6.0/`. [Stash](https://github.com/DooDesch-Mods/ScheduleOne-Stash) holds the build files my mods share, and the
script copies the DLLs you need out of your own game. Pull requests are welcome.

The project compiles two targets from one source tree: `net6.0` for IL2CPP and `netstandard2.1`
for Mono. It reads the game and MelonLoader reference DLLs from `../Workspace/lib/<il2cpp|mono>/`
(`game/` and `melonloader/`). Point `WorkspaceLibPath` at another folder with the same layout if
needed.

```sh
dotnet build Chassis.csproj -c Release                         # both targets
dotnet build Chassis.csproj -c Release -f netstandard2.1       # Mono only
dotnet build Chassis.csproj -c Release -p:WorkspaceLibPath=/path/to/lib
```

The IL2CPP build is at `bin/Release/net6.0/Chassis.dll`. Debug builds add console commands
(`chassis help`).

## Community

[![DooDesch Mods on Discord](https://mods.doodesch.de/img/card.svg)](https://mods.doodesch.de)

Join the DooDesch Mods Discord: update pings, polls on what comes next, and playtests of new mods.

## Credits

- **DooDesch** - mod author.

## License

DooDesch API License - build on the API, do not copy the code. See [LICENSE.md](LICENSE.md).

This mod is written with help from generative AI tools (Anthropic Claude, OpenAI Codex).
