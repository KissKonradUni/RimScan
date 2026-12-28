# RimScan: design

A static scanner for RimWorld mod DLLs. It loads first, checks the code of every active mod before any other mod runs, and shows one results dialog if something looks wrong.

Status: M1 to M4 are done, and the results are in Section 11. The code decides if it differs from this file.

## 1. Goals and limits

**Goals**

- Catch common, low-effort malware: infostealers, downloaders, and worms that publish through the Workshop.
- Catch updates that suddenly gain a dangerous capability.
- Explain every finding with evidence: the capability, the target, and the method that uses it.
- Stay quiet for legitimate mods. The target is **almost no legitimate mod rated Critical, and an explanation for every common mod that is flagged**. A fixed percentage would mean hiding real abilities: a mod that loads code or starts programs deserves a question, even if it is harmless.

**Not goals**

- Proving that a mod is safe. The UI says "nothing suspicious found", never "safe".
- Stopping a targeted attacker who studies the rules.
- Sandboxing. .NET has no in-process sandbox, so code that runs has the full permissions of the user.
- Scanning assets or XML for gameplay problems.
- Any networking: no telemetry, no online hash list, no rule downloads. An online list needs a backend, and it would be one more thing to compromise.
- RimWorld 1.6 and older. The mod supports 1.7 only. The CLI may scan older DLLs.

## 2. Rules for Claude Code

1. **Never load or execute a scanned assembly.** Use `System.Reflection.Metadata` and `PEReader` only. No `Assembly.Load*`, no `MetadataLoadContext`, no running of mod code in tests.
2. **`Core` and `Cli` never reference game assemblies.** Only `Mod` does.
3. **No networking code anywhere**, including tests.
4. **Treat every scanned file as hostile input.** Parsing must have bounds and must not crash the process.
5. **Do not guess RimWorld 1.7 internals.** Section 10 lists what is unverified. Check it against the installed game, or ask.
6. **Work one milestone at a time** (Section 11). Stop at each gate and report the results.
7. **Do not invent numbers.** Write `TODO: measure` until there is a measurement.
8. Never commit real malware, third-party mod DLLs, or decompiled game code.
9. Comments and commits are in English. Commit messages are short, past tense, sentence case, and end with a full stop: "Added P/Invoke extraction."

## 3. Layout

```text
src/
  RimScan.Core/     Analyzer, rules, tiers, hashing. No game references.
  RimScan.Cli/      Command-line frontend.
  RimScan.Mod/      Loader hook, dialog, in-game report. RimWorld 1.7 only.
tests/
  RimScan.Tests/    Unit and fixture tests.
  Fixtures/         Source of small, inert test assemblies.
rules/
  rules.json        Detection rules, shipped with the mod.
```

All projects target `net10.0`. The analyzer is a separate library because the CLI can then test the rules against hundreds of mods without starting the game.

`System.Reflection.Metadata` is preferred over Mono.Cecil. It exposes the PE headers directly, and it avoids a possible version conflict with the Cecil used by Harmony.

## 4. Startup flow

1. RimScan is first in the mod list, so its code runs before the others. It scans at the earliest point, and holds loading in its `Mod` constructor until the flow is finished (Section 10).
2. Find the active mods and the assemblies that each one will load.
3. Compute a code key for each mod (Section 5).
4. Skip mods whose key is already known as clean or trusted.
5. Scan the rest and compare them with their previous capabilities.
6. If a new or changed mod is Suspicious or higher, or an update gained a dangerous capability, show **one dialog** listing all of these mods.
7. Apply the choices, save the state, and either continue or quit.

At this point the other assemblies may already be loaded, but loaded does not mean executed. This is why holding the first constructor can work.

A notification that does not pause loading is not enough. The next constructor would run milliseconds later, and an infostealer does not need more than that.

If RimScan is not first, or if something is above it, it still scans everything and shows a warning. This is damage detection, not protection.

## 5. Hashing

Only runnable code is hashed. An XML or texture change does not make a DLL malicious, so it must not trigger a rescan.

**Runnable files are found by content, not by extension.** Otherwise a DLL renamed to `Chair.png` would be invisible.

