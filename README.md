# Polyphonic

Polyphonic is a Dalamud plugin for Final Fantasy XIV that adds a **multi-track MIDI Studio**, a **37/61/88-key Wide Keyboard**, and a **6-string Guitar Fret HUD** backed by an integrated custom `.scd` polyphonic audio mixer.

## Highlights

- **MIDI Studio (`/poly midi`):**
  - **Library Explorer:** Folder browser with Back/Forward history, clickable breadcrumbs, drive switcher, multi-keyword search, column sorting, Favorites, Recent history, and Pinned folders.
  - **Now Playing Deck & DAW Track Mixer:** Transport bar with live voice meter, tempo map, `CC 64` sustain pedal, `0.25x..4.0x` playback speed, and a color-coded 9-column mixer (`Solo`, `Mute`, categorized `FFXIV Instrument`, `-3..+3` Octave stepper, centered `0.00–2.00` Volume fader, and `Net` broadcast selector).
- **Local Polyphonic Mixer & Network Pacing:**
  - **Custom SCD Mixer (Default):** Pure C# 48 kHz stereo mixer decoding FFXIV's `.scd` instrument banks (8–256 voices, full MIDI `0..127` range, optional local practice outside Perform mode).
  - **Local Poly / Vanilla Network Pacing:** Enforces FFXIV's `>= 50 ms` network grid, 8-slot FIFO overflow protection, and optional 3–6 string chord thinning when broadcasting in Perform mode.
- **Wide Keyboard (`/poly keys`):**
  - Switchable **37-key (`C3–C6`)**, **61-key (`C2–C7`)**, or **88-key (`A0–C8`)** piano window with mouse click/glissando, `-3..+3` octave stepper, inline voice meter, **Let Ring / Hold / Fixed Gate** sustain modes, and DAW-colored MIDI note highlights.
- **Guitar Fret HUD (Radial Chord Wheel & Fretboard):**
  - Inspired by *Neverness to Everness* (NTE)'s guitar performance system: 6 chord slots (`I`–`VI`) across 5 pages (30 slots), live quality modifiers (`m`, `7`, `maj7`, `sus4`, `add9`, `5`), hammer-ons (`+1` / `+2`), and palm mute.
  - Interactive 6-string visualizer with mouse pick-swipe strumming, damped-sine animations, collapsible fretboard (`0..15`), Compact Strip mode, and natural **Seamless / Soft Fade / Damp** chord transitions.
  - Capo-aware voicing solver (`-12..+24`) supporting `Standard (EADGBE)`, `Drop D`, `DADGAD`, and `Open G`, plus `WrittenPlus12`, `SongConsistentLow`, and `TrueGuitarNatural` registers.
- **Studio UI, Categorized Instruments & Localization:**
  - Switch instruments by category (*Electric Guitar*, *Keys & Plucked*, *Strings*, *Woodwinds*, *Brass*, *Percussion*) directly from Guitar HUD, Wide Keyboard, Track Mixer, or Settings.
  - Select from 5 accent themes (*Rose*, *Electric Blue*, *Mint*, *Violet*, *Amber*) and **English / 한국어 / 日本語** UI localization (`Auto` follows Dalamud / game language).

## Commands

| Command | Action |
|---|---|
| `/polyphonic` or `/poly` | Toggle the active Polyphonic HUD (Guitar or Wide Keyboard) |
| `/poly fret` | Switch to Guitar Fret HUD |
| `/poly keys` | Switch to Wide Keyboard window |
| `/poly midi` | Open Studio window on MIDI Studio |
| `/poly config` | Open Studio & Settings window |
| `/poly arm` | Toggle input capture ON / OFF |
| `/poly mode <a\|b>` | Switch between Vanilla (`a`) and Local Polyphonic (`b`) mode |
| `/poly capo <n>` | Set Capo (`-12` to `+24`) |
| `/poly help` | Print command usage to chat |

## Default Keybinds (Guitar Mode)

Designed around a two-hand **6K home-row layout** (`S D F` / `J K L`) so all six strings, modifiers, and strums sit comfortably under your fingers without stretching to function keys:

```text
Bank / Slots : [1][2][3][4][5][6]   [-][+] Capo   [Z][X] Page Prev/Next
Modifiers    : [Q]m  [W]7  [E]maj7  [R]sus4  [T]add9  [Y]5   |  [U][I] Hammer +1/+2
Home Row     : [A] Mute  [S] S6  [D] S5  [F] S4   |  [H] Up-Strum  [J] S3  [K] S2  [L] S1
Thumb / Sys  : [Space] Down-Strum   [`] Guitar/Keys   [ScrollLock] Input ON/OFF
```

| Group | Action | Default Key |
|---|---|---|
| System | Input ON / OFF Toggle | `ScrollLock` |
| System | Switch Guitar / Keyboard | `` ` `` (`OEM_3`) |
| Chords | Chord Slots `I`–`VI` | `1` – `6` |
| Chords | Page Prev / Next | `Z` / `X` |
| Chords | Capo `-1` / `+1` | `-` / `+` |
| Modifiers | `m`, `7`, `maj7`, `sus4`, `add9`, `5` | `Q`, `W`, `E`, `R`, `T`, `Y` |
| Strings | Pluck `S6`..`S1` (Low E → High E) | `S`, `D`, `F`, `J`, `K`, `L` |
| Strum | Down-Strum (`6→1`) / Up-Strum (`1→6`) | `Space` / `H` |
| Articulations | Hammer-On `+1` / `+2` | `U` / `I` |
| Articulations | Palm Mute / Stop All | `A` |

All bindings can be customized or cleared in `/poly config` → **Keybinds**. Input capture automatically yields whenever chat or an ImGui text field is focused.

## Presets

- Includes 2 built-in starter presets (*Pop Diatonic I-VI (Capo 0)* and *Rock Power Chords (Low)*).
- Supports `.poly.json` / `.json` preset export, import, and clipboard copy/paste in `/poly config` → **Chords & Presets**.

## Build & Test

```powershell
dotnet build .\Polyphonic.sln -c Release -p:Platform=x64
dotnet test .\Polyphonic.sln -c Release -p:Platform=x64 --no-build
```

## License

[MIT](LICENSE)
