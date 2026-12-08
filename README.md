# SuperhotVR_bhaptics
bhaptics support for SUPERHOT VR

Based on the hooks of SanghunK's original [SUPERHOT VR bHaptics mod](https://github.com/SanghunK/bHapticsMods/tree/master/SUPERHOT_VR) (used with his permission), rebuilt for the current Il2Cpp version of the game, current MelonLoader and the bHaptics SDK2 / Player.

## Installation
1. Get the [MelonLoader installer](https://melonwiki.xyz/#/?id=automated-installation) and install the latest version on your game executable.
2. Download the [latest release](https://github.com/floh-bhaptics/SuperhotVR_bhaptics/releases/latest/download/SuperhotVR_bhaptics.zip) of the mod and unzip the contents into the "Mods" directory in your game folder.
3. Start the game. There should be a heartbeat on startup to show you that the mod is working.

## Featured effects
- Gun shots (pistol, shotgun, ...) and dry fire, per hand
- Uzi bursts
- Grabbing objects
- Punching enemies
- Death

## Building
Set `GameDir` in the .csproj if your game is not in `F:\SteamLibrary\steamapps\common\SUPERHOT VR`.
The build copies the DLLs into the game's `Mods` folder and creates `Releases\SuperhotVR_bhaptics.zip`.

## Credits
- Original mod and hooks: [SanghunK](https://github.com/SanghunK)