| Type | Detection |
|---|---|
| PE (`.dll`, `.exe`) | `MZ` and a valid `PE\0\0` signature |
| ELF | `7F 45 4C 46` |
| Mach-O | Thin and fat magic values |
| Scripts | Shebang, or `.bat`, `.cmd`, `.ps1`, `.vbs`, `.js`, `.sh`, `.py` |

A runnable file with a misleading extension is a finding on its own.

```text
fileHash = SHA-256(file bytes)
codeKey  = SHA-256(sorted (relativePath, fileHash, canRun) of all runnable files)
```

Files that cannot run in this version of the game do not count: those in folders for other versions, build leftovers (`Source`, `obj`), and DLLs that are replaced by one with the same name in a more important folder. This follows the loader of the game, so an old folder does count if it is the newest one that the mod has. `canRun` is part of the key because a changed `LoadFolders.xml` can activate a DLL that was there all the time.

- Folders with a condition such as `IfModActive` always count.
- DLLs in unusual folders count, as some mods load them from there, even from other mods.
- If the mod can load code by itself, every file counts.
- A folder outside of the mod, through `LoadFolders.xml` or a link, is a finding on its own.
- Programs inside of a DLL are scanned like files.

**Exception:** some assemblies can turn data into code, through `Assembly.Load(byte[])`, `LoadFromStream`, `NativeLibrary.Load` or `Process.Start`. If a mod has one of these capabilities, its key covers every file in its folder. Otherwise the DLL could stay the same while its encrypted payload changes in a "texture".

File size and modification time are never proof that a file is unchanged.

XML-only mods have no runnable files, so they are always skipped after this check. They can still refer to classes in other mods, but the code of those mods is scanned.

## 6. Analysis

### 6.1 What is extracted

For each managed assembly:

- Referenced assemblies, types and members.
- P/Invoke declarations with their library and entry point.
- IL instructions: `call`, `callvirt`, `newobj`, `ldftn`, `ldvirtftn`, `calli`, `ldtoken`, `ldstr`.
- Strings: URLs, IP addresses, webhook addresses, file paths, registry keys.
- Embedded resources, including their type by content.
- `UnsafeAccessor` attributes and their targets.
- Module initializers, static constructors and custom attribute constructors, because these can run early.
- PE facts: the `ILOnly` flag and the `ManagedNativeHeader` directory.

The last item matters because a ReadyToRun DLL contains precompiled native code beside its IL. The two can differ, so an IL scanner could read harmless code while the runtime executes something else. A mod DLL with a non-empty `ManagedNativeHeader`, or without `ILOnly`, is therefore Critical.

A file that cannot be parsed is Suspicious, with the reason "could not be analysed". It is never silently skipped. The same goes for a file or folder that cannot be opened. A link to a file that is not there has a finding of its own, as this is nearly always a mistake. The game goes on without such files, so RimScan does not fail because of them.

### 6.2 Reflection

Reflection is the main way to hide from static analysis, but Harmony mods use it constantly. The scanner first tries to resolve the target with constant propagation inside one method. It covers `Type.GetType`, `GetMethod`, `GetField`, `Activator.CreateInstance` and the Harmony `AccessTools` helpers.

| Resolved target | Result |
|---|---|
| Game, Waylith, Unity stubs, own code, other mods | Ignored, unless the member has its own rule |
| .NET library | Same rules as a direct call |
| Native library | Same rules as P/Invoke |
| Unresolved | Notable, raised by context |

An unresolved target is raised to Suspicious when the same method, or a method it calls directly, also decodes strings or bytes, loads assemblies, or uses the network.

**The assembly name in a reflection target is ignored.** Only the type and the member are compared with the rules, so a DLL that calls itself `Assembly-CSharp` gains nothing.

**Only paths are trusted by assembly name.** To know that a path comes from the game (Section 7), the scanner checks that the call goes to an assembly such as `Assembly-CSharp`, and not to a class with the same name inside the mod. The name is enough here, because the game has its own copy loaded before any mod, and a DLL in a mod does not replace it.

**Trusted does not mean harmless.** Game assemblies also expose dangerous operations, such as wrappers for Workshop upload or opening a URL. These members need their own rules.

### 6.3 Known libraries

Harmony itself uses reflection, IL generation and native calls, so it would always be flagged. Known library builds are allowed by **exact SHA-256**, never by name, in `rules.json`.

