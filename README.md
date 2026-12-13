# Polyphonic

An FFXIV Dalamud plugin for **Fret Mode** guitar performance, **Wide Keyboard** playing, and **multi-track local MIDI ensemble** playback. It separates **left-hand chord/capo fretting** from **right-hand 6-string plucking and strumming**, pairs a Capo-aware voicing solver with a radial chord wheel HUD, and bypasses FFXIV's native 16-voice bus limit locally via an integrated custom `.scd` polyphonic mixer.

## Features

- **Radial Chord Wheel (`I`–`VI`) & 5-Page Bank (30 Chord Slots):**
  - Clickable radial wheel wedges or keyboard hotkeys (`1`–`6`), plus `< Prev` / `Next >` bank pagination (`Z` / `X`).
  - Live quality modifiers (`Minor`, `Dom7`, `Maj7`, `Sus4`, `Add9`, `Power5`), live Hammer-On accents (`+1` / `+2` semitones), and Palm Mute (`Backspace`).
  - Interactive 6-string horizontal visualizer with damped-sine pluck animations, resolved note names, FFXIV offsets, and octave-fold badges (`^8` / `v8`).
  - Collapsible Fretboard Diagram (frets `0..15`) with Capo bar and root/hammer-on markers, plus a Compact Strip mode.
- **Wide Keyboard Mode (`/poly keys`):**
  - Dedicated 37-key (`C3–C6`), 61-key (`C2–C7`), or 88-key (`A0–C8`) interactive piano window with mouse click/glissando, octave shifting (`-3..+3`), and 128-note live highlighting.
- **Capo-Aware Guitar-to-FFXIV Voicing Solver (`VoicingEngine`):**
  - Supports `Standard (EADGBE)`, `Drop D`, `DADGAD`, and `Open G` tunings across `Capo -12..+24`.
  - Supports `WrittenPlus12`, `SongConsistentLow`, and `TrueGuitarNatural` register modes, plus `FoldOctave`, `MuteOOR`, and `UnlockedLocal` policies.
- **Dual Dispatch & Custom `.scd` Polyphonic Mixer:**
  - **Custom SCD Mixer (Default):** Pure C# 48 kHz stereo mixer decoding FFXIV's native `.scd` banks (8–256 voices, full MIDI `0..127` range, unlimited sustain option) via `winmm.dll` waveOut, with optional local play outside Perform mode.
  - **Mode A / Mode B Network Pacing:** Enforces FFXIV's `>= 50 ms` network slot interval, 8-slot FIFO overflow protection, and optional 3–6 string chord thinning when sending to Perform mode.
- **Multi-Track MIDI Player & Built-in Library Explorer (`/poly midi`):**
  - Built-in folder/breadcrumb explorer with Back/Forward history, search, column sorting, Favorites, Recent history, and Pinned folders.
  - 9-column per-track mixer (`Solo`, `Mute`, `FFXIV Instrument`, `Oct -3..+3`, `Volume`, `Net`), tempo map, `CC 64` sustain pedal, `0.25x..4.0x` playback speed.
- **Custom Presets:**
  - Includes 2 built-in starter presets (*Pop Diatonic I-VI (Capo 0)*, *Rock Power Chords (Low)*).
  - Supports `.poly.json` / `.json` preset export, import, and clipboard copy/paste.

## Commands

- `/polyphonic` or `/poly` — Toggle the active Polyphonic HUD (Fret or Wide Keyboard).
- `/poly fret` — Switch to Fret Mode HUD (chord wheel + 6 strings).
- `/poly keys` — Switch to Wide Keyboard Mode window (37/61/88 keys).
- `/poly midi` — Open MIDI & Multi-Instrument Mixer tab.
- `/poly config` — Open the Settings, Keybinds, Preset Editor & Diagnostics window.
- `/poly arm` — Toggle input capture Arm/Disarm.
- `/poly mode a|b` — Switch between Mode A (Vanilla Network) and Mode B (Local Polyphonic Hybrid).
- `/poly capo <n>` — Set Capo (`-12..+24`).
- `/poly help` — Print command usage to chat.

## Default Keybinds

All keybinds are customizable in `/poly config` under **Keybinds**:

| Action | Default Key |
|---|---|
| Arm / Disarm Input | `ScrollLock` |
| Fret / Keyboard Mode Toggle | `` ` `` (`OEM_3`) |
| Chord Slots `I`–`VI` | `1` – `6` |
| Bank Prev / Next | `Z` / `X` |
| Modifiers (`m`, `7`, `maj7`, `sus4`, `add9`, `5`) | `F1` – `F6` |
| Capo `-1` / `+1` | `-` / `+` |
| String Plucks `S6`..`S1` | `J`, `K`, `L`, `U`, `I`, `O` |
| Down-Strum (`6→1`) / Up-Strum (`1→6`) | `Space` / `H` |
| Hammer-On `+1` / `+2` | `[` / `]` |
| Palm Mute / Damp All | `Backspace` |

*(Input capture automatically yields when chat or ImGui text input is active.)*

## Building & Testing

Requires `.NET 10 SDK` and Dalamud dev hooks in `%APPDATA%\XIVLauncher\addon\Hooks\dev`.

```powershell
dotnet build .\Polyphonic.sln -c Release -p:Platform=x64
dotnet test .\Polyphonic.sln -c Release -p:Platform=x64 --no-build
```

## License

MIT
