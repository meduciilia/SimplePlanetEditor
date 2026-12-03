# Simple Planet Editor (SPE) 0.3 — beta

An in-game planet editor for **Kerbal Space Program 1.12**. Create and change planets and moons right in the
Tracking Station — no config files by hand. SPE writes normal **Kopernicus** configs, so modders can copy them
into their own planet packs.

*Русское описание: [README_RU.md](README_RU.md) · гайд для мододелов: [GUIDE_RU.md](GUIDE_RU.md)*

## Features
- **New planets and moons**: name, parent body, look template, radius, gravity.
- **Orbits** with a live preview line on the map.
- **Edit existing bodies** (stock or from planet packs).
- **Look**: tint, own colour map, terrain (sliders or own height map), atmosphere, ocean.
- **Terrain & colour brush**: paint directly on a phantom of the planet — raise, lower, smooth, flatten, plateau,
  hills, ridges, mountain, crater, canyon, sea, erase, paint, spots, blend, colour picker. Undo with Ctrl+Z.
- **Rings**, and every ring is a **science biome** in space (x2 science by default, configurable).
- **Science**: multipliers and experiment texts (from a template body or your own).
- Checks for bad orbits (hitting the parent, leaving the sphere of influence, close neighbours).
- English and Russian interface.

## Requirements
- KSP 1.12.x
- [Kopernicus](https://github.com/Kopernicus/Kopernicus) (and ModuleManager)
- [HarmonyKSP](https://github.com/KSPModdingLibs/HarmonyKSP) — for ring science zones

## How to use
1. Open the **Tracking Station** and click the SPE button (blue planet) on the toolbar.
2. Create or pick a body, change it, press **Save**.
3. **Restart the game** — Kopernicus builds planets only while loading.

Files are written to `GameData/SimplePlanetEditor/Bodies/` (Kopernicus configs) and
`GameData/SimplePlanetEditor/Textures/` (painted maps). Examples are in `Examples/` in the source.

## Beta notes
This is a beta. Please report problems on the
[issues page](https://github.com/meduciilia/SimplePlanetEditor/issues) and attach your `KSP.log`.
Known limits: changes need a restart; Scatterer / EVE / Parallax effects are not added to new planets yet.

## Building from source
Run `build.bat` (needs the .NET SDK). Set `KSPDIR` inside it if KSP is not in the default Steam folder.

## License
[MIT](LICENSE) — free to use, change and build sub-mods on. Please keep the author credit.