## 7. Severity

The tier of a mod is its worst finding or combination. Points are not added together, because a large and harmless mod would collect a high score just by being large.

| Tier | Meaning | Examples |
|---|---|---|
| **Clean** | Nothing notable | Normal game and Harmony calls |
| **Notable** | Unusual, but often legitimate. Report only. | Networking alone, file access outside the game folders, IL generation, unresolved reflection |
| **Suspicious** | Needs a reason | Starting processes, unexpected P/Invoke, bundled native binaries, raw IP addresses, webhooks, Workshop publishing |
| **Critical** | Strong malware pattern | See the combinations below |

**Critical combinations**

- Download and execute.
- Credential, browser or Discord paths, and networking.
- Decoded bytes, and loading an assembly from memory.
- Writing to a startup location (autostart, `Run` registry keys, systemd user units).
- Workshop publishing, and modifying other mods.
- Patching or modifying RimScan.
- Precompiled native code in a mod DLL.

Combinations are evaluated over all files of one mod that count, not per DLL. Otherwise splitting the code into two files would be enough to avoid them.

**Going online and saving files** are both only Notable, also together, as many good mods save pictures or settings. It becomes Suspicious if the same code also knows a place that the game loads code from, such as a mod folder or a name that ends with `.dll`: the game itself would then start the downloaded file at the next launch. This misses a path that is put together in a way that RimScan cannot follow.

**Local sockets** are not the network. A Unix socket only reaches programs on the same computer, such as the profiler of .NET, but uses the same classes. This is only believed if every socket in the DLL is made with the constant `AddressFamily.Unix`, and nothing else in the DLL could make one that goes online. If anything is unclear, all of its sockets count. This misses a mod that lets another program on the computer go online for it.

**Connected parts:** a large mod can have two such parts for unrelated reasons, for example a log upload and a plugin loader. The combinations about downloading, decoding and publishing are therefore only Critical if one method leads to all parts within two calls. Otherwise they are Suspicious.

**The game's own folders:** opening one of them is not reported. This is only trusted if the path provably comes from the game, has no dot in it, and no arguments are given.

**Capability gain:** if an update adds a capability that is Suspicious or higher, or adds networking, the dialog appears even if the total tier is only Notable. "This furniture mod now uses `HttpClient`" is a stronger signal than any absolute rating.

## 8. Rules file

`rules.json` is shipped with the mod and updated together with it. A data file is easier to review and tune than hardcoded checks.

```json
{
  "capabilities": [
    {
      "id": "process.start",
      "tier": "suspicious",
      "title": "Starts other programs",
      "match": { "members": ["System.Diagnostics.Process::Start"] }
    },
    {
      "id": "net.http",
      "tier": "notable",
      "title": "Uses the network",
      "match": { "types": ["System.Net.Http.HttpClient", "System.Net.WebClient"] }
    }
  ],
  "combos": [
    {
      "id": "combo.download-execute",
      "tier": "critical",
      "title": "Can download and start a program",
      "all": ["net.http", "process.start"]
    }
  ],
  "knownLibraries": [
    { "name": "Harmony", "sha256": "TODO: hash of a verified build" }
  ]
}
```

- Unknown fields, duplicate IDs and references to missing capabilities are load errors.
- Checks that need code, such as PE flags and reflection context, are built in. They still have an ID, a tier and a title in this file.
- The example is not the complete ruleset.

## 9. User-facing behaviour

### 9.1 Dialog

At first, the window only shows what needs a decision: the name of the mod, one reason, and the buttons "Turn off" and "Allow". Checked mods (Section 9.3) are one line that can be unfolded. "Show details" shows all flagged mods with everything that they can do, and "Allow this time". RimScan remembers this choice, and never asks which of the two the player wants, as that would be one more question before the game starts.

In both, a click on a mod opens its details: full sentences, our comment, the comment of the author, and the technical evidence behind another button. Critical mods come first, and checked ones last.

**There is no window if all flagged mods are checked.** A window that comes after every update and only needs a click on "Continue" teaches the player not to read it. The log and the settings page name these mods.

The mock-ups are the target for the look. The background of the game stays visible behind all windows. Every sentence comes from a rule, from comparing with the last scan, or from a comment. RimScan never guesses why a mod does something.

