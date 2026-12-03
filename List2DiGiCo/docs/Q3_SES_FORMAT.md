# DiGiCo Quantum3 `.ses` format: verified reference

Target: Quantum 338 / Quantum3 offline **v22.0.2242**. Little endian. There is no checksum.
Everything here was verified by diffing files that Quantum3 saved and by loading our own generated files back into Quantum3 (2026-11-29/30).
Implemented in `src/Q3Session.cs`. Read this file instead of re-deriving the format.

## Header (0..471)
- `"DiGiCo     Q3  .SES vO"` magic string.
- u16 @38: number of input channels.
- u16 @54: number of mono auxes.
- u16 @56: number of stereo auxes.
- u16 @70 / @72: groups (mono/stereo, not yet verified).
- The Load dialog reads these summary fields.
- **Session title** (verified 2026-11-30, `src/Q3Header.cs`): u16 length @458, then ASCII bytes, then `DB 00`. Empty = length 0, so the header is 0..471 only when untitled.
- **Sample rate** (verified 2026-11-30, `src/Q3Header.cs`, CLI `--rate in out 96000`): f32 Hz @119 (48000/96000) and a code byte @135 (1 = 48k, 4 = 96k). Section 3 also has one record per rack link, `02 xx 39 02 [u16 ch]`: 64 at 48k, 32 at 96k (at 16009/16219/16429 in templates/default.ses). Quantum3 does NOT recompute those records on load (a header-only 96k patch re-saves with 64), so write all three. Loads as "Audio Sync 96.0kHz"; 96k->48k round trip is byte-identical.
  - Section table entry @260 is the title's end (460 + len). `Splice` does not move an entry equal to the splice point, so `SetTitle` sets it explicitly.
  - Shown as "Session:" on the Master screen and as Description in the Load dialog. Verified with a Quantum3-titled save and a generated "Rider Test Show" file.
- **Section table:** u32 @256, 260 … 368 hold section *end* offsets. The last one equals the file length.
  - Every insert or delete must shift the entries behind it (see `Splice`). Nothing else in the file stores absolute offsets.
  - table[5] (@276) ends the name table. table[8] (@288) ends the objects section. table[9] (@292) ends the banks. table[10] (@296) ends the surface layout.

## Console objects
- `D3 00 [u32 objectCount]` comes immediately before the first object of the object list.
  - **Quantum3 reads exactly this many objects.** A wrong count gives "Invalid ConsoleSnapshot object … 0 read instead of 213" and then error 1213.
- Object layout: `D5 00 01 00 01 [u32 blockCount]`, then the parameter blocks, then a 41-byte trailer `27 00 [idx][type] name[32] FF FF FF FF [flag]`.
- Parameter block: `DA 00 3A 00`, then:
  - u32 section
  - name[32] (length byte + 31 chars)
  - f64 OLE timestamp @+36
  - u32 entryCount @+44
  - 10 more bytes
  - entryCount × `[u16 id][u16 index][f32 value]`
  - `FF×8 00 00 00 00`
- Object types: 01 input, 05 aux, 06 group, 07 right half of a stereo bus, 08 monitor, 09, 0A CG, 0B solo, 0C TB In, 0E FX preset, 0F matrix in, 10 matrix, 11 GEQ, 18 Chilli, 1B misc, 1C local mic in, 1D/1E/1F port ins, 4D, 4E local out, 4F/50/51 port outs.
- An input object is 4854 bytes (with 12 auxes; it grows 96 bytes per aux). Copies are byte-identical apart from the names and the trailer idx.
- The user-named flag is param `xxFF` in the object's first section (01FF input, 0BFF bus). A copy should reset it to 0.

## Parameters (section, id, index)
| what | sec | id | notes |
|---|---|---|---|
| trim | 1 | 0101 | |
| filters | 7 | 0703 in, 0705 freq | idx0 = LPF (stored ×1.25), idx1 = HPF (stored ×0.8) |
| EQ | 4 | 0402 in, 0405 f, 0406 Q, 0407 gain | idx0..3 = band 1..4, band 1 = HIGH |
| fader / mute | 12 | 0C21 / 0C22 | −150 = −inf |
| pan | 13 | 0D23 | stored as (p−0.5)×2 |
| aux sends | 2 | 0201 lvl, 0202 on, 0203 pan, 0204, 02F2, 020B–0211 | 12 entries per aux, **index = internal aux index**, listed in display order |
| per-aux flag | 33 | 21EA | in the type-09 objects, one entry per aux, display order |
| stereo link | 5 | 0514 idx0 | value bytes `[0 0 partnerIdx partnerType]`, 0 = mono. Set on both halves |

Analog gain and 48V are **not** stored on channels. They live on the socket objects (1C–1F, 4E–51), which are not mapped yet.

## Name table (inside table[4]..table[5])
- Lists of `CB 00 79 00` records, 125 bytes each, one list per object type. Each list is preceded by a u32 count.
- Record fields:
  - +4 idx
  - +5 type
  - +6 u16 display number
  - +8 name[32]
  - +41 width (1 mono, 2 stereo)
  - +54/+55 partner idx/type
  - +84 u16 slot
