# List2DiGiCo

List2DiGiCo turns a band's input / output list into a DiGiCo **Quantum3 showfile** (`.ses`) that loads straight on the console or
in the Quantum3 offline software. It writes the file itself: you don't need a console, OSC, or Quantum3 running.

## What goes into the showfile

- **Session structure**: a 1:1 copy of Quantum3's Session Structure window.
  - Title, 48 / 96 kHz, and the channel count.
  - Mono / stereo auxes, plus mono / stereo / LCR / LCRS / 5.1 groups. Master takes the widest format in use.
  - Channel, aux and group order. Stereo input channels.
  - The live spare channel-processing and bus counters, with Quantum3's limits.
  - The initial-state keys: clear all, auto-route, aux / direct sends pre-fader, and SD Rack Default.
- **Inputs**:
  - Channel name and socket patch. Stereo channels (R = the socket after L).
  - Analog gain and 48V on the socket.
  - HPF and 4-band EQ starting points from the mic / instrument rules.
  - Fader and group routing.
- **Monitor mixes**:
  - Aux names, mono / stereo, and output socket patch.
  - A first-pass mix from the rules (pre- or post-fader sends, stereo pan) that you can edit.
- **Groups**:
  - Names, width (mono to 5.1), output sockets per leg, and input routing.
- **Matrix**:
  - Matrix inputs fed from groups or auxes, send levels, output names and sockets.
- **Auto-route**: aux, group and matrix outputs the show uses (an aux with a mix, a group from the Groups page, a matrix output with a name or sends) take the next free line, AES and Aviom outs, in Quantum3's own order. Unused busses stay unpatched, and so do input channels no list row uses (Quantum3's own auto-route patches everything).

## Run (Windows)

The desktop app (Avalonia, .NET 8):

```powershell
dotnet run --project ..\List2DiGiCo.App
```

Or run the built `List2DiGiCo.App\bin\Debug\net8.0\List2DiGiCo.exe`. You can pass a list, a `.l2dg` project or a `.ses` file as the first argument.