| Action | Effect |
|---|---|
| **Allow** | Stays until the mod gains something: any new finding, or an old one that is rated worse. An update that adds nothing goes on without a question. A Critical mod is asked about after each update, and so is one that comes from another folder or Workshop page. |
| **Allow this time** | Continues now and asks again at the next launch. |
| **Turn off** | Removes the mod from the active list. The game restarts after confirmation. |

"Allow low-risk mods" allows all undecided mods at once, except Critical ones. With 20 flagged mods, nobody would read them one by one.

- If any mod is turned off, the game always quits and starts again. A loaded assembly cannot be safely unloaded, so continuing is not offered.
- Before writing `ModsConfig.xml`, create a backup and replace the file atomically. This is also done before a restart with fewer mods. Show the player where the backup is.
- List the mods that depend on a disabled mod before confirming.
- Closing the window quits without changing anything.
- Only **checked** mods have "Allow" selected from the start (Section 9.3). Nothing is preselected for all others.
- "Ask me again" in the settings, and "Allow this time", also work for checked mods. They are remembered until the player allows the mod or turns it off.

### 9.2 In-game report

A settings page lists all scanned mods with their tiers, capabilities and evidence. It also lists Notable findings, which never open the dialog, and lets the user remove trust.

### 9.3 Explanations

Neither kind changes a tier or the code key.

**Ours**, in `notes.json`, by package ID. Anyone can use the ID of another mod, so each note has the code key of the version that we looked at. The user sees if theirs is a different one, and which findings the note does not explain.

A mod is **checked** if we looked at it, and it gained nothing since then. It gets a magnifying glass in a neutral colour, as a green tick would say that it is safe, and it starts without a question. For this,

- the code is exactly the one in the note, or it comes from the same Workshop page and RimScan finds nothing that is not in the list of abilities of the note. Any mod can take a package ID, but not the number of a Workshop page.
- the note explains all serious findings, and the mod is not Critical.

A **Critical mod that we looked at** always needs a decision. But red mostly says "turn it off", which is the wrong advice for a mod that we found nothing harmful in. So its octagon is grey, with the magnifying glass on it, and the text asks to confirm it.

If the mod gained something, however harmless, it is a normal question, and says what is new since the version that we looked at. This is weaker than reading each version: an update can use the same abilities for something else, and nobody notices before we look again. The text says so by naming the date, and by not claiming that anyone read the new code. So a note must only be written after reading the flagged code. `rimscan explain` prints the code key and the abilities for it. New rules can find more in an unchanged mod, so the lists have to be made again after a change of the rules.

**From the author**, in `About/RimScan.xml`:

```xml
<RimScan>
  <reason for="process.start">Opens the converter that you choose in the settings.</reason>
</RimScan>
```

Malware can have such a file as well, so:

- It is shown below the evidence, as something that the author says and nobody has checked.
- It belongs to one finding, and is ignored if that was not found.
- It is one line of plain text with at most 300 characters. A note with a web address is ignored.
- It is never shown for a Critical mod.

### 9.4 Languages

The texts are in `src/RimScan.Mod/Languages/<language>/Keyed/RimScan.xml`, in the format of the game. The game has not loaded its languages when the window opens, so RimScan reads the file itself, for the language in the settings of the game. English is used if there is none. A test checks that each language has all texts and the same placeholders.

### 9.5 Saved state

State is stored as JSON in a separate RimScan folder in the RimWorld user data directory: code key, tier, capabilities, accepted findings, and a hash of the rules and the scanner.

When this hash changes, everything is scanned again. It is a hash and not a version number, as nobody can forget to raise it. A trusted mod that is still flagged asks again only if the new rules find anything that the user has not accepted yet, of any tier, or if they rate an accepted one as worse than before. That is why the tier of each accepted finding is saved as well.

### 9.6 CLI

```text
rimscan scan <path>... [--rules <file>] [--json <file>] [--min-tier <tier>]
rimscan explain <mod-path>
rimscan inspect <dll>
rimscan order <ModsConfig.xml>
```