- Aux list order = **display order** (Aux 1, 2, …). The R list holds aux R records (display order), then Master R and the group R records.
- Bus slots (+84) run in one sequence:
  1. groups, in display order
  2. auxes, in display order
  - within both, a stereo bus's R takes the next slot
  3. Solo 1 and Solo 2 (type 0B), 8 slots each
- Input records use slot = channel idx.

## Banks (table[8]..table[9])
- `F3 00 [u16 count] 00 00`, then count × 361-byte records.
- Record fields:
  - `69 01`
  - u16 bank idx
  - name[22]
  - u32 colour = (idx×170+1) % 850
  - u32 flags
  - u8
  - 12 × (chan idx, type) @35
  - 12 × u32 runtime pointers (garbage, copy anything) @59
  - 12 × 16-byte strip settings @107
  - 12 × u8 strip kind @299 (04 input, 02 bus)
  - name[32] "Input Channels"…
- Banks hold 12 strips each, in display order. A partial bank is named e.g. "Ch 49" or "Aux 13-14".

## Surface layout (two copies: one at table[9], one just before the banks)
- `27 03`, then 8 slots × 99 bytes (42 × u16 bank idx with FFFF = empty, then `01×7 00×8`), then a tail.
- Default layout:
  - input banks alternate between slots 2 and 3
  - output banks are in slot 4: aux, grp, mtx…, FFFF, CG…, TB
- Quantum3 keeps fixed positions (rows); our generator inserts in place. Both load fine.

## Structure edits (implemented and verified to load)
- `SetInputCount(n)`, 1..128 (tested 40, 49, 64):
  - copy or remove input objects
  - name records + count
  - header @38
  - object count
  - rebuild the input banks and both layouts
- `SetAuxCount(mono, stereo)` (tested 7/6, 7/7, 8/8, 4/4):
  - new aux = next internal idx; mono is inserted after the last mono, stereo appended
  - new R = next type-07 idx
  - add 12 send entries to every sec-2 block, at the display position after the predecessor
  - add one 21EA entry to every sec-33 block
  - copy the objects and set the 0514 link
  - name records (aux + R) and counts
  - removal compacts aux indexes
  - finally: renumber default `Aux n` names, display numbers, widths and bus slots (including solo), header @54/@56, aux banks
- Harmless differences from Quantum3's own files (not needed):
  - a byte at table[4]+20 (EC→ED) plus one extra 00 that Quantum3 adds on restructure
  - one Solo param value
  - runtime pointers in the banks

## Oracle tooling (`tools/research/`)
- `SesDump.cs`: compile with `csc` (see the header in the file). Modes:
  - `segs A [B]`: object/gap segmentation plus aligned compare
  - `growth A B`: which blocks gained entries
  - `rdiff A B aOff aLen bOff bLen`: resyncing byte diff
  - `hex`, `tlv`, `params`, `find`
- `ctl.ps1`: Quantum3 window automation; coordinates in 2560×1440 physical pixels.
  - Always run `frontw "Master screen"` before clicking.
  - Main controls: Files menu (166,47) → Session Structure (167,111), Load (167,145).
  - Session Structure:
    - input count field (579,362); aux mono (580,420), stereo (624,420). Click twice for the keypad.
    - Restructure button (912,763).
  - Save dialog: filename (396,288), keyboard OK (999,400), Save (1104,761).
  - Load dialog: rows start at y=319 and are 22 px apart; Load button (1104,748). A "Continue without saving?" confirm sits at (616,514).
- `query.ps1 -addrs '/path/?'`: OSC queries to Quantum3 (External Control "DiGiCo Pad", send 8001 / receive 8000; all values are floats).
- Sessions are in `C:\Projects`. Quantum3 reference files there include:
  - loadtest (48 in, 6/6 aux)
  - in40 / in49 / in64
  - aux7m / aux7m7s

## Showfile writer facts (verified 2026-11-30 via OSC read-back of a generated file)
- Bundled template `templates/default.ses`: Quantum3 Session Structure → DEFAULT ALL → Restructure → save. 48 in, 6 mono + 6 stereo aux (display: Aux 1–6 mono, 7–12 stereo), 6/6 groups, 24/24 matrix, factory names only.
- EQ master switch = `0402` **idx0 only** (one entry). Bands: `0404` band on, `0403` curve, `0405/0406/0407` f/Q/gain, idx0 = OSC band 1 = high.
- Default HPF `0705.1` = 16 (= 20 Hz shown); LPF `0705.0` = 25000 (= 20 kHz).
- Aux master fader: `0C21` in sec 12 of the aux object, same as inputs.
- Send pan `0203`: stored −1..1 like channel pan (`PanStore`); OSC shows 0..1. Only meaningful for stereo auxes.
- Send defaults: `0201` = −150, `0202` = 0 (off).
- OSC `/Aux_Outputs/{n}` and `/Input_Channels/{ch}/Aux_Send/{n}` use the **display** number; the file keys by internal index (`AuxOrder()`).

