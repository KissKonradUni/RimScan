# Contributing

Thank you for wanting to help! This is a security mod, so there are a few more rules than usual.

## Without writing code

- **Wrong flag:** a good mod is flagged, and you think that the rule is too strict.
- **Bug:** something does not work, looks wrong or is badly explained.
- **Translations:** English and Hungarian were read by a person, the other 16 languages are machine
  translations. Corrections from native speakers are very welcome, also for a single sentence. The texts
  are in `src/RimScan.Mod/Languages/<language>/Keyed/RimScan.xml`. Keep `{0}` and `{1}`, and do not make a
  text sound safer or more certain than the English one.
- **Windows and macOS:** nobody has tested them yet. "It works" is a useful report, too.

A way around RimScan, or a malicious mod, goes to the [private report](SECURITY.md).

## Pull requests

A pull request has to be read and understood by a person who knows what they are doing, before it is
opened. That person is you: I should not be the first human who reads it.

1. **You can explain every line.** I will ask about it. "The AI wrote that part" is not an answer.
2. **AI as a tool is fine, pure AI code is not.** Say in the pull request how you used it. If an account
   without a history sends generated code that nobody has read, I close it without a review.
3. **Small and with one purpose.** For anything bigger, please open an issue first, so that you do not
   work for nothing.
4. **With tests.** A new or stricter rule needs a fixture that is caught, and one that is close to it and
   is not. A looser rule must not let any existing fixture through.
5. **Say what it does to real mods.** For a change of the rules, run `rimscan scan` on your Workshop
   folder before and after, and write down what changed and out of how many mods.

Is the double standard fair, as Claude wrote most of this code? The point is not who typed it. Someone has
to know what is in it and answer for it. For the existing code, that is me. For yours, it is you.

**Raise `rulesetVersion` in `rules/rules.json`** with every change of the rules, or players keep the old results
for mods that did not change. A test reminds you. It cannot see changes of the scanner itself, so please think of
it there as well: if the same mod can get another result, it needs a new version.

## Rules that do not change

- A scanned file is never loaded or run, not in tests either.
- No networking, anywhere. No telemetry, no online lists, no updates of the rules.
- Every scanned file is hostile input: parsing has limits and must not crash.
- Libraries are only trusted by SHA-256, and the hashes come from official releases, never from a mod.
- No package dependencies in the analyzer and the mod.
- Never commit malware, DLLs of other mods, or code and art of the game.

## Style

Look at the code around yours. Small files with one job, comments that say why, plain English.
Commit messages are short, in past tense, and end with a full stop: "Added a rule for zip files."

[DESIGN.md](DESIGN.md) explains how everything fits together, and why.
