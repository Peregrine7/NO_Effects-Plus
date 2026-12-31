# Effects Plus

A mod for [Nuclear Option](https://store.steampowered.com/app/2168680/Nuclear_Option/) that improves how flares, rockets, missiles, wingtip vortices and smoke look. It changes only looks.
\

- **Flares** burn with a flame that streams back with their airspeed, and throw sparks at launch.
- **Rockets and missiles** have detailed flames, sparks and smoke that suit their motors, from four libraries that you can mix for each missile. Rocket pods have a backblast, and ballistic missiles glow as they come back down.
- **Wingtip vortices** are hollow, twisting tubes near the camera.
- **Contrails** follow jets, rockets and missiles high up, until the air gets too thin.
- **Smoke and trails** get darker in the shadow of terrain.
- **Shadows on terrain** from mountains and hills can reach up to 50 km.
- **Motion blur**, in outside views and in [Nuclear Replay](https://github.com/Talamander/nuclear-replay), keeps what the camera follows sharp. It is off in flight until you turn it up.

An actually usable BepinEx settings menu 
<img width="617" height="761" alt="image" src="https://github.com/user-attachments/assets/25410328-9f49-46a7-8900-9f6df6bbcbae" />


One setting turns the whole mod on or off, and most parts have their own, with a button that measures what costs frame rate: see [docs/CONFIGURATION.md](docs/CONFIGURATION.md). It works on its own, and uses the smoke of [Better Flares](https://github.com/WaifuLiller/BetterFlares) if that is installed.

## Build it yourself

You need the [.NET SDK](https://dotnet.microsoft.com/download). If the game isn't in the default Steam folder, create `GameDir.local.targets` next to the project first:

```xml
<Project><PropertyGroup><GameDir>D:\SteamLibrary\steamapps\common\Nuclear Option</GameDir></PropertyGroup></Project>
```

Then, with the game closed, build it and copy it into the game:

```powershell
dotnet build EffectsPlus.csproj -c Release -p:InstallToGame=true
```

After a change to a shader, first run `scripts/build-shaders.ps1` with a Unity no newer than the game's (6000.3).
