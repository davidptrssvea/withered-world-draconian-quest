# Build Draconian Quest Mode v1.3.0

This directory contains the source and build inputs for the Windows mod for the full Steam version of **Dragon Quest Monsters: The Withered World**. The build needs no Steam installation or game files.

## Build on Windows

Use 64-bit Windows with Windows PowerShell and the 64-bit .NET Framework 4.x C# compiler at `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`.

Clone the repository or download **Code → Download ZIP** from the `main` branch on GitHub. From the repository directory, run:

```powershell
Set-Location source/v1.3.0
.\build.ps1
```

The executable and its player README are placed in `source/v1.3.0/build/`. Run the resulting app only for offline solo play. See [the player README](Readme.txt) for usage and compatibility.

## What goes into the build

- `ChallengePanel.cs` implements the Windows interface, adjustable rules, and saved preferences. The build defines `FULL_GAME` to select the full-game code path.
- `FullGameSession.cs` identifies the running Steam full game and checks its executable before the mod applies rules.
- `FullTestEngine.cs` applies the rules to the current game session. The mod modifies the running game's HP calculation in memory.
- `BattleHook.asm` is the assembly source for `FullTestHook.bin`, the embedded battle code. `DraconianQuest.ico` is the embedded app icon.

The build uses the bundled `.bin` and `.ico` resources. To check the native resource against its assembly source, run these commands from `source/v1.3.0` in a Python environment:

```powershell
python -m pip install keystone-engine==0.9.2
python verify_battle_hook.py
```

The check assembles the instructions in memory and compares the resulting bytes with the bundled resource.

## Release provenance

This source snapshot is published on `main`. The original v1.3.0 tag points to the release commit at the time the ZIP was published. The published Windows EXE has SHA-256 `d6eaf1b0c38f579c60b9c36cb24f0097a6471e161a20c6308069593dadd43f96`. A fresh build can have a different file hash because the compiler emits build-specific metadata.
