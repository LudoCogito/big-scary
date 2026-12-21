# Big Scary — Hunter (0.14.0)

A mod for Big Walk. Strange player-shaped figures appear during a session and come for you.
There is only ever one of them out at a time.

**Everyone in the session needs the mod, at the same version.** The host's game decides when
and where a hunter appears; everyone else's game shows its effects and handles being caught.
A player without the mod sees an ordinary extra player walking around and cannot be caught.

Windows and Linux/Steam Deck (Proton) only. It does not work on the Mac version.

## Install

1. Download **BepInEx 6, build 794, "Unity.IL2CPP-win-x64"** from
   https://builds.bepinex.dev/projects/bepinex_be
   (Linux and Steam Deck players take the same Windows build.)
2. In Steam, right-click Big Walk → Manage → Browse local files. Unzip BepInEx there, so that
   `winhttp.dll` sits next to `Big Walk.exe`.
3. Unzip this mod into the same folder. `BigScary.Hunter.dll` must end up in
   `BepInEx/plugins/`.
4. **Linux / Steam Deck only:** in Steam, right-click Big Walk → Properties → Launch options,
   and enter `WINEDLLOVERRIDES="winhttp=n,b" %command%`
5. Start the game. The first start takes a few minutes and needs an internet connection while
   BepInEx prepares itself. A console window opening next to the game is normal.

To check it loaded, open `BepInEx/LogOutput.log` and look for
`Big Scary — Hunter` … `Loaded version 0.14.0`.

To remove the mod, delete `BepInEx/plugins/BigScary.Hunter.dll`. To remove everything, also
delete the `BepInEx` folder, `winhttp.dll`, `doorstop_config.ini` and `.doorstop_version`.

## The hunters

A caught player is sent back to the start of the world without the things they were carrying.

| Hunter | Comes when | What it does |
|---|---|---|
| **Black** | You are alone | Runs you down. Drains colour and voice around it and carries a deep drone. Catches on touch. |
| **Blue** | You are alone | Walks toward you backwards, flailing its arms, with a kookaburra's laugh. Catches on touch. |
| **Yellow** | You are alone | Follows a few steps behind and repeats what you say in a broken voice. Never touches you. |
| **Red** | Two or more of you stay in one place | Appears where nobody is looking and creeps closer. It stands still while anyone looks at it. Catches if it reaches you unseen. |
| **Green** | You are out in the open | A slow giant. Picks up whoever it reaches and holds them for a few seconds before they are sent back. After a while it walks away. |

How to get rid of them:

- **Black, blue, yellow:** get within 10 m of another player, fire a flare gun, reach the
  starting area, or outrun it.
- **Red:** keep looking at it, or all walk 40 m away from it.
- **Green:** go indoors or under cover, or keep your distance until it leaves.

Nothing appears in the starting area, or in the first 30 seconds of a session. After a hunter
leaves there is a pause of one to three minutes before the next (five minutes after a flare).

## Host test keys

These work for the host only and ignore the usual conditions.

| Key | Does |
|---|---|
| F9 | Black hunter on yourself |
| F4 | Blue hunter on yourself |
| F2 | Yellow hunter on yourself |
| F8 | Red watcher on yourself |
| F3 | Green giant near yourself |
| F10 | Make the hunter run away (the giant starts walking off) |
| F11 | Make the hunter vanish |

## Settings

After the first start the settings are in `BepInEx/config/com.bigscary.hunter.cfg`; each one
has a description. Timings, distances and which hunters are enabled follow the **host's** file.
Colours, sounds, the echo and the catch distance follow each player's own file, so it is
simplest if everyone leaves those alone or shares one file.

Useful ones: `[Hunt] NightOnly`, `[Hunt] AutoSpawn` (false = keys only), `Enabled` under
`[Watcher]`, `[Giant]`, `[Flailer]` and `[Echo]`, and `[Echo] Threshold` (raise it if the
yellow hunter repeats background noise).

## Known limits

- The yellow hunter's echo is only heard by the player who spoke.
- The mod has had little testing with more than one player. If something goes wrong, set
  `[Debug] Verbose = true`, play until it happens again, and send `BepInEx/LogOutput.log`.