## Session Structure limits (Quantum3 dialog, verified 2026-11-30)
- Spare "channel processing" = 128 − inputs (48 in → 80).
- Spare "busses" = **66** − (aux mono + 2×aux stereo + grp mono + 2×grp stereo). Checked: 4/4 aux + 6/6 grp → 36; 6/6 + 6/6 → 30; 6/6 + 7/6 → 29. So with default groups the aux budget is 48, not 64.
- Matrix inputs, matrix outputs and control groups are **fixed at 24** on Quantum 338 (greyed in the dialog).
- Group columns: Mono, Stereo, LCR, LCRS, 5.1 (aux: Mono, Stereo only).

## Session Structure dialog behaviour (Quantum3 GUI, mapped 2026-11-30; copied by `List2DiGiCo.App/StructureDialog.cs`)
- Dialog 654×592 px, face #808080, "initial state" column shaded #6C6C6C, title strip #494949 with REVERT / CANCEL keys (#2A2A2A).
- Keys: 1 px black edge, face #494949, white text; lit = #800000. Disabled = grey text. 48/96 kHz: on #B33535, off #876361 (radio).
- Count box: #D2D2D2, bold blue text, round dark bezel. Clicking it opens a keypad popup (1–9, 0, Del←, Del→, Can, Next, OK) with a yellow ring on the field. The first digit replaces the value, OK applies, Can restores, Next applies and moves to the next box (in → aux mono → aux stereo → group mono … 5.1). Spare counts update live.
- Every "clear all", "auto-route", fx, Spice Rack, SD Rack Default and the four "clear …" keys are **toggles** (lit red), not actions.
  - auto-route is enabled only while its row's clear all is lit; it goes off when clear all goes off.
  - aux sends Post/Pre-Fader key: enabled only while **aux** clear all is lit. direct sends: only while **input** clear all is lit. Clicking flips Post-Fader ↔ Pre-Fader (lit). It resets to Post when disabled.
  - channel order is disabled while input clear all is lit. aux order / group order stay enabled.
- rebuild banks horizontally / vertically: exclusive, both may be off. Changing a count lights horizontally (if neither is lit).
- DEFAULT ALL is a toggle. On: 48 in, 6/6 aux, 6/6 groups; every clear all lit, input auto-route lit, the aux and direct send keys enabled at Post-Fader, fx/Spice Rack/SD Rack lit, the four clear keys lit, rebuild vertically lit. Off again: toggles back.
- REVERT: back to the state the dialog opened with (rate included); the dialog stays open.
- channel / aux / group order open an "Order of …" popup inside the dialog: columns no / name / width, keys add mono, add stereo, move up, move dn, delete, plus RESET WIDTHS / CLOSE. The aux list shows mono auxes first, then stereo.
- Matrix and control group counts (24) are grey and do not react.
- From a freshly opened window, DEFAULT ALL also lights every auto-route key. Restructure with DEFAULT ALL lit asks "All settings will return to defaults. Continue?" (Yes / No).
- Restructure always leads to a "Session Restructured: please save" prompt and the Save dialog, even with no count change.

## Routing, groups and matrix (OSC oracle runs 2026-11-30, `tools/research/oscsave.ps1` + `rawparam.ps1`)
- A plain Save As (no Restructure) clears `01FF` on inputs and `0BFF` on buses that only carry list names. Ignore that when diffing against a restructured control.
- **Input → group routing**: input object sec 3 id `0309`, index = group internal index (template: 0–5 mono groups, 6 = Master, 7–11 stereo). 1 = routed. OSC `/Input_Channels/n/Group_Send/g/group` uses the display number (1–6 mono, 7 Master, 8–12 stereo). Template default: every input routed to Master only.
- **Group names**: same as aux names, i.e. a name-table record, block headers and trailer, flag `0BFF` = 1, and the right half is named "<name> R". OSC `/Group_Outputs/g/Buss_Trim/name`.
- **Matrix**: matrix inputs are type `0F` ("mtx In n"); matrix outputs are type `10` ("Matrix n"); there are 24 of each.
  - Matrix input source: sec 1 `0100.0`, raw u32 = `busType<<24 | busIndex<<16 | leg<<8`, leg 1 = right half of a stereo bus. 0 = none.
  - Matrix input auto-route feeds them from the groups in internal order: mono groups, then both legs of each stereo group (Master is group 6, L and R).
  - Matrix send (input → output): on the matrix input, sec 6 `0624.k` = level dB, `0625.k` = on; k = matrix output index (0-based).
  - Matrix output name: as for other buses (OSC `/Matrix_Outputs/n/Buss_Trim/name`).
- **Output auto-route** (aux / group / matrix): fills the next free output sockets in Quantum3's order: rack line outs, then AES, then Aviom. The bus gets `0E3D` = 1 and a claim `0EFE` = socket ref (`type<<24 | index<<16`). The socket gets source `1200`.
- **Direct outs pre-fader**: input sec 14 `0E3E` = 1.
- **Writer verified** (`src/Q3Routing.cs`, CLI `--busdemo in out`): a generated file loaded in Quantum3 reads back correctly over OSC for group routing, group / matrix output names, faders and matrix sends. A Quantum3 re-save keeps the matrix sources, all 76 fed output sockets (auto-route included) and direct-out pre unchanged.

