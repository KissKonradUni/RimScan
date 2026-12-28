# Changelog

What changed for players, newest first. The details are in the commits.

## 2026-12-28, second update

**Fixed**

- On macOS, RimScan broke other mods, such as Vanilla Expanded Framework. This was tested on Linux with the same
  limit that the game has on macOS, not on a real Mac.
- On all systems, a mod could run before RimScan with a small trick. RimScan goes first now.
- Dead links and files that cannot be opened do not stop the game any more. They are reported, and a dead link is
  called one.
- The game could crash when RimScan closed it. This is a race condition in the game, which RimScan now avoids.
- After a change of the rules, "Allow" could be selected already for a mod that you were asked about again.

**Fewer questions**

- An "Allow" stays until the mod can do something new, not only until its next update. Mods that look dangerous
  are still asked about after each update.
- Mods that we looked at are marked as checked, and start without a question. If a checked mod can do something
  that it could not do when we checked it, RimScan flags it again and says what is new.
- There is no window if all flagged mods are checked.

**New window**

- It only shows the mods that need a decision, with one reason for each. "Show details" brings back everything.
- Dangerous mods that we looked at have a grey icon instead of a red one. They still need your decision.

**Texts and rules**

- New comments for Achtung!, Range Finder and RimTunes. There are 23 now.
- More than 100 corrected texts in 17 languages. They are still machine translations, so corrections are welcome.
- Four short texts claimed more than RimScan knows, such as "Find passwords" for a mod that only knows where they
  are.
- RimScan checks all mods again by itself when its rules or its scanner change.

## 2026-12-28, first update

- Sockets that only reach programs on the same computer do not count as network use any more.

## 2026-12-27

- First version.
