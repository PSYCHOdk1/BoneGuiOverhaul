# BoneGUI Overhaul (BONELAB)

A modular VR GUI overhaul mod for **BONELAB** (Patch 6 / MelonLoader / BoneLib), starting with a complete redesign of the **Avatar Selection Menu** across both the floating **PopUpMenu** and the **BodyMall** kiosk.

## Features

- **Dual Adaptive VR Layouts**
  - **PopUpMenu**: Wide landscape layout (`1280×780`) with a right-hand Detail & BodyLog drawer, custom laser pointer beam, and exact visual screen-bounds cursor clipping.
  - **BodyMall**: Vertical portrait layout (`880×1240`) fitted to the physical BodyMall monitor with a bottom Detail & BodyLog dock.
- **Fast Organization & Discovery**
  - **Tabs**: `ALL`, `FAVS` (unlimited favorites), `RECENT`, `VANILLA`, `MODDED`, `PACKS` (drill-down by mod pack), and `TAGS`.
  - **Search + Built-in VR Keyboard**: Live substring search across avatar titles, packs, authors, and tags.
  - **Sorting & Filters**: Default sorted by **Pack**, plus Name, Recent, Most Used, Install Date, Author, Height, Strength, Speed, Agility, Mass, Size presets (`Tiny` / `Std` / `Giant`), and Locked toggle.
- **Fast Parallel HD 3D Portrait Baker**
  - Renders crisp `384×256` (`3:2`) `LOD 0` / `Mip 0` studio portraits with seamless slot-matched backgrounds, `RectMask2D` edge clipping (so T-pose arms never cut off mid-card), and 3-point lighting.
  - **8-booth parallel studio + 4-slot batched GPU capture + off-thread lossless PNG encoding** bakes hundreds of avatars in seconds and caches them locally in `UserData/BoneGuiOverhaul/IconCache/`.
  - First-time prompt when opening the menu with no cached icons lets you bake all portraits upfront or auto-bake lazily as you browse.
- **Computed Avatar Stats**: Height, Mass, Strength (`STR`), Speed (`SPD`), Agility (`AGI`), and Vitality (`VIT`) bars in both PopUpMenu and BodyMall.
- **BodyLog Editing From Anywhere**: Assign any avatar to BodyLog slots `1–6` directly from either the PopUpMenu or BodyMall, live-synced to your `PullCordDevice` and save file.
- **VR Ergonomics**
  - **B / Y button** closes the PopUpMenu UI without accidentally selecting hovered buttons.
  - **Trigger** selects UI buttons without closing the menu on miss-clicks.
  - Large VR-friendly `PREV PAGE` / `NEXT PAGE` buttons + optional right thumbstick paging.
  - Toggleable `1-CLICK` Quick-Equip mode and instant fallback to the classic vanilla UI in Settings (`⚙`) or BoneMenu.

## Requirements

- **BONELAB** (PCVR, Patch 6)
- **MelonLoader** (`v0.6.x` / `v0.7.x` net6)
- **BoneLib** (`v3.x`)

## Installation

1. Download **`BoneGuiOverhaul.dll`** from the [Releases](../../releases) page.
2. Drop `BoneGuiOverhaul.dll` into your `BONELAB/Mods/` folder.
3. Launch BONELAB and open the Avatar menu (PopUpMenu or BodyMall).

> **Tip**: On first open with no cached icons, click **BAKE ALL ICONS NOW** (or run it anytime from the **⚙ Settings** button or **BoneMenu → BoneGUI Overhaul**). You can keep browsing while portraits pop in live.

## Building From Source

Requires the **.NET 6 SDK** (or newer) and a local BONELAB installation with MelonLoader + BoneLib:

```powershell
dotnet build BoneGuiOverhaul.csproj -c Release -p:BonelabDir="C:\Program Files (x86)\Steam\steamapps\common\BONELAB"
```

Pass `-p:SkipDeploy=true` to compile without copying to `$(BonelabDir)\Mods\BoneGuiOverhaul.dll`.
