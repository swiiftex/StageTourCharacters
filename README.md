# Stage Tour Characters

A [MelonLoader](https://github.com/LavaGang/MelonLoader) mod for **Stage Tour** that replaces the game's characters with custom [YARG](https://github.com/YARC-Official/YARG) characters (`.yargchar` files). The custom models play all of the game's own animations, in the menus and on stage.

**No characters are included.** You need your own `.yargchar` files.

> **Online play:** the swap only happens on your screen. The mod saves and sends nothing, so other players see the normal characters. You will also see your models on other players who picked a replaced character. Modding the game may still be against its terms, so use it online at your own risk.

## Install

1. **Open the game folder.** In Steam, right-click **Stage Tour > Manage > Browse local files**. This is the folder with `StageTour.exe` in it.
2. **Install MelonLoader**, if you don't have it yet:
   - Download `MelonLoader.x64.zip` from [MelonLoader v0.7.3](https://github.com/LavaGang/MelonLoader/releases/tag/v0.7.3), the version this mod is tested with.
   - Extract it into the game folder, so that `version.dll` sits next to `StageTour.exe`.
3. **Install the mod.**
   - Download `StageTourCharacters-vX.Y.Z.zip` from [Releases](https://github.com/swiiftex/StageTourCharacters/releases).
   - Extract it into the game folder and let it merge with the folders already there.
4. **Add your characters.** Put the `.yargchar` files in `UserData\StageTourCharacters`.
5. **Start Stage Tour.** The first start with MelonLoader takes a minute or two while it prepares the game.

## Where the files go

```
STAGE TOUR\
├── StageTour.exe
├── version.dll                      MelonLoader
├── MelonLoader\                     MelonLoader
├── Mods\
│   └── StageTourCharacters.dll      this mod
└── UserData\
    └── StageTourCharacters\
        ├── First.yargchar           your characters go here
        ├── Second.yargchar
        └── assignments.txt          written by the mod
```

Put the files directly in that folder. Subfolders are not read. Restart the game after adding or removing files.

## Who replaces whom

Your files are sorted by name and handed out from the top of the game's character list, which is alphabetical:

| Your files | Stage Tour character |
|---|---|
| 1st | Amara Cruz |
| 2nd | Andre Whitlock |
| 3rd | Asher Dreven |
| … | … |

- **To play as a custom character,** pick the Stage Tour character it replaces. All of that character's outfits show the custom model.
- **To see the full list,** open `assignments.txt` after starting the game once. It names every character and the file that replaces it.
- **To choose the order,** put numbers in front of the file names, such as `01 Name.yargchar` and `02 Name.yargchar`.
- Characters without a file stay as they are. If you have more files than there are characters (51 when this was written), the extra ones are not used.

## Making characters

The mod loads the same `.yargchar` files as YARG on Windows. These are Unity asset bundles with a humanoid character prefab inside, exported from the YARG Unity project. A model needs:

- a humanoid avatar, such as the one a VRM model gets on import,
- URP materials. Other shaders show up pink.

## Limitations

- Facial animation and cloth or hair physics do not run.
- Models are scaled to the game character's hip height. If the proportions are very different, hands can miss the instrument a little.

## Troubleshooting

Look for `Stage_Tour_Characters` in `MelonLoader\Latest.log`.

| What you see | What to do |
|---|---|
| `No .yargchar models in …` | The files are in the wrong folder. The message shows the right one. |
| `… is not a Unity asset bundle this game can read` | The file is damaged, or was made with a Unity version the game can't load. |
| `The model has no humanoid Animator` | The model was exported without a humanoid avatar. |
| `Bones not matched: …` | Those bones are missing from the model and won't move. Missing finger or toe bones are usually fine. |
| It stopped working after a game update | The game's code changed, so the mod may need a new build. |

To report a model that bends the wrong way, set `DumpRigs = true` under `[StageTourCharacters]` in `UserData\MelonPreferences.cfg`. The mod then writes the skeletons to text files in `UserData\StageTourCharacters`.

## Uninstall

Delete `Mods\StageTourCharacters.dll`. To remove your characters too, delete `UserData\StageTourCharacters`.

## Building

You need the .NET SDK (6 or later), and Stage Tour with MelonLoader installed and started once, so that `MelonLoader\Il2CppAssemblies` exists. Those generated game assemblies are not in this repository.

```powershell
.\build.ps1            # builds and packages dist\StageTourCharacters-vX.Y.Z.zip
.\build.ps1 -Install   # also copies the mod into the game's Mods folder
```

Pass `-Game "<path>"` if Stage Tour is not in the default Steam library. After a game update, start the game once so that MelonLoader regenerates its assemblies, then rebuild.

## How it works

- The game tags every character it spawns with an ID. The mod looks that ID up in its assignments.
- The game's character keeps playing its animations, but its body is hidden. Instruments stay visible.
- Stage Tour's skeletons are not Unity humanoids, so the mod pairs the bones itself. It lines the two rest poses up once, then copies each bone's rotation every frame.

Not affiliated with RedOctane Games or YARC.