`inspect` prints the plain facts that were read from a DLL, and `order` checks if RimScan is the first mod. `scan` accepts one mod or a folder of mods, and prints the number and percentage of mods in each tier. Exit codes: `0` nothing at or above `--min-tier`, `1` findings, `2` scanner error.

## 10. How the game loads mods

Tested on RimWorld 1.7.5041 for Linux with `tests/LoaderTest`, on 2026-12-28. Not tested on Windows or on a real Mac, only with the garbage collector limit of macOS (see below).

| Question | Answer |
|---|---|
| Do `Mod` constructors run in mod-list order? | Yes. |
| Does the game create attributes of mods earlier? | Only those that describe a Prepatcher field, and it does this **before anything else**. They can be classes of the mod itself, so their constructors are code of the mod. Other attributes are not created before the constructors are done. |
| Can other mod code run before the first constructor? | **Yes**, in three ways, one after the other: the attributes of Prepatcher fields, the first values of these fields (`[ValueInitializer]`), and `[FreePatch]` methods. Each goes in mod-list order. A module initializer runs right before the first other code of its DLL. |
| Can a window be shown while loading is on hold? | Yes, from the `Mod` constructor. Mods are loaded on a thread of their own, and the main thread goes on drawing. No, from any of the earlier ways: the game holds a lock there that the main thread needs, so it freezes. |
| Is `System.Reflection.Metadata` in the game's runtime? | Yes, version 10. The scanner runs in the game. |

```text
1.54s  First   attribute of a Prepatcher field       thread 39
1.58s  First   scan: 155 facts in 32 ms              thread 39
1.59s  Second  attribute of a Prepatcher field       thread 39
1.65s  First   first value of a Prepatcher field     thread 39
1.65s  Second  first value of a Prepatcher field     thread 39
1.79s  Second  free patch                            thread 39
2.41s  First   Mod constructor                       thread 39
2.41s  First   holds loading                         thread 39
6.45s  First   held: the game drew 497 frames, the window 992 times on thread 1
6.58s  Second  Mod constructor                       thread 39
```

**macOS** has one more limit. .NET builds its garbage collector without regions there, and the game then cannot add a field to a class that already has objects. The fields of all mods are added together, so one that fails takes all others with it. The first version of RimScan had such a field, on `ModContentPack`: its first step never ran on macOS, and the fields of other mods, such as Vanilla Expanded Framework, stopped working. So RimScan only has a field on a class of its own that never has an object.

This can be tested on Linux. The game comes with a garbage collector that has the same limit, and `DOTNET_GCName=libclrgc.so` turns it on, for `tools/mod.sh test` as well. `tests/LoaderTest/run.sh like-macos` does it by itself.

**The hook has two steps:**

1. **The attribute of a Prepatcher field**, before any code of the mods below. RimScan has a class of its own for it, and starts in the constructor. The game cannot draw here, so this has to be fast. RimScan looks for the names of the attributes that make code run early, and only scans the mods that have one. If such a mod is flagged, the game is ended at once, before that code runs, and starts again without it.
2. **The `Mod` constructor.** For all other mods, nothing has run yet. RimScan holds loading, scans them with a progress bar on the screen, and shows the window if it has to.

Searching for the names took 0.29 s for 532 mods, and found 7 mods. Scanning these takes up to 3 s once, most of it for Vanilla Expanded Framework, and only again after an update.

**Rules from the test:**

- RimScan must not have a `[FreePatch]`. Without Harmony, the game cannot load it, and then **resets the mod list of the player**.
- End the game on the main thread. `Environment.Exit` on the loading thread crashed it.
- Do not call `Root.Shutdown()` directly while the game is loading. It frees the memory of the native libraries, but the threads called `AssetPrefetch` still load sounds with it. That is a race condition of the game, and it crashed in 3 of 13 tries (`call` through a freed table of functions in `libwaylithaudio.so`). `MainThread.EndGame()` empties their queue first and waits until they are done.
- In the window, do not use `Widgets.ButtonText`, `Mouse.IsOver`, translations or anything from a `DefOf`. They need things that are not loaded yet. `Widgets.Label`, the window background and `GUI` work.

**A mod that starts too early** is held back: RimScan takes it out of the list, after a backup, and starts the game again. The rest of the list stays. After that, the mod is one more line in the normal window:

- **Turn off:** it stays out of the list. No second restart is needed.
- **Allow** or **Allow this time:** it goes back to its old place in the list, and the game starts once more.

**If the first step did not run**, for example after an update of the game, the second one writes a warning to the log and names the flagged mods that may have started already.

**If RimScan itself fails**, it writes the reason to the log and to `Config/RimScan/stopped.txt`, and ends the game. With the environment variable `RIMSCAN_SKIP=1`, it does nothing. Going on would defeat the purpose, as nobody would know that nothing was checked.

## 11. Milestones

### M1: Core and CLI

PE and IL extraction, runnable file detection, code keys, rules, tiers, `scan` and `explain`.

**Gate:** all fixture tests pass, and a complete Workshop folder can be scanned without a crash. Report the scan time together with the hardware and the number of mods.

### M2: Rule tuning

Run the CLI on Konrád's Workshop folder and review every mod rated Suspicious or higher.

**Gate:** almost no legitimate mod is Critical, every mod rated Suspicious or higher was reviewed and has an explanation in `notes.json`, and every malicious-pattern fixture is still detected. Report *n*, the tier distribution and the most common reasons.

**Result (2026-12-27):** *n* = 525 Workshop mods: 413 Clean, 92 Notable, 19 Suspicious, 1 Critical. All 20 flagged mods were reviewed and explained. The most common reasons are loading code by itself and starting programs.

### M3: Loader test

A very small mod that only answers the questions in Section 10. Use two mods: one that is first and holds loading, and one that logs from an attribute, a module initializer, a static constructor and its `Mod` constructor.

**Gate:** each question has an answer with a log excerpt. Choose the final hook from the results.

**Result (2026-12-27):** all answered, see Section 10.

### M4: Mod

Startup flow, dialog, saved state, `ModsConfig.xml` editing and the in-game report.

**Gate:** no code of a flagged test mod runs before the user has answered. Disabling a mod and quitting leaves a valid mod list. Report the added startup time with a cold and a warm cache.

**Result (2026-12-27):** passed on Linux, with the game tests in `tools/mod.sh`. Not tested on Windows and macOS. Added time with 247 mods on a Ryzen 5 5600X: 12.5 s at the first start, 1.5 s after that.

### M5: Release preparation

README, list of limits, AI-use disclosure, measured results and a process for reporting false positives.

## 12. Tests

Fixtures are small assemblies built from source in this repository. They contain suspicious **patterns**, but they are inert: they are never executed, contain no working payload, and use only reserved addresses such as `example.invalid` and `192.0.2.1`.

Required cases:

- A normal Harmony mod is Clean.
- Networking alone is Notable, but together with a credential path it is Critical.
- A local socket is not networking, but does not hide any other socket in the same mod.
- A pattern split across two DLLs of one mod is still detected.
- Reflection with a constant target gives the same result as a direct call.
- A class in a mod that is named like one of the game, such as `Verse.GenFilePaths`, is not trusted.
- A PE file named `.png` is found.
- An XML edit does not change the code key, but a `LoadFolders.xml` that loads a folder outside of the mod is a finding.
- A DLL for an old version does not count, unless the mod can load it by itself.
- A DLL inside of another DLL is scanned.
- A changed data file changes the code key only if the mod can load data as code.
- Truncated and malformed PE files produce a finding, not a crash.

## 13. Known gaps

- A payload split across two different mods.
- Malicious code above RimScan in the mod list.
- Malware that already runs can edit the saved state or RimScan itself. A local signature would not help, because the key would be on the same machine.
- Heavily obfuscated or virtualised code. Its presence can be flagged, but its behaviour cannot be determined.
- Native binaries are detected, but not analysed.
- A mod that the user trusts by mistake.
- A compromised RimScan update. The project is a target as well.

## 14. Related projects

Read these before M1. If one of them already covers most of this design, contributing Linux support there may be better than starting another scanner.

- [RimNetGuard](https://github.com/bitdanger51/RimNetGuard): pre-load scanner for RimWorld 1.7, Windows only.
- [rim-sentinel](https://github.com/beverage/rim-sentinel): watches Workshop updates for new capabilities.
- [MLVScan](https://www.nexusmods.com/site/mods/1689): pre-load scanner for MelonLoader and BepInEx.
