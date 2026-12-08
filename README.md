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
## ## How It Works: Architecture & Internal Pipeline

**NFSMW 2012 BNDL Unpacker & 3-Way Merger** is split into a WinForms presentation layer (`Program.cs`) and a self-contained binary parsing, diffing, and repacking engine (`BndlCore.cs`). Everything runs offline in memory using `System.Buffers.Binary` and `System.IO.Compression`, requiring no external database files or runtime dependencies beyond the .NET Windows Desktop Runtime.

---

### 1. Binary Parsing & Zlib Decompression (`BndlArchive.Parse`)

When a `.BNDL` file is loaded, `BndlArchive.Parse` validates the Criterion `bnd2` magic bytes (`0x62 0x6E 0x64 0x32`) and determines endianness automatically by inspecting the version field at offset `0x04` (little-endian for PC `bnd2` v5, big-endian for console builds).

1. **Header Extraction:**
* Reads the bundle version, target platform (`1 = PC`, `2 = Xbox 360`, `3 = PS3`), total resource entry count (`0x0C`), resource entry table offset (`0x10`), memory pool base offsets (`0x14`–`0x20`), compression flags, and the ASCII bundle name at `0x34` (e.g., `GAMEDATA`).
* Preserves the raw header bytes (`RawHeaderBytes`) and raw import table slice (`RawImportTableBytes`) verbatim so archive metadata can be reconstructed cleanly during repacking.


2. **Resource Entry Table Traversal:**
* Iterates through every resource descriptor (`0x48` bytes per entry in `bnd2` v5; `0x40` bytes in earlier versions) to extract the 64-bit `ResourceId`, `TypeId`, `ImportOffset`, `ImportCount`, uncompressed sizes (lower 28 bits), power-of-two memory alignment exponents (upper 4 bits), compressed sizes, and relative pool offsets.


3. **Multi-Pool Zlib Decompression:**
* Criterion bundles split asset payloads across up to four separate memory pools (Pool 0 through Pool 3, separating CPU/reflection metadata from GPU/streamed buffers).
* For every non-empty pool chunk on a resource, the parser computes `AbsoluteOffset = PoolOffsets[c] + RelativeOffset[c]`, checks for a valid zlib header (`(CMF & 0x0F) == 8` and `((CMF << 8) + FLG) % 31 == 0`), and decompresses the payload via `ZLibStream` while retaining the original `RawArchiveBytes` for lossless pass-through when untouched resources are repacked.



---

### 2. Two-Tier Resource Name & Schema Resolution (`BndlNameDictionary`)

Criterion strips human-readable debug strings from retail `.BNDL` files, leaving only 64-bit numeric resource IDs. To make `GAMEPLAY.BNDL` human-readable without external JSON/CSV files, the tool resolves names in two stages:

1. **Hardcoded Lookup Table (`277` Entries):**
* `BndlNameDictionary` embeds a compile-time dictionary of 277 known 64-bit IDs extracted from *Need for Speed: Most Wanted (2012)* `GAMEPLAY.BNDL` reflection metadata (via BNDL Explorer 0.24), covering primitive types (`float32_t`, `int32_t`, `bool8_t`), core engine structs (`rw.math.vpu.Vector3`, `CgsCore.StringBase`, `Genesys.Object`), and `Genesys.Gen.*` gameplay schemas (`AIPlayerType`, `HeatLevel`, `RoadBlockLayer`, `NitrousParameters`, `ScoringAction`, `BlacklistShutdownData`, etc.).
* If an exact 64-bit match fails and the upper byte is `0x01`, the lookup strips the `0x0100000000000000` namespace flag and retries against the lower 56-bit ID.


2. **Import-Driven Instance Inference:**
* Individual gameplay presets and objects (`GenesysObject`) do not have hardcoded IDs in the schema dictionary, because thousands of instances share a single parent schema.
* For any resource not found in `HardcodedNames`, the parser inspects its `Imports` list, filters out primitive/base types (`PrimitiveOrBaseSchemas`), locates the primary imported `Genesys.Gen.*` schema (preferring imports with `PatchOffset == 0`), and assigns the instance a descriptive label such as `HeatLevel (Instance)` or `RoadBlockLayer.Item`.



---

### 3. Heuristic Payload & Diff Decoding (`GenesysPayloadDecoder`)

Because retail `Genesys` binary payloads do not store field names inline, `GenesysPayloadDecoder` scans decompressed payloads in aligned 4-byte (`32-bit`) words to surface readable gameplay values:

* **Summary View:** Scans the primary chunk (`Chunks[0]`) for non-zero 32-bit words, reinterprets each word as both an IEEE-754 `float32` and a `uint32`, and filters floats to plausible gameplay ranges (`0.0005 <= |f| <= 100000.0`) so pointer offsets and bitmasks do not drown out tuning parameters like speeds, timers, multipliers, and damage thresholds.
* **Detailed Word-by-Word Inspector:** In the 3-Way Merge tab, clicking any resource generates a side-by-side 4-byte table comparing **Base**, **Target**, and **Donor** at every `+0x000` offset, displaying raw hex, decoded float/int values, archive-level import patch offsets, and per-word status flags (`DONOR_CHG`, `TARGET_CHG`, `CONFLICT`).

---

### 4. Keyed 3-Way Comparison & Classification

