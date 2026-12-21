# Big Scary

Unofficial mods for [Big Walk](https://store.steampowered.com/app/1478500/) by House House,
and the notes and tools used to make them.

The main one is **Big Scary — Hunter**: strange player-shaped figures appear during a
session and come for you, one at a time. A black one that runs you down, a blue one that
walks at you backwards flailing its arms, a yellow one that repeats what you say, a red one
that only moves when nobody is looking, and a green giant.

**To play it**, see [release/BigScaryHunter-0.14.0/README.md](release/BigScaryHunter-0.14.0/README.md).
Everyone in the session needs the mod. Windows and Linux (Proton) only. It has had little
testing with more than one player.

## What is in here

| Path | What |
|---|---|
| `mods/BigScary.Hunter` | The hunter mod |
| `mods/BigScary.DevTools`, `mods/BigScary.Probe` | Test aids, not for players |
| `tools/` | Small programs for reading the game's class and method names from your own copy |
| `release/` | The built mod and its player README |
| `.claude/skills/` | Working notes written as agent skills: how to set up and build (`modding-big-walk`) and how to add or change a hunter (`making-a-hunter`) |

## No game code

This repository contains none of Big Walk's code, assets or data. The mods are plugins
that call into the game at run time. Building them needs files generated from your own
installed copy of the game; they go in `out/`, which is ignored and must never be committed.
Setup is described in [.claude/skills/modding-big-walk/SKILL.md](.claude/skills/modding-big-walk/SKILL.md).

Big Walk belongs to House House. This project is not affiliated with or endorsed by them.

## Adding a hunter

A hunter is described by four things: the condition in which it appears, its body (colour,
size, sound), how it behaves, and what it does when it reaches you.
[.claude/skills/making-a-hunter/SKILL.md](.claude/skills/making-a-hunter/SKILL.md) explains
where each part lives in the code. It is written for a coding agent but reads fine for people.

## Credits and licence

MIT, see [LICENSE](LICENSE). The build setup started from
[dougwithseismic/bigwalk-mods](https://github.com/dougwithseismic/bigwalk-mods) and notes from
[iameli/big-walk-practice](https://github.com/iameli/big-walk-practice), both MIT. Mods load
through [BepInEx](https://github.com/BepInEx/BepInEx).

`tools/funchook-macos/rosetta-vm-protect.patch` is a change to
[funchook](https://github.com/kubo/funchook) and falls under funchook's own licence.