## LCR / LCRS / 5.1 groups (oracle runs 2026-11-30: `o_lcronly`, `o_lcrlcrs`, `o_lcr` = LCR+LCRS+5.1, vs `o_control`)
- Header counts: u16 @74 = LCR groups, @76 = LCRS, @80 = 5.1 (@78 untouched; maybe a format not shown in the dialog). @70/@72 (mono/stereo) unchanged.
- **Master takes the widest format** in use (5.1 > LCRS > LCR). The others are new group objects (type 06) after the stereo groups, LCR first, then LCRS.
- Once Master is multichannel, the stereo count no longer includes it: Quantum3 adds a stereo group (Grp 13 with its "Grp 13 R") so there are still <stereo> stereo groups besides Master.
- Legs are type-07 objects, named "<bus> <leg>":
  - Master as LCR: 07.0 C, 07.1 R. As LCRS: 07.0 C, 07.1 R, 07.2 S. As 5.1: 07.0 C, 07.1 R, 07.2 Sl, 07.3 Sr, 07.4 LFE. So **Master R moves from 07.0 to 07.1**.
  - LCR group: L = the 06 object, then C and R. LCRS: C, R, S.
  - New group legs take 07 indexes from 8 upwards (Grp 13 R = 07.8, Grp 14 C/R = 07.9/07.10). Once those run out they go after the auxes' halves (LCRS legs at 07.32–34).
- Every input gets one more group-routing index per new group (sec 3 `0309.12..14`), and new legs carry full send blocks (sec 2, ids 0201–0211 ×17) and routing (sec 3).
- Bus-leg objects carry the same sec 14 output block as a stereo half (`0E3C..0E3F`, `0EE8`, `0EE9`, `0EFE`). `0EE8` = 2 for every multichannel bus too, so it is not the format code. Matrix inputs (sec 6) and matrix outputs (sec 4) also grow (new source / send slots).
- Name records: +41 = width (1, 2, 3, 4, 6). Main +54/+55 = first leg idx / 07; each leg +54/+55 = main idx / 06. Slots (+84): the legs follow the main in order. Wide buses have `0514` = 0 on the main and every leg, and sec 29 `1D3F` = 0 (1 on stereo).
- Only the main object gets a group-routing index (`0309`); legs don't. Object-level diff for LCR-only: +Master C, +Grp 13, +Grp 13 R, Master R renumbered, and +8 bytes (one `0309` entry) in every routed object. The "growth" sesdump showed in the matrix / socket blocks was a diff misalignment.
- Quantum3 unpatches Master's outputs (sec 18 `1200`) when Master changes format.
- Spare-bus counter: `66 − (aux paths + mono + 2·stereo + 3·LCR + 4·LCRS + 6·5.1 − (MasterWidth − 2))`, i.e. Master always costs 2. Checked against 16 / 14 / 11 / 7, 11 (LCR+LCRS loaded) and 26 (stereo 0 + LCR 1).
- Dialog limits: stereo may be 0 only while Master is wide. If an edit leaves stereo + LCR + LCRS + 5.1 at 0, Quantum3 sets the edited field back to 1.
- **Writer** (`src/Q3Surround.cs`, `SetGroupLayout`, CLI `--layout in out MONO STEREO LCR LCRS 5.1`):
  - Master: its R becomes C, and new legs go at the next indexes.
  - Other wide groups: a stereo group is added at the end and widened.
  - Our leg indexes differ from Quantum3's (it starts new legs at 07.8), but Quantum3 accepts them.
  - Verified: Quantum3 loads 6/6/1/1/1 with 7 spare, and a re-save keeps every object, name record and header byte.
  - An LCR group's name, its routing, and its L/C/R output patches all survive a re-save.
- Matrix input fed from a wide group's C / S legs: leg numbering not verified. The app offers only the L (main) leg.

## Stereo input channels (oracle runs 2026-11-30: `o_stin` = channel order → select ch 1 → add stereo; `o_stin_auto`; `st_patch`)
- Channel order popup: "add stereo" / "add mono" insert a blank channel **before** the selected row. The count goes up by 1; spare channel processing goes down by 2 for stereo, 1 for mono.
  - The popup has a width column (mono / stereo) and a RESET WIDTHS key; clicking a row only selects it.
- **A stereo input is ONE input object** (no second object). In `o_stin` the new object 01.53 "Ch 1" was added, and no other object changed.
- **Channel order = input name-record order**, not object index:
  - The record's +6 holds the channel number, +41 the width (2 = stereo), and +84 the processing slot (a stereo channel takes 2: Ch 1 → slot 0, Kick in → slot 2).
  - Header u16 @38 = channel count (counts channels, not slots).
  - So channel n ≠ object n−1 in general. Our writer assumes it; this needs fixing through a record-based channel map.