Rather than matching resources by list index—which breaks whenever a mod adds, removes, or reorders entries—the 3-way merger indexes every archive using a composite `ResourceMatchKey(ResourceId, TypeId, Occurrence)`:

* **Slot 1 — Base Game:** The untouched vanilla `.BNDL` used as the common ancestor.
* **Slot 2 — Target Mod:** The primary modded `.BNDL` you want to keep as your foundation and write onto.
* **Slot 3 — Donor Mod:** The secondary modded `.BNDL` whose changes you want to selectively import.

Each resource across the three slots is byte-compared across all decompressed chunks (`AreResourcesIdentical`) and classified into one of seven states:

| Status | Condition (`Base` vs `Target` vs `Donor`) | Default Merge Action |
| --- | --- | --- |
| **Donor Change (Clean Import)** | `Target == Base` and `Donor != Base` | **Checked** — safe to import from Donor without overwriting Target edits |
| **New in Donor (Add)** | Absent in `Base` and `Target`, present in `Donor` | **Checked** — appended cleanly to the merged archive |
| **3-Way Conflict (Both Modified)** | `Target != Base`, `Donor != Base`, and `Target != Donor` | **Unchecked** — both mods altered the same resource; requires manual review |
| **Already in Target** | `Donor != Base` and `Target == Donor` | **Unchecked** — Target already contains the exact same modification |
| **Target-Only Mod (Preserved)** | `Target != Base` and `Donor == Base` | **Preserved** — Target's custom changes stay intact automatically |
| **Unchanged (Vanilla)** | `Target == Base` and `Donor == Base` | **Preserved** — untouched vanilla resource |
| **Only in Base / Target** | Present in `Base`/`Target`, absent in `Donor` | **Preserved** — kept as-is in Target |

---

### 5. Pool-Aligned Repacking & Post-Build Verification (`BndlRepacker`)

When **Merge into Target & Save .BNDL...** is executed, `BndlRepacker.BuildMergedArchive` constructs a brand-new binary archive from scratch rather than patching bytes in place:

1. **Resource Assembly:** Walks `Slot 2 (Target)` in its original order, swapping in `Slot 3 (Donor)` resources for every checked replacement key and appending any checked `New in Donor` entries.
2. **Memory Pool Reconstruction:** Writes every chunk's `RawArchiveBytes` into fresh `MemoryStream` pools (`Pool 0`–`Pool 3`), inserting zero-padding between chunks to honor each resource's required power-of-two byte alignment (`1 << (uncompRaw >> 28)`) and recording the new `RelativeOffset`, `CompressedSize`, and `UncompressedSize` in the rebuilt entry table.
3. **Header & Section Alignment:** Writes the preserved header, the updated entry table, the raw import table, and each memory pool on 16-byte boundaries, then patches the final section offsets (`EntriesOffset`, `Pool0Offset`–`Pool3Offset`, `EntryCount`, and total size) back into the binary header.
4. **Automated Round-Trip Verification:** Before writing a single byte to disk, the repacker immediately parses the newly generated `byte[]` buffer back through `BndlArchive.Parse("merged_verify.bndl", finalFile)` and verifies that every selected replacement and addition is present and byte-for-byte identical to `Slot 3`. If any offset or size check fails, it aborts with an exception instead of corrupting your output file.

---

### 6. Technical Root Cause of the Known `bnd2` v5 Offset Bug

Inspecting a raw `GAMEPLAY.BNDL` (`bnd2` version `5`, PC) header and entry table reveals why the current `BndlArchive.Parse` and `BndlRepacker` exhibit misaligned types and false conflicts on v5 archives:

* **Actual `bnd2` v5 `0x48`-byte Entry Layout:**
* `+0x00` (`8 B`): `ResourceId`
* `+0x08` (`16 B`): `UncompressedSize[0..3]` (4 × `uint32`, upper 4 bits = alignment exponent)
* `+0x18` (`16 B`): `CompressedSize[0..3]` (4 × `uint32`)
* `+0x28` (`16 B`): `RelativeOffset[0..3]` (4 × `uint32`)
* `+0x38` (`4 B`): `ImportOffset` (byte offset into the resource's embedded import table)
* `+0x3C` (`4 B`): `TypeId` (`0x0014` = `GenesysType`, `0x0015` = `GenesysObject`)
* `+0x40` (`2 B`): `ImportCount`
* `+0x42` (`1 B`): `EntryFlags`
* `+0x43` (`1 B`): `StreamIndex`


* **Current Parser Mismatch:**
* `BndlArchive.Parse` currently reads `UncompressedSize` at `+0x18`, `CompressedSize` at `+0x28` (which is actually `RelativeOffset`), `TypeId` at `+0x38` (which is actually `ImportOffset`), and `ImportOffset` at `+0x3C`.
* Because `RelativeOffset` grows monotonically down the pool, treating it as `CompressedSize` causes each resource slice to read progressively further past its own boundary across the rest of Pool 0—producing `Type_0130`/`Type_0140` labels in the Asset Type column and false-positive diffs deep in the payload during 3-way comparisons.

- **OS:** Windows 10 / 11 (x64)
- **SDK:** .NET 8.0 SDK (or newer) with Windows Desktop Runtime

```powershell
dotnet publish .\BndlUnpacker.csproj -c Release -r win-x64 --self-contained false -o .\build
