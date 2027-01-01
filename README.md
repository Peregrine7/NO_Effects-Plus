# Effects Plus

A mod for [Nuclear Option](https://store.steampowered.com/app/2168680/Nuclear_Option/) that improves how flares, missiles, explosions, trails, shadows, haze and the view through the canopy look. It changes only looks.
\

- **Flares** burn with a flame that streams back with their airspeed, and throw sparks at launch.
- **Rockets and missiles** have detailed flames, sparks and smoke that suit their motors, from four libraries that you can mix for each missile. Rocket pods have a backblast, and ballistic missiles glow as they come back down. Nozzles glow and smoke for a while after the motor burns out.
- **Explosion flashes:** missiles, bombs, rockets and big shells go off with a short, white hot flash that lights up what is around them.
- **Space explosions:** high up, intercepts and warheads look as they do in space, instead of fire, smoke and mushroom clouds.
- **Wingtip vortices** are hollow, twisting tubes near the camera.
- **Contrails** follow jets, rockets and missiles high up, until the air gets too thin.
- **Smoke and trails** get darker in the shadow of terrain.
- **Shadows on terrain** from mountains and hills can reach up to 50 km.
- **Shadows in haze and fog:** mountains and clouds shade haze and low fog, with shafts of light between. Haze takes some color from a low sun, and flares, fires and lamps make it glow.
- **Sunlight in cloudy weather** stays at full strength in the gaps between clouds and above them.
- **Scratched canopy:** the sun, flares and explosions shine on scratches and smudges in the glass.
- **Lens and banding:** less lens dirt, sun glare that fades behind ridges, and fewer visible steps in dark skies.
- **Motion blur**, in outside views and in [Nuclear Replay](https://github.com/Talamander/nuclear-replay), keeps what the camera follows sharp. It is off in flight until you turn it up.
- **Experimental**, and off until you turn them on: a sky and sunlight from a real model of the atmosphere, shading inside clouds, and AgX colors instead of ACES.

## Pictures

Click one to see it larger.

<a href="docs/demo/00-better-flares-integration.jpg"><img src="docs/demo/00-better-flares-integration.jpg" width="100%" alt="Better Flares with the effects of this mod, off and on"></a>

<a href="docs/demo/explosion-flashes.webp"><img src="docs/demo/explosion-flashes.webp" width="100%" alt="Moving picture: explosions on a road flash bright white behind a banking plane"></a>

<a href="docs/demo/reentry.webp"><img src="docs/demo/reentry.webp" width="100%" alt="Moving picture: ballistic missiles glowing as they come down over snowy mountains at dusk"></a>

<table>
<tr><td width="50%"><a href="docs/demo/06-space-explosions.jpg"><img src="docs/demo/06-space-explosions.jpg" width="100%" alt="Explosions in space: the game's own, two intercepts and a warhead"></a></td><td width="50%"><a href="docs/demo/05-reentry-glow.jpg"><img src="docs/demo/05-reentry-glow.jpg" width="100%" alt="A ballistic missile coming back down, off and on, and several at night"></a></td></tr>
<tr><td width="50%"><a href="docs/demo/01-better-flares.jpg"><img src="docs/demo/01-better-flares.jpg" width="100%" alt="Flares of the mod Better Flares, off and on"></a></td><td width="50%"><a href="docs/demo/11-flare-smoke-shadows.jpg"><img src="docs/demo/11-flare-smoke-shadows.jpg" width="100%" alt="Terrain shadows on flare smoke, off and on"></a></td></tr>
<tr><td width="50%"><a href="docs/demo/07-hollow-vortices.jpg"><img src="docs/demo/07-hollow-vortices.jpg" width="100%" alt="Wingtip vortices, off and on, in the shadow of terrain, and in the shadow of the plane itself"></a></td><td width="50%"><a href="docs/demo/08-contrail-loop.jpg"><img src="docs/demo/08-contrail-loop.jpg" width="100%" alt="A contrail curving across the sky at dusk and splitting into thinner ones"></a></td></tr>
<tr><td width="50%"><a href="docs/demo/03-custom-missile-exhausts.jpg"><img src="docs/demo/03-custom-missile-exhausts.jpg" width="100%" alt="Exhausts of four missiles"></a></td><td width="50%"><a href="docs/demo/13-motion-blur.jpg"><img src="docs/demo/13-motion-blur.jpg" width="100%" alt="Motion blur around two aircraft that stay sharp"></a></td></tr>
<tr><td width="50%"><a href="docs/demo/09-terrain-shadows.jpg"><img src="docs/demo/09-terrain-shadows.jpg" width="100%" alt="Shadows of mountains on terrain, off and on"></a></td><td width="50%"><a href="docs/demo/10-smoke-shadows.jpg"><img src="docs/demo/10-smoke-shadows.jpg" width="100%" alt="Missile trails that get dark in the shadow of terrain"></a></td></tr>
<tr><td colspan="2"><a href="docs/demo/18-haze-light-shafts.jpg"><img src="docs/demo/18-haze-light-shafts.jpg" width="100%" alt="Islands in low fog at sunrise, off and on: hills cast long shadows through the fog, with shafts of light between"></a></td></tr>
<tr><td colspan="2"><a href="docs/demo/16-haze-and-fog.jpg"><img src="docs/demo/16-haze-and-fog.jpg" width="100%" alt="Haze and fog behind a hill at sunrise, with the effect off, at default settings and strong"></a></td></tr>
<tr><td width="50%"><a href="docs/demo/15-haze-shadows.jpg"><img src="docs/demo/15-haze-shadows.jpg" width="100%" alt="Shadows of terrain and clouds in haze and fog over an island, off and on"></a></td><td width="50%"><a href="docs/demo/17-haze-glow.jpg"><img src="docs/demo/17-haze-glow.jpg" width="100%" alt="Haze around a bright light over the sea at dusk, without and with glow"></a></td></tr>
<tr><td colspan="2"><a href="docs/demo/14-scratched-canopy.jpg"><img src="docs/demo/14-scratched-canopy.jpg" width="100%" alt="Specks and fine scratches in the canopy glass, lit by the sun"></a></td></tr>
</table>

## Settings

An actually usable BepinEx settings menu 
<img src="docs/demo/settings-menu.png" width="607" alt="The settings menu: a switch for each effect, grouped by type">


One setting turns the whole mod on or off, and most parts have their own, with a button that measures what costs frame rate: see [docs/CONFIGURATION.md](docs/CONFIGURATION.md). It works on its own, and uses the smoke of [Better Flares](https://github.com/WaifuLiller/BetterFlares) if that is installed.

## Install

You need [BepInEx 5](https://github.com/BepInEx/BepInEx/releases), and [Configuration Manager](https://github.com/BepInEx/BepInEx.ConfigurationManager) for the settings menu (F1).

1. Download the zip from the [latest release](https://github.com/Peregrine7/NO_Effects-Plus/releases/latest).
2. With the game closed, unzip it into `Nuclear Option/BepInEx/plugins`, so that you get `plugins/EffectsPlus/EffectsPlus.dll`.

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