- Object differences stereo vs mono: sec 14 `0EE8` = 2 (mono 1), sec 8 `08E8.0` / `.1` = 2 (mono 1), sec 29 `1D3F` = 1 (mono 0). New channels start unnamed (`01FF` = 0) with the fader at −inf.
- Sources: every input has `0100.0` and `0100.1`. A file written with `.0` = 1:Mic 33 and `.1` = 1:Mic 34 loads as a stereo strip ("St Ch 1", L/R meter, OSC `/Input_Channels/1/Channel_Input/stereo_mode` = 2, mono = 1) showing 1:Mic 33. **`.1` is NOT the R source**: a Quantum3 re-save of a generated stereo channel (`busdemo_rt`) resets `0100.1` to 0, but keeps the width (record +41 = 2, OSC stereo_mode 2) and L. Where R is stored is still open.
  - `0100.1` is dropped even when set on a file Quantum3 saved itself (`o_rnative`), so no stereo flag is missing from our writer.
  - **`0101` is the alt input**, not R: `0101.0` survives a re-save on mono (`o_r0101m` Ch3) and stereo channels alike. A stereo strip hides the Main/Alt key.
  - Mono and stereo channels have the same sec-1 id set, so R is not a stereo-only id.
  - OSC has no patch address (the `/Input_Channels/n/Channel_Input/` tree has stereo_mode, main/alt_in, gains, pads, name, input_type only).
  - Offline, surface clicks (input label, Screen key) open no patch panel, and Setup → Audio I/O is rack config only. To find R, someone has to patch R on a console (or in a working offline patch screen), save, and diff.
