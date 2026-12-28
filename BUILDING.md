# Building Peacetime Pace

The mod ships one assembly for RimWorld 1.7, `1.7/Assemblies/PeacetimePace.dll`. It is built with the .NET SDK; the game does
not have to be installed. The build is deterministic: the same sources, packages and SDK give a byte-identical DLL,
independent of the folder it is built in.

## Requirements

- .NET SDK **10.0.405**, pinned in `global.json` (no roll-forward), on `PATH` or named by the variable `DOTNET`.
- Two NuGet packages that hold only signatures, no code. Versions and checksums are fixed in `Source/packages.lock.json`:
  - [Krafs.Rimworld.Ref](https://www.nuget.org/packages/Krafs.Rimworld.Ref) **1.7.5041**, the version of the game it stands for
  - [Lib.Harmony.Ref](https://www.nuget.org/packages/Lib.Harmony.Ref) **3.0.0-rc.11**
- For the checks: Python 3.

## Build

```bash
Source/build.sh            # build and install the DLL into 1.7/Assemblies
Source/build.sh --verify   # build, and fail unless the DLL in 1.7/Assemblies is byte-identical
```

- Any compiler, analyzer or MSBuild warning fails the build. The shared settings and the few analyzer rules that are
  switched off, with their reasons, are in `Source/Directory.Build.props`.
- The script prints the SHA-256 of the DLL. The source tree holds no DLL; to check a release, copy its DLL to `1.7/Assemblies/` and run
  `Source/build.sh --verify`.
- The package contains only the mod's own DLL, never `0Harmony.dll` or any other assembly. `.oeffentlich-ci.toml` lists its files.
- A folder with the marker file `.live-tree` (a mod folder the game is played from) is refused.

## Checks

```bash
python3 -I tools/check_xml.py        # every XML file is well-formed
python3 -I tools/check_defnames.py   # the key binding names that players' settings refer to
python3 -I tools/check_keys.py       # every translation key used in code exists
```

`REUSE.toml` names author and licence of every file ([REUSE](https://reuse.software)); `reuse lint` checks that none is missing.
