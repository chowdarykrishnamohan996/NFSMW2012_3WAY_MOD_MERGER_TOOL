# NFSMW2012_3WAY_MOD_MERGER_TOOL
# NFSMW 2012 BNDL Unpacker & 3-Way Merger

A lightweight Windows desktop utility (C# / .NET / WinForms) for inspecting, unpacking, comparing, and 3-way merging Criterion `bnd2` archives (such as `GAMEPLAY.BNDL`) for *Need for Speed: Most Wanted (2012)*.

## Features

- **Archive Inspection & Unpacking:** Parses `bnd2` headers, resource tables, and zlib-compressed memory pools, exporting raw resource chunks (`.bin`) to an organized output directory.
- **Hardcoded `GAMEPLAY.BNDL` Schema Dictionary:** Resolves 277 known 64-bit resource IDs (`GenesysType`, `GenesysObject`, primitives, and `Genesys.Gen.*` schemas) without external lookup files.
- **Payload & Import Summarizer:** Decodes 4-byte little/big-endian words into plausible gameplay floats and integers alongside archive-level import references.
- **3-Way Compare & Merge:** Compares **Slot 1 (Base Game)**, **Slot 2 (Target Mod)**, and **Slot 3 (Donor Mod)** by `(ResourceId, TypeId, Occurrence)` to classify clean donor edits, new donor resources, target-only mods, and 3-way conflicts, with a side-by-side 4-byte word diff viewer and post-build verification.

## Known Issues / Current Limitations

> **⚠️ `bnd2` v5 Entry Table Offset Misalignment (Experimental Repacker):**
> In `bnd2` version 5 (`0x48`-byte resource entries), the parser currently reads `UncompressedSize`, `CompressedSize`, `RelativeOffset`, `ImportOffset`, and `TypeId` using legacy `0x40`-byte table alignments (`+0x18`..`+0x44`) rather than the v5 layout (`+0x08`..`+0x40`). As a result:
> - The **Asset Type** column displays `ImportOffset` values (e.g., `Type_0130`, `Type_0140`) instead of the true `TypeId` (`0x0014` `GenesysType` / `0x0015` `GenesysObject`).
> - Resource chunk lengths and pool offsets overlap across neighboring entries, causing inflated byte slices and false-positive **3-Way Conflicts** deep in the payload during 3-way diffs.
> - **Always back up your original `.BNDL` files before repacking or testing merged archives in-game.**

## Requirements & Build

- **OS:** Windows 10 / 11 (x64)
- **SDK:** .NET 8.0 SDK (or newer) with Windows Desktop Runtime

```powershell
dotnet publish .\BndlUnpacker.csproj -c Release -r win-x64 --self-contained false -o .\build