The command-line core (C# 5, built with the compiler that ships with Windows, no SDK needed):

```powershell
.\build.ps1
.\bin\List2DiGiCo.Cli.exe --write templates\default.ses out.ses inputs.tsv outputs.tsv
```

## Start screen

The app opens on a start screen (the UI is named **List2DiGiCo**). **Home** at the bottom of the left rail brings it back.
- **New project**: a name, the console, the sample rate (48 / 96 kHz), the session (the built-in Quantum3 one, or one of your showfiles as the template), the band's list (PDF, Excel, CSV or a `.ses`) and a folder.
  **Create project** imports the list and saves `<folder>\<name>.l2dg` right away. You can also start empty, or drop a list anywhere on the start screen.
- **Open project**: recent projects on the left (click to open, ✕ to remove one from the list), or open a `.l2dg` / `.ses` from disk.
- **Build**: the databases every project uses.
  - **Microphone / DI database**: add, edit or delete mic presets (analog gain, 48V, and the words that match the list's mic column).
  - **Stageboxes**: pick a rack model, then click each slot of the drawn rack front to choose its card. Meters compare the cards with the rack's budget.
    An SD-Rack holds 7 input cards (slots 1–7) then 7 output cards (slots 8–14), and serves 56 in / 56 out. Cards past the budget are marked and don't reach the console.
    Each card shows its name and has its own colour (inputs in blues and teal, outputs in amber, orange and pink, in / out cards violet); a key under the rack lists them.
    Input sockets are drawn as female XLRs, outputs as male.

## Workflow

1. **Open…** (Ctrl+O) or drop a file on the window:
   - An input / output list: PDF (with a text layer), `.xlsx`, `.csv` or `.tsv`. A file holding both lists is split automatically.
   - Or paste cells copied from Excel or Sheets (Ctrl+Shift+V).
   A **PDF** first opens the column picker. The page is drawn with the tables it found (cyan = inputs, amber = outputs). In the picker you can:
   - Drag column dividers. Double-click adds one; right-click removes one.
   - Resize or move a table, or drag on empty paper to add a new one.
   - Set each column's role from its chip.
   - Use **Same columns on other pages** to copy the layout, or **Read without the picker** to fall back to plain text.

   Then the import window opens:
   - Pick which column is channel / name / mic / notes / input (and stagebox out / mix / name for outputs).
   - Mark rows as in, out or skip, and double-click a cell to fix its text.
   - **Join L / R pairs into stereo** (on by default) joins rows like "Keys L" / "Keys R".
   - **Auto-number channels** numbers channels 1, 2, 3… when the channel column holds stagebox addresses ("SD1-15", "2SD22", "SD2-5").
     The address becomes the channel's input (e.g. rack 2, input 22), so each channel is patched where the list says.
   - **"3-4" = stereo channel 3** shows when the channel column holds cells like "3-4" or "5/6". Some lists mean stereo channel 3,
     others rack 3 input 4. The app picks from the numbering around them (2, "3-4", 5 is stereo); switch it off for addresses.
2. **Inputs**: ✎ cells are typed (name, gain, HPF, notes); outlined ▾ cells are chosen from a searchable list (socket, mic, role).
   The mic and role lists end in **+ Add…**, which saves a new preset to `mics.txt` / `instruments.txt`. Click a channel's EQ to open the channel strip.
   **ST** joins a source's L and R rows (e.g. "Keys L" / "Keys R", or the row on the next input) into one stereo channel: one row with
   L and R lines for name and input, everything else shared, and the channels after it move up one. R is always the input after L (as on the console);
   the console gets the shared name ("Guit L" → "Guit"). ST off splits them again.
3. **Outputs / Mixes**: a stereo mix shows L and R in one socket cell (picking L fills R with the next socket).
   Mix levels: mouse wheel or drag up / down on a level, double-click to type, right-click for off / 0 dB. Instrument families fold into one row that trims the whole family.
4. **Patch → Stageboxes…**: name each rack, set its stagebox type and the sockets in use (like Audio I/O on the console). Socket lists and auto patch follow it.
   Choosing a stagebox you built writes its cards and socket names into the showfile. For example, 7 line-out cards give "1:Line out 1..56".
   Each port offers the layouts built for its rack model (SD-Rack, SD-MiNi, SD-Nano, D-Rack, D2-Rack, MQ-Rack); DMI cards have fixed I/O.
   At 96 kHz a MADI link carries 32 channels, so each MADI rack takes two MADI ports (MADI 1/2, 3/4, 5/6, as Quantum3 shows them; checked in Quantum3 offline). Switching to 96 kHz
   (here, on New project or in Structure) moves single-port MADI racks to a free pair.
   Long dropdowns (sockets, mixes) are grouped by rack and kind. The current value's group opens first, and typing searches all of them.
5. **Groups / Matrix**: as needed. **Routed into** sends a group into another group (loops are refused).
   On **Mixes**, each level cube is coloured by its level: grey (off / -60) through green (0 dB) to red (+10).
6. **Structure** (Ctrl+T): counts, order and initial-state keys, as on the console.
7. **Save showfile** (Ctrl+E). Copy the `.ses` to the console's Projects folder (or a USB stick) and load it.

Ctrl+1 … Ctrl+7 switch pages. Ctrl+Z / Ctrl+Y undo and redo any change.

## Projects and existing showfiles

- **Save project** (Ctrl+S; Ctrl+Shift+S saves under a new name) writes a `.l2dg` file: lists, mixes (typed levels included), groups, matrix, structure,
  keys, write options and template. Open it again with **Open…**.
- **Open an existing `.ses` for editing**: it becomes the template, and the pages fill from it:
  - Channel names, patch, stereo, gain / 48V, HPF and EQ.
  - Aux names, widths and output patches, plus the monitor-mix send levels and pre / post.
  - Groups, their output patches and the input routing.
  - Saving without changes gives back the identical file (checked byte for byte on Quantum3-saved files).
  - Faders and pan are not read; they stay as in the file.

## Teaching it your preferences

The rule files are per user: `%APPDATA%\List2DiGiCo\config` on Windows, `~/Library/Application Support/List2DiGiCo/config` on macOS (Tools > **Open rules folder**). A new version or a fresh install keeps your edits. Click **Re-apply rules** after editing.
- `mics.txt`: mic → analog gain and 48V
- `instruments.txt`: channel name → role, HPF, EQ, and default gain when no mic is given
- `stageboxes.txt`: rack types and their I/O counts
- `rackmodels.txt` and `cards.txt`: rack models (slots, input / output budget) and I/O cards for **Build → Stageboxes**. `racks.txt` holds the stageboxes you built.

The template is `templates\default.ses` (a Quantum 338 session, software v22). **Build → Use another template…** writes into any session of yours instead.

## Limits

- **Stereo inputs**: R is always the socket after L (L = Mic 39 → R = Mic 40), as on the console. It gets the same gain / 48V.
  The build log warns when that socket is missing or already used by another channel.
- **SD Rack Default** resets the preamps exactly as Quantum3 does. On the console it also re-conforms each rack to its hardware
  default, which can rename sockets (e.g. a rack's mic inputs become 64 MADI channels). That part is left to the console.
- **Rebuild banks** is kept as a setting only: the fader-bank layout is not rewritten. Without it Quantum3 keeps the template's
  layout, which matches "horizontally".
- Not written: dynamics, inserts, delay / polarity, control groups, snapshots, FX, GEQ, channel colours. Set these on the console.
- **Stageboxes** chooses among the racks the template session has (Local and racks 1–3 in the built-in one); it does not add racks to the file.
  A built stagebox sets the cards and socket names of a rack that is already there (checked in Quantum3 offline).
  On a console, a real rack with other cards may be re-conformed to the hardware it detects.
  On an SD MiniRack / NanoRack each card keeps its own slot (slot 3 = sockets 17-24), as Quantum3 stores it (checked in Quantum3 offline); the console still re-reads the cards when the rack connects.
- **Group → group routing** is written to the file but has not been checked in Quantum3 yet.
- Scanned (image-only) PDFs have no text to read. Export the list from Excel or Sheets instead.
- macOS: the app is Avalonia and the core is plain C#. A Mac build is planned but not started.

## For developers

- `src/`: the core. `Q3Session` reads and edits the `.ses` binary, split by area: patch, routing, surround groups, inputs,
  initial-state clears, reader. `ShowfileWriter` applies a list to a template.
- `docs/Q3_SES_FORMAT.md`: the reverse-engineered file format, each finding checked against Quantum3 offline.
- `tools/research/`: the oracle scripts used for that, which drive Quantum3 offline (load, Session Structure, save, OSC read-back) and diff the files.
- CLI research helpers: `--layout`, `--busdemo`, `--initstate`, `--readshow`, `--setraw`, `--objs` (see `src/Program.cs`).
