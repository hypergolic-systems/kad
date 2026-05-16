# KAD — Kerbal Assembly Designer

A Kerbal Space Program mod that overhauls the in-editor (VAB / SPH) assembly
experience, drawing on ideas from KSP2, Satisfactory, Factorio, and CAD
systems like Onshape.

The screen-space UI is rendered through [Dragonglass][dg], so the editor
becomes a Svelte web app overlaid on the live KSP scene rather than a stock
IMGUI panel.

Targets KSP 1.12.5. .NET Framework 4.8 / Mono. Early in development.

[dg]: https://github.com/hypergolic-systems/dragonglass

## Build

```
DRAGONGLASS_PATH=~/dev/dragonglass just install ~/path/to/KSP
```

Builds the mod zip and deploys it under `GameData/Kad/` in the target KSP
install.
