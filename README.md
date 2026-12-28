<img src="art/Logo-512.png" alt="A thrumbo behind a shield" width="160" align="right">

# RimScan

A RimWorld 1.7 mod that checks your other mods before they start. If one of them can do something
unusual, such as starting programs or finding your passwords, the game waits and asks you what to do.

It finds common harmful patterns. It is not an antivirus, it cannot prove that a mod is safe, and
someone who knows it and tries hard enough can hide from it.

## Who made this

Designed and reviewed by [Konrád](https://github.com/KissKonradUni), written by Claude. The code, the
rules and the translations are from Claude. The design, the decisions, the review and the testing with
a list of 400 mods are mine.

**Why is the whole mod in the first commit?** Because I was a dumbass and forgot to tell Claude to use git.
Again. So there is no history of how it came to be, only the result. I did read all of the source, at least.

## Contributing: read this first

You are welcome here. Wrong flags, missed patterns, translations, tests on Windows and macOS: all of
it helps, and you do not need to write code for most of it.

**Pull requests have to be read and understood by a person who knows what they are doing, before they
are opened.** People run this mod because they trust it with their computer, so:

- You have read every line that you send, and you can explain what it does and why.
- You have built it and run the tests.
- AI as a tool is fine. **Pure AI code from random accounts is not, and will be closed without a review.**

Yes, Claude wrote this code, and that is exactly why the rule exists: someone has to know what is in it.
See [CONTRIBUTING.md](CONTRIBUTING.md) for the details.

Found a way around RimScan, or a mod that is really malicious? Please report it
[privately](SECURITY.md), not in an issue.

## How it works

![Four steps: read, look, connect, ask. Below, the four ratings with the number of mods for each.](art/how-it-works.png)

1. RimScan is the first mod in the list, so its code runs before that of the others.
2. It reads the DLLs of every active mod with `System.Reflection.Metadata`. Nothing is loaded or run.
3. What it finds is compared with [rules.json](rules/rules.json). Some abilities only matter together,
   such as downloading a file and starting it, and more so if the same code leads to both.
4. If a mod needs a decision, the game waits. You turn the mod off, allow it once, or allow it until
   it can do something new.

A flag says what a mod can do, and nothing about its author. Harmony gets one too, because changing
other code is its job. Of 525 Workshop mods, 20 were flagged, and we found nothing harmful in the code
that was flagged.

RimScan never goes online: no telemetry, no downloads, no accounts.

## Limits

- It checks files, not behaviour. A mod that you have allowed is not watched.
- Native code is reported, but cannot be read.
- Mods above RimScan in the list can start before they are checked.
- A path or a name that is put together in a complicated way can stay hidden.
- It cannot undo what a mod did before RimScan was there.
- Tested on Linux only. Reports from Windows are very welcome.
- On macOS, the first version broke other mods, such as Vanilla Expanded Framework. This is fixed, but the game was
  only tested on Linux, with the garbage collector limit of macOS. If something acts up there, please tell me.

More about this is in [DESIGN.md](DESIGN.md), Section 13.

What changed between the versions is in [CHANGELOG.md](CHANGELOG.md).

## Installation

Get it from the [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3864542313), and
put it at the **very top** of your mod list, above Harmony and Core. No other mod is needed.

If the game closes at the start, the reason is in `Config/RimScan/stopped.txt`. With the environment
variable `RIMSCAN_SKIP=1`, RimScan does nothing.

## For mod authors

If your mod was flagged, you can explain it to your players with a file called `About/RimScan.xml`:

```xml
<RimScan>
  <reason for="process.start">Opens the converter that you choose in the settings.</reason>
</RimScan>
```

It is shown below the findings, as something that you say and nobody has checked. It never changes the
rating. If you think that the rule is wrong, please open an issue.

## Building

You need the .NET 10 SDK. The analyzer, the command line tool and the tests do not need the game:

```bash
dotnet build RimScan.slnx
```

```bash
dotnet tests/RimScan.Tests/bin/Debug/net10.0/RimScan.Tests.dll
```

Scanning one mod, or a whole folder of them, without starting the game:

```bash
dotnet run -c Release --project src/RimScan.Cli -- explain /path/to/a/mod
```

```bash
dotnet run -c Release --project src/RimScan.Cli -- scan /path/to/workshop/content/294100
```

The mod itself is compiled against your copy of RimWorld (Linux, with bash):

```bash
RIMWORLD_DIR=/path/to/RimWorld tools/mod.sh install
```

| Folder | What is in it |
| --- | --- |
| `src/RimScan.Core` | The analyzer: reads DLLs, applies the rules, remembers decisions. No game code. |
| `src/RimScan.Cli` | The command line tool. |
| `src/RimScan.Mod` | The mod: startup, windows, settings page, translations. |
| `rules` | What is flagged, hashes of official libraries, and our comments about single mods. |
| `tests` | Tests, and small harmless DLLs with suspicious patterns. None of them is ever run by the tests. |

## Performance

With 247 mods on a Ryzen 5 5600X, the first start took 12.5 s longer and the following ones 1.5 s
(one measurement each). Only mods that changed are checked again.

## License

[MIT](LICENSE). RimWorld is a trademark of Ludeon Studios. This mod is not official, and not endorsed
by Ludeon.