- **R is the socket after L** (user's console knowledge, 2026-11-30: L = Mic 39 → R = Mic 40). This fits the evidence above: Quantum3 stores only L and derives R, which is why every R value written was discarded. Not checked by patching R on a console.
- Writer state (`src/Q3Inputs.cs`): `SetChannelWidths` (record width, slots, `0EE8`/`08E8`/`1D3F`, header @38) is verified to load and survive a re-save. R is not written. The writer puts the channel's gain/48V on L and on `SocketInfo.RightOf(L)`, and logs when that socket is missing or used by another channel.
- Research tip: the CLI is a WinExe, so run it with `Start-Process -Wait`, and quote any path with spaces inside a single `-ArgumentList` string.
- **input channels clear all** resets every channel to mono and to object order (Ch n = object n−1), then auto-route patches by channel.

## What the Session Structure options do to the file (oracle runs 2026-11-30, `tools/research/optrun.ps1`)
Method: base = a List2DiGiCo file (`o_base.ses`). Each option was lit alone, then Restructure and save. The result was diffed with `sesdump diff` against a control file that was restructured with nothing lit. The control only differed in solo flags (`1709`).
- **input channels clear all**: every input channel goes back to the factory state.
  - The name is cleared (`01FF` = 0, name text gone) and the input is unpatched (`0100` = 0).
  - The fader goes to −inf (`0C21` = −150) and pan to centre (`0D23` = 0).
  - EQ: off (`0402` = 0), gains 0 (`0407`), Q 0.71 (`0406`), frequencies back to the band defaults (`0405`).
  - HPF: off (`0703` = 0) at 20 Hz (`0705.1` = 16).
  - Every aux send: off (`0202` = 0), −150 (`0201`), pan centre (`0203`).
- **input auto-route** (needs clear all): input channel n is patched to rack input n (`0100`).
- **direct sends Pre-Fader**: `0E3E` = 1 on every input channel.
- **aux busses clear all**: aux names cleared (`0BFF` = 0), aux masters to −inf (`0C21`), aux output patches removed (sec 18 `1200` = 0).
- **aux auto-route**: aux outputs patched in order to rack Line outs, then AES outs. Per aux leg: `0E3D` = 1, plus a bus claim `0EFE`.
- **aux sends Pre-Fader**: `0204` = 1 on every send of every input (1 = pre).
- **group busses clear all**: group / Master output patches removed (sec 18 `1200` on local Line).
- **group auto-route**: groups and Master patched in order to AES / Aviom outs (`0E3D` = 1, `0EFE` claim).
- **matrix inputs auto-route**: matrix inputs get a source (`0100` on "mtx In").
- **matrix outputs auto-route**: matrix outputs patched to AES / Aviom outs (`0E3D` = 1, `0EFE` claim).
- **SD Rack Default**: rack sockets back to factory.
  - Mic gain goes to 0 (`1186`) and 48V off (`1183`).
  - MADI `1181` goes to 0, and the output patch is rebuilt to the rack defaults (Line out, headphones).
  - 16 parameter blocks are added. It **wipes the gain and 48V that List2DiGiCo writes**.
- No file change on the built-in template for: matrix inputs / outputs clear all, control groups, graphic eqs, fx, Spice Rack, comms, channel sets clear all, and clear snapshots / automation / macros / presets (`o_mi_clear` … `o_presets` = control).
- **Writer** (`src/Q3Clear.cs`; CLI `--initstate in out in|inauto|aux|grp|sdrack` applied to `o_control`, then diffed with the oracle):
  - These leave 0 differences: input clear all, input clear + auto-route, aux clear all, group clear all.
  - SD Rack Default matches on every mic / line preamp. Not written: MADI `1181` → 0, the extra MADI blocks, and the output-patch rebuild (our parser doesn't attach the MADI blocks to objects).
  - The app applies the lit keys before the list, so the list's names, patches and gains land on a cleared session.
- **SD Rack Default is a rack re-conform**, not just a preamp reset. In `o_sdrack`, rack 3 (56 × "3:Mic n" in, 56 out) became a 64-channel MADI device ("3:MADI 1..64" in and out, 8 new objects each side). The output patch was also rebuilt to the device defaults.
  - The result depends on each port's device type and connection, so it can't be derived from the file alone.
  - It renames the sockets the list patches to.
  - List2DiGiCo therefore only does the preamp part.
- **Rebuild banks**: apart from runtime pointers (4-byte heap addresses such as `0DF3DA40`, which differ on every save), only FF-padded u16 bank lists change.
  - Horizontal is identical to the control: @793302 = [1, 3] and @798800 = [2, 4], i.e. banks alternate between two surfaces.
  - Vertical gives @793302 = [4] and @798800 = [1, 2, 3].
  - Decoding the general rule (lists per surface and layer, capacity, bank types) needs runs with other channel counts. Not written.
- **rebuild banks horizontally / vertically** (first look): only the bank / surface layout tables change (around 793 000–799 000 in this file: slot lists and their pointers).
- No change in this base (it had nothing to clear): matrix in/out clear all, control groups, graphic EQs, fx, Spice Rack, comms, channel sets, clear snapshots / automation / macros / presets. Testing these needs a base that has content.

## Groups (verified 2026-11-30; implemented as `SetGroupCount`)
References made by Quantum3 from `default.ses` (6/6): `C:\Projects\grp7m.ses` (7/6) and `grp5m7s.ses` (5/7). Our 7/6 output matches grp7m apart from the Solo param and bank pointers. Our 5/7 output matches grp5m7s apart from the new R index.
- Header u16 @70 = mono groups, @72 = stereo groups. **Master is a stereo group** (type 06 idx 6, R = 07.0) and is counted in @72, so stereo ≥ 1. LCR/LCRS/5.1 (@74…) were not tested.
- Display order: the mono groups, then the stereo groups starting with Master. The name-table type-06 list is in display order. The R list is: aux Rs, Master R, then group Rs.
- Default names: `Grp n` / `Grp n R` follow the display number, so Master takes a number slot (e.g. 6 mono → Master = 7). Master keeps its name.
- Routing keyed by group internal idx (section 3), in display order:
  - `0309` (assign on/off): one entry per group in inputs (01), groups (06), group R (07) and TB In (0C). Each group object also routes to itself.
  - `0324` (level, −150): TB In only.
  - Each id is its own run (not interleaved like aux sends).
- Adding: the new object = next free idx. It is placed after the last 06 object, with its R after the last 07. For a new stereo group, Quantum3 reuses a free 07 idx (8); we take max+1 (23). Both load.
- Removing: Quantum3 **does not compact** group indexes. It simply drops the object, records and `0309`/`0324` entries (e.g. removing Grp 6 leaves idx 5 unused). Only non-Master groups are removed.
- Banks: `Grp 1-12`, `Grp 13`… hold 12 strips in display order, Master included.
- Pitfall (fixed): a group object contains entries keyed by its own index.
  - Clone the object **before** bumping block entry counts.
  - When deleting a group object, do not also cut its self-entries; overlapping splices corrupt the next object's header.
- Loaded OK in Quantum3: 7/6, 5/7, 0/1, 10/8, plus a full showfile with 8/4 groups. OSC `Group_Send/n` shows Master at position mono+1.

## Patching, analog gain, 48V (verified 2026-11-30; `src/Q3Patch.cs`)
- Socket objects: inputs `1C` local (8 Mic + 8 AES), `1D` "1:Mic 1..56", `1E` "2:Line in 1..40" + "2:AES i/o", `1F` "3:Mic 1..56".
  Outputs `4E` local, `4F` "1:Line out 1..24" + AES + Aviom, `50` "2:Line out..", `51` "3:Line out..". `4D` = headphones/unused.
- Raw refs are u32 stored in the float bits: `type<<24 | index<<16`.
- Channel source: input sec 1 id `0100`.0 = socket ref (e.g. `1F040000` = 3:Mic 5).
- Output socket source: socket sec 18 id `1200`.0 = bus ref (`05nn` aux, `07rr` stereo right half, `06nn` group, Master L `06060000` / R `07000000`); 0 = unpatched.
- Analog gain: input socket sec 17 id `1186` (dB, -20..60). 48V: sec 17 id `1183` (0/1). Both belong to the socket, not the channel.
- Bus claim: a bus object's sec 14 id `0EFE` holding a socket ref (template Master = rack 1 Line out 1/2).
  Quantum3 re-applies it on load and overrides the socket's `1200`. Clear the claim when re-patching that socket. Auxes never set it.
- OSC: `phantom` must be sent as a float; an int is ignored.
- Verified: app UI re-patch of Ch 1 to 3:Mic 5 → saved → loaded. The surface shows "3:Mic 5", and OSC reads `analog_gain` 20 and `phantom` 1.
  A re-save from Quantum3 keeps patch, gain and 48V unchanged.

## Group -> group routing (template read 2026-11-30, `tools/research/rawparam.ps1 default.ses '^Grp' 3 0309`)
- Group objects (06) carry the same sec 3 `0309` slots as inputs: one per group, index = internal group index (Master = 6 in the template). All 0 in the template.
- Writer (`ShowfileWriter.ApplyGroups`, `GroupRow.Into`): the group and each of its 07 legs get 1 on the target's index, 0 elsewhere (`Q3Session.RouteBusToGroup`).
- NOT yet checked in Quantum3: whether the console shows / keeps the group -> group assign after load and re-save.

## Racks and cards (verified 2026-11-30; `src/Q3Racks.cs`, CLI `--rack in out rack in|out "Kind*cards,..."`)
- Every port rack has 56 input and 56 output socket objects (inputs `1C+n`, outputs `4E+n`), whatever its cards. The names follow the cards: template rack 1 outputs = 24 `Line out` + 16 `AES out` + 16 `Aviom` (= 3 + 2 + 2 cards of 8).
- Section 3 has one record per rack: `02 [2n-1] 39 02 [u16 ch]` (the 0x39 byte = p). Then 6-byte slot entries with the card code at byte 3: input side at `p+6+6*s` (s = 0..7), output side at `p+6+6*(8+s)`. The 8th entry of each side is 0 in every template.
- Card codes: `0x16` Mic, `0x15` Line in, `0x07` AES i/o (listed on both sides), `0x01` Line out (DAC), `0x03` AES out, `0x08` Aviom, `0` empty.
- Card group names ("Mic 1-8", "Line 25-32", "AES 9-16") are two CRLF text lists before the objects: `[u32 length][text]`, inputs first, then outputs. Both start `Misc\r\nGraphic EQs\r\nEffects\r\nSpice Rack\r\n`; after the last `Local ...` line come 8 lines per port rack (empty line = empty slot). Outputs say `Line` / `AES` where the sockets say `Line out` / `AES out`. A length change needs the section table shift (`Splice`).
- Verified in Quantum3: rack 1 set to 6 Mic + empty, and to 7 Line out (sockets renamed `1:Line out 25..56`) loads; Audio I/O shows the cards (MIC, DAC, AVIOM, AESIO), the new socket and group names, and an empty slot shows no sockets. An autosave keeps the codes and names. Patch refs are by object index, so renaming does not move patches.
- Not checked: a real rack with different cards (the console may re-conform to the detected hardware, as `conform rack` does).


## Ports (Audio I/O) and Pulse (verified 2026-12-01; `src/Q3Ports.cs`, `SessionPlan.Pulse`)
- **Pulse:** header byte 37 bit `0x10`; the only change when Pulse Quantum3 saves a regular session. A Pulse session needs the Pulse extension to load. Limits on Pulse: 156 channel paths (regular 128), bus budget 74 (66), mono aux max 72 (64); matrix 24x24 either way.
- **Port records:** section 3 (`SecEnd(2)..SecEnd(3)`), 210 bytes each, consecutive, in port order: `[device][connection] 39 02 [u16 ch] [16 x 6-byte slots, card code at +2]` ... `[link kind][link index]` at +208/+209. The 2 bytes before record 1 are Local I/O's link (`01 00`).
- Device codes: SD Rack `02`, D-Rack `04`, SD MiniRack `05`, SD NanoRack `06`, D2-Rack `07`, MQ-Rack `0B`. A device change copies that device's 96-byte slot block (captured from Quantum3) and renames its sockets.
- Connection codes: MADI n = n (1..6), DMI n = `1F+n`, Opto L.id = `80 + 40*(L-1) + (id-1)` (1.11 = `8A`, 2.24 = `D7`). u16 ch = 64 at 48k / 32 at 96k for a redundant MADI pair ("nR", takes ports n and n+1), else 0. Link kind/index: MADI 2,(n-1); DMI 5,(n-1); Opto (5+L),(id-1).
- 96 kHz (checked 2026-12-03 in Quantum3 offline): Audio I/O offers only MADI pairs, shown as "MADI 1/2", "MADI 3/4", "MADI 5/6" (stored as the "nR" codes, u16 ch = 32); no single MADI ports. A rack takes two BNC pairs.
- SD MiniRack / NanoRack cards (checked 2026-12-03 by setting cards in Quantum3 and diffing its save): the 16 slot entries are by physical slot, entry s-1 = input side of slot s, entry 8+s-1 = output side. A Line out in MiniRack slot 3 = entry 10 `80 00 01 ..` (the 80 flag stays). Socket objects follow the slot: slot s = sockets 8(s-1)+1..8s on that side, so slot 3 Line outs are output sockets 17-24.
- Port name: a `CA 00 6C 00 [type 1C+port / 4E+port] [len] name` record (32-byte field) before the input and the output sockets. Default name = `Rack ` + the connection (`Rack 3` on MADI 3R, `Rack D1`, `Rack 1.11`).
- Sockets per device as Quantum3 sets them: D-Rack Mic x32 / Line out x8; D2 Mic x48 / Line out x16; MQ Mic x48 / Line out x24 + AES out x8; SD default Mic x56 / Line out x40 + AES out x16. MiniRack / NanoRack cards come only from hardware (Conform), so offline their sockets are blank.
- Connection lists in the GUI: MADI takes SD Rack, D-Rack, D2-Rack, SD MiniRack, MQ-Rack (plus third-party types not offered here); Opto takes SD Rack, D-Rack, SD MiniRack, NanoRack. "Ports 1 to 6 recommended to remain MADI".
- Verified: app-written sessions (Pulse, D-Rack on MADI 2 named "Stage L"; regular, SD Rack on Opto 1.11) load; Audio I/O shows the device, connection, name, sockets and patches.

### Adding / removing ports and DMI cards (verified 2026-12-01 against Quantum3 "add port" / "remove port"; `src/Q3PortEdit.cs`)
- Section 3 always ends with room for 49 records: record 1 = `SecEnd(3) - 49*210`. A removed port leaves a zeroed record with `+3 = 02`; Quantum3 doesn't renumber (gaps), the app only adds at the end / removes the last and reorders by moving configs. 0 ports (Local I/O only) loads.
- Every record after the slots: 42 zero bytes, 32 x `FF`, 32 zero bytes (first byte sometimes `80`). `+2` = `39` for 56-socket devices, `40` for 64-socket network DMI cards.
- A port owns n = 56 / 64 socket objects per direction, types `1C+p` (in) / `4E+p` (out), max p 48, placed after the lower ports' objects of the same direction. Input object 212 bytes, output 180 (templates in `Q3PortHex.cs`, from Quantum3's own add). The object count marker `D3 00 [u32]` before the first object grows by 2n.
- Name table: per direction a list = 116-byte header (the port name record, u32 socket count at +112) + n x 125-byte records (`+4` idx, `+5` type, `+6` u16 display = idx+1, `+8` name, `+84` u16 slot = idx), appended at `SecEnd(5)` (in list, then out list). **The u32 just before the first list header ("INTERNAL", type 1B) counts the lists: 25 in a 3-port session, +2 per port.** Without it Quantum3 ignores the added ports.
- Card group text lists (inputs, outputs) are padded for 6 ports (8 lines each after "Local …") and each is followed by one 4-byte entry per line `[00][first socket][type][00]`; Quantum3 adds 8 lines + 8 entries per port past 6 and never shrinks them.
- DMI cards (device / code / sockets): ADC `29` 56, DAC `2A` 56, AES `2B` 56, Waves `2D` 64, Aviom `2E` 56, Dante `2F` 64, Hydra `31` 56, Mic `32` 56, Dante64 `33` 64, AMM `35` 64, ME `36` 56, KLANG `38` 64, AVB `39` 64. Only on DMI connections. Default name = card prefix + ` D` + slot ("Dante D1").
- Verified loads: 8 ports incl. DMI Dante / AVB (64 sockets), D-Rack, MQ-Rack, Opto SD Rack; all ports removed; ports reordered (cards and socket names move with the port).
## Aux display order (oracle 2026-11-30: `ao_base` = default, `o_ax_st` = aux order popup, all stereo moved above mono)
- Quantum3 allows any mix of mono and stereo in the aux order popup (stereo above mono is fine).
- Changes: aux name records (type 05) listed in the new display order (each keeps its internal idx); number = display position; default names renamed to the display number (object, blocks, trailer, "Aux n R"); aux R records reordered by their mains; bus slots (+84) re-run in record order (R after its main).
- Every bus-keyed entry run is regrouped in display order: input sends (sec 2, 12 entries per aux) and sec 33 `21EA`. Object indexes and values do not change.
- Quantum3 lights "rebuild banks vertically" when the aux order changes.
- `Q3Session.SetAuxDisplayOrder` reproduces `o_ax_st` exactly (name records and every object parameter; CLI `--auxorder in out stereo`). Not yet loaded in Quantum3.

## Unused channels and busses (writer policy, 2026-11-30)

The Quantum3 oracle files show this behaviour:
- `o_in_clear`: input "clear all" leaves every channel unpatched (source 0).
- `o_mo_auto`, `o_grp_auto`, `o_aux_auto`: output auto-route patches every leg, used or not. All 24 matrix outs are patched.

The writer differs from Quantum3 on purpose:
- A channel that no list row uses gets source `0100` = 0. This includes the template's default "ch n ← Mic n" patch.
- Output auto-route patches only the busses in use: auxes with a mix, groups from the Groups page, and matrix outputs with a name or sends.
- The input auto-route key no longer patches unused channels.
- Output sockets fed or claimed by a bus the show doesn't use are emptied (source `1200` = 0, and the `0EFE` claim released). That covers auxes without a mix, matrix outputs without a name, sends or socket, groups missing from the Groups page (only when the page has groups), and busses a restructure removed. Matrix outputs are only decided on when the writer is given a matrix; the app leaves it out only for an opened show whose matrix the page can't hold (until the user edits or clears the matrix), and those sockets stay as in the file.
- Reading a matrix back (`Q3Reader.ReadMatrix`): sources map to Mixes rows (aux) or Groups-page rows (group, Master first). A source of another type, a low byte ≠ 0, leg > 1, or an off send whose level isn't −150 makes the page stay empty so the file's matrix is left untouched (it couldn't be written back unchanged). Open → save of ml.ses (2 sources, 24 patched outs) and test123.ses is byte-identical.
- An aux leg that this write patched feeds only those sockets. The template's other sockets for that aux are emptied.

Check a file with CLI `--patches in.ses out.txt`. It dumps the input patches, the output-socket sources and the bus claims.
