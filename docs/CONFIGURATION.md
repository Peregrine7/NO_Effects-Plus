# Effects Plus configuration

Change these in the Configuration Manager (F1) or in `BepInEx/config/EffectsPlus.cfg`. They change only how things look, in flight and in replays.
All of them fade behind the game's clouds.

The Configuration Manager shows the switches of whole effects together at the top, and the other settings of each only while it is on.
In the .cfg file every setting is always there, in the section it has below.

## Effects Plus

Enabled (default on) turns the whole mod on or off, with its motion blur in flight and in replays, and leaves the settings below as they are. It works at once,
except that flares, rockets and missiles already fired keep the look they have. With Better Flares, the game's smoke trails stay
drawn in the same step as other smoke until the game restarts.

BetterFlares (default on) is only there with the mod [Better Flares](https://github.com/WaifuLiller/BetterFlares). It turns that whole mod on or off,
with its Angel wings salvos, and leaves its own settings as they are. It is apart from Enabled: turn both off for the game's own flares.
It applies to flares launched after a change.

Each main switch that has settings of its own has a second checkbox beside it, Show settings (default off). Its settings are only in the menu while both are ticked. It does not change how anything looks. The .cfg file has these under Menu, and always has all settings.

In the menu the main switches stand together, under headings by type of effect. Below them each section of settings that shows has its name on a dark grey band.

DarkMenu (default on), shown as Dark Settings Menu, makes the background of the settings menu dark, so that its white text is easy to read. That is for the settings of all mods, as they share that menu. Turn it off for the menu's own grey. It is under Menu too, and applies at once.

Presets for the Whole Mod loads all settings at once. "Author's Pick" is how the maker of the mod plays, and "Defaults" is as the mod comes. Type a name and press Save to keep your own, which also has the sky, haze and clouds.
If what you had is not in any of them, Load keeps it as "Before last load". Enabled, BetterFlares and what the menu shows stay as they are. Yours are text files in `BepInEx/config/EffectsPlus presets/Whole mod`.

## Flares

DetailedFlares (default on) gives flares near the camera a flame that streams back with their airspeed,
and small sparks and light where they leave the aircraft. It works in flight and in replays,
and changes only their look. The ball gets brighter up to 100 m away, to look about as large as the game's.
From 300 m on they keep the game's own look, in the flame's colour and with its glow on the start of the smoke.

FlareSmokeFromFlame (default on) fills the gap between the flame and the game's smoke trail with small puffs of
that same smoke, on most flares.

With the mod [Better Flares](https://github.com/WaifuLiller/BetterFlares) installed as well, flares have its smoke behind the
flame, ball and sparks of DetailedFlares, and FlareSmokeFromFlame does nothing. With DetailedFlares off they are all its own.
The game's smoke trails are then drawn in the same step as other smoke, so that they can cover the smoke of flares behind them.

FlareSmokeLight (default 10, from 0 to 1000) is also only there with Better Flares: how much of its smoke trail each flare lights. That mod's light fades with
distance and has a limit close to the flare, so more of it mainly lights the trail further back, up to 30 m, and less leaves only the smoke by the flare lit.
Above 50 the light goes on past 30 m and the limit rises too, so the whole trail gets brighter: try 100 to 1000. That costs more with many flares in the air.
It multiplies with that mod's own Brightness, and works at once when changed.

## Rockets and missiles

CustomMissileExhausts (default on) gives rockets and missiles flames, sparks and smoke that suit their motors, instead of the game's red fire.
It changes only their look, in flight and in replays. This and the choices below apply to what is fired after a change.

VanillaTrails (default off), shown as Vanilla Smoke Trails, keeps the flames, light and sparks of the library, but leaves smoke as big, thick and white as the game's own, so that it stands out as much.
All smoke trails then also glow at dusk and in shade as in the game, which SmokeShadows otherwise takes away. The glow changes at once.

ExhaustSmokeSpeed (default 100, from 0 to 200), shown as Exhaust Smoke Speed, is how fast motors blow their smoke backwards, in m/s: the puffs at the nozzle and the trail. The air soon stops it. With 0 it stays where the missile left it.
The trail does not do it with VanillaTrails. The trail changes at once, the puffs with what is fired after a change.

ManpadsFlareSmoke (default on), shown as Better Flares Smoke on MANPADS, is only there with the mod [Better Flares](https://github.com/WaifuLiller/BetterFlares). An IRM-S1 fired by the MANPADS emplacement
then leaves the simulated smoke that the flares of that mod do, which aircraft stir as they fly through it. The same missile from aircraft, vehicles and ships keeps the usual trail.
It lasts and is as thick as that mod's Duration and Thickness say, does not take the colour of the library, and goes before VanillaTrails.

SparkMultiplier (default 1), shown as Motor Spark Multiplier, is 1, 2 or 4 times as many sparks from motors. Motors whose look has no sparks still throw none. It does not change the embers of ballistic missiles that come back down.

SparkMinPixels (default 1, 0 to 3), shown as Motor Spark Minimum Pixels, is the thinnest that motor sparks are drawn, in pixels. With 0 they have their real size, so they vanish further away, except for one in ten. Those stay just wide enough to see up to 3 km. With 1 or more they stay visible from afar. It applies at once, and not to those embers.

NozzleGlowTime (default 1.55, 0 to 3), shown as Nozzle Glow Time, is how long nozzles glow after the motor has burnt out, times what suits the missile: 4 s for the Lynchpin, 6 s for the Kingpin, 5 to 9 s for other missiles, and 400 s for ballistic missiles. They cool fast at first and then slower, so a ballistic missile still glows faintly as it comes back down. With 0 they do not glow. It only shows from some 200 m away. It applies at once.

SmokeAfterTime (default 1, 0 to 3), shown as Smoke After Burnout Time, is how long missiles go on leaving smoke after the motor has burnt out, as thick as before until it sputters and stops in the last third, times what suits the missile: 6 s for the Lynchpin, 9 s for the Kingpin, 7 to 13 s for others, and none for ballistic missiles. With 0 the smoke ends with the motor. It does nothing with VanillaTrails, and applies to what is fired after a change.

ExhaustLibrary (default Authentic), shown as Library, is how their motors burn:

- Selected is a mix of the four libraries by what each missile costs: dirty for cheap ones, and clean or showy for expensive ones.
- Authentic is the same mix without the looks that no real missile has. The Piledrivers burn gold with thick pale smoke, as solid fuel does. The AGM-48 and AGM-68 burn gold with a shower of sparks. The MMR-S3, Scythe, NL-98 and ARAD-116 look as in ServiceIssue.
- ServiceIssue is closest to the real motors.
- PriceTag shows what a type of motor costs: cheap ones burn orange and dirty, expensive ones pale and clean.
- ColdWar has amber flames and thick smoke, black on the big missiles.
- SpaceProgram is like launch rockets, with hydrogen, methane, kerosene and large boosters.
- Custom lets you choose for each type of missile.

With Custom, a setting for each type shows below it: one of the four libraries, or Custom again. Then one for each missile of that type shows below that, with the four libraries.
The small rocket, the large rocket and the heavy AGM are types of one missile, so theirs has only the four. The AGM-48 and AGM-68 also have Sparky, the look that Authentic gives them. A missile always gets the look that the library has for its type.
In the .cfg file all of these settings are always there, and count only with Custom above them.

Each type has its own flame, light, sparks and smoke. Sparks differ in number and in colour: white for burning aluminium, gold for iron, deep orange for charcoal.
The smoke has a colour and an amount of its own, and a thin one is harder to see from afar. The flame lights only the start of it: more the brighter the flame is, and the paler and thicker the smoke.
The Kingpin burns as the Lynchpin does in the same library, with a larger flame and more and larger sparks. The MLRS rocket looks the same in all libraries. The Scimitar and jet engines always keep the game's own look, but the rocket stage that throws a cruise missile off a ship is in the libraries. Missiles of other mods keep their own flames, lights and sparks, and only get the smoke trail and the glow after burnout.
Near the camera the flames are drawn by this mod. Further away they turn into the game's own in the library's colours: from about 150 m to 370 m for a small missile, and 630 m to 1500 m for the Piledriver.

MotorFlameBrightness (default 1, from 0.1 to 5) is how bright the flames near the camera are, and works at once when changed.

DetailedRockets (default on) makes rocket pods throw fire and a cloud of smoke out of the back with each rocket.

## Ballistic re-entry

ReentryGlow (default on), shown as Re-entry Glow, makes ballistic missiles heat up as they come back down: from a dull red to white, the faster they are and the thicker the air, with a tail of fire, embers and a long trail. All of it but the fire around the body shows from any distance, also past the 80 km where the game stops drawing.

ReentryMinMach (default 3.2, from 0 to 6), shown as Re-entry Minimum Mach, is how fast a missile has to be to heat up at all. Slower ones have no glow, tail, embers or re-entry trail. They heat up in full from 0.2 above it. Piledrivers come down at up to about Mach 3.9, and pass 3.2 some 34 km up. The Tusko-B stays cold. With 0 all of them heat up. It applies at once.

ReentryTailLength (default 338, from 0 to 1000), shown as Re-entry Tail Length, is how long that tail of fire gets, in metres. There is none in space. It starts as the missile gets hot in the thicker air and soon has this length, the same from any distance. With 0 there is none. It changes at once.

ReentryTrail (default on), shown as Re-entry Trail, is the long trail of smoke that they leave as they come back down. What there is fades after it is turned off. ReentryGlow and these two apply at once.

## Space explosions

SpaceExplosions (default on), shown as Space Explosions, makes explosions high up look as real ones do in space, instead of the game's fire, smoke and mushroom clouds. The damage stays the same. There are three:

- A hit: a short, very bright flash, in the colours of its heat. At night there is also one of a few small, faint looks by chance (a disc, with or without a column, a dome of plasma and embers with a cone of spray behind it, a cone, two cones, a fan to one side, or a crown; most leave a big chunk that trails smoke), and embers that fly on nearly as fast as the missile did, white hot at first and cooling for 11 to 18 seconds.
- A payload that goes off: a flash, and at night a faint bubble. It is some 4.5 km across for an ordinary ballistic missile, and smaller for a smaller payload. It has six looks, by chance: an uneven bubble, a halo with a teal core, a magenta ball and a pale knot that fly apart, a ragged cloud, a pearl with a wake, and a bubble in a bubble.
- A nuclear explosion: a white flash that lights the ground, then a blue ball that swells and fades, over two minutes. It gets as big as the yield says: 30 km across for 250 kt, and 2.4 km for the 20 kt of a ballistic missile.

SpaceExplosionChance (default Fun), shown as Space Explosion Chance by Altitude, says how high they have to be to show, but never below SpaceExplosionAltitude. It applies to what explodes after a change, as the next one.

- Fun: always from SpaceExplosionAltitude up, and in the 2 km below that sometimes.
- Realistic: only from 30 km up. Most hits are just a flash there, without a cloud or embers. 5% show more at 30 km, and evenly more the higher, to 60% from 70 km up. Payloads count among those. Lower down all is as in the game.

SpaceExplosionTypes (default Fun), shown as Space Explosion Types, says what a missile that is shot down shows.

- Fun: mostly the hit. From 25 km up it is now and then the payload: 1% of the time there, 5% at 30 km, and 1% more for each km above that, to 30% from 55 km up. The payload of a nuclear missile does not go off, but some show the nuclear explosion all the same: 0.5% at 70 km, 1% at 75 km and 3% from 80 km up.
- Realistic: the hit, and from 40 km up now and then the payload: 1% of the time there, and evenly more the higher, to 50% from 75 km up. A nuclear missile never shows more than the hit.

With the mod Nuclear Replay, recordings keep which look each explosion got, so a replay shows the same one, whatever these settings and chance would say. Recordings from before this feature choose again each time.

With both, a nuclear weapon that goes off by itself, and is not shot down, shows the nuclear explosion above 60 km. Lower down that looks as in the game.

SpaceExplosionSize (default 1, from 0.25 to 4), shown as Space Explosion Size, is how big they get, times their usual size.

SpaceInterceptBigger (default on), shown as Bigger Space Intercepts, makes an interceptor's hit a quarter as big as the payload of a ballistic missile: about 1.1 km across instead of 160 m, so that at night its disc can be seen from the ground.

SpaceExplosionsByDay (default on), shown as Space Explosions by Day, shows all of the look of hits and payloads by day and at dusk too, with the embers. They are 3.6 times as bright by day, to stand out against the sky. With it off only their flash shows by day.

SpaceExplosionAltitude (default 19390, from 10000 to 60000), shown as Space Explosion Altitude, is from how high above the sea explosions always look this way, in metres. With SpaceExplosionChance on Fun hits do so more and more often in the 2 km below that. On Realistic it is never lower than 30 km.

## Explosion flashes

ExplosionFlashes (default on), shown as Explosion Flashes, gives missiles, bombs, rockets and big shells that go off a short, white hot flash that cools to orange. The more explosive they carry, the wider and longer it is. Ammunition that burns has a weaker one, as have thermobaric weapons and missiles that are shot down, and fuel hardly any. Hills and clouds hide it. Hits of guns and nuclear explosions stay as they are, and explosions that look as in space keep the flash they have there. It applies at once.

ExplosionFlashStrength (default 3.5, from 0 to 10) is how bright they are, 3.6 times as much by day as at night, and ExplosionFlashSize (default 1, from 0.25 to 3) how wide their glow is. ExplosionFlashLight (default 1, from 0 to 5), shown as Explosion Flash Light on Surroundings, is how strongly they light up what is around them, and 0 turns that off. Looks only.

## Wingtip vortices

HollowVortices (default on) draws the trails from wingtips within 300 m of the camera (see HollowVortexRange) as hollow, twisting tubes of vapour that take
their light from the sun or moon and the sky. Further away, or with it off, they are the game's flat ribbons. It changes only their look,
in flight and in replays, and works at once when changed.

HollowVortexShadowQuality is for the tubes of HollowVortices. Terrain gives them the same soft shadows as the smoke, and those of clouds.
Detailed (the default) also has the game's own sharp shadows near the camera, with aircraft and buildings. Off leaves them lit.

## Contrails

Contrails (default on) gives jets, rockets and missiles white trails high up, while their engines burn. A jet with engines on both sides leaves two.
They fade out from 20 km, where the game's air is nearly gone, and stop at 30 km, so ballistic missiles leave none in space.
Propellers and helicopters leave none. This is the simplest trail there is: flat, with the picture of the game's smoke trails, without shadows but the Earth's, and only lit by the sun and sky. After dusk high ones are still in the sun, as with SmokeShadows. It changes only looks, not what missiles and sensors see.

ContrailAltitude (default 6000, from 0 to 15000) is from how many metres above the sea there are any. They are at their thickest 500 m above that.

ContrailDuration (default 40, from 5 to 300) is how many seconds they last. They widen and fade over that time.

The wind bends and widens them: the mission's own wind near the ground, plus more the higher they are, even with no wind or turbulence set. The smoke of rockets and missiles goes with the same wind, and high up it turns into the contrail, so that there is only one trail. Each line fades in and out over its first and last 300 m.

All three apply at once.

## Shadows on terrain

TerrainShadows (default on), shown as Terrain Shadows, turns ShadowDistance on or off. Off, shadows on the terrain are as in the game. It applies at once.

ShadowDistance (default 50000, up to 50000) is how far from the camera, in metres, mountains and hills cast shadows on the terrain. Those of aircraft and buildings reach as far. The game has a
slider for this in its graphics menu, from 500 m to 10 km, but goes back to about 2 km each time the chase or orbit view starts or ends.
With 0 that stays so. Any other value, of at least 1000, holds in every view instead of the slider. The game draws shadows in up to four steps (cascades), each
coarser than the one before. Here the first two end 100 m and 400 m away, as they do in the game at 2 km, so near shadows stay as sharp, and the other two
share the rest. Further shadows cost frame rate, as more has to be drawn for them. The Shadow Quality in the game's menu makes all of them finer.
So that shadows up to about 2 km stay at least as sharp as the game's, the picture they are drawn in gets 2 times as wide above about 10 km, and 4 times above about 40 km, up to 8192 dots. That takes more graphics memory: 128 MB at the most.

## Shadows on smoke

SmokeShadows (default on) lets smoke and trails get darker in the shadow of terrain. The game has only the shadows of clouds on them. It
covers all of the game's lit smoke: trails, impacts, explosions, fires and vapour. At the start of a mission it measures the terrain every
640 m (see TerrainShadowGrid), and from that works out how high its shadow reaches as the sun moves. So it works at any distance, with soft edges. Up to where the
game's own shadows end, about 2 km away unless ShadowDistance is set, those decide near the edge of a terrain shadow, as they are more exact. The shadow is worked out at the corners of each puff, and for
each pixel only where the corners differ. The smoke of shells that burst in the air is only looked at once for each corner. It also
corrects the colour of the white trails: the game makes them glow by a set amount for the time of day, so after sunset and in shade they
were far brighter than all around them. Now they glow no brighter than the sun and sky that get to them, and in their colour.
Above all mountains and clouds, smoke is lit by whether the Earth is in the way of the sun, and not by the maps of terrain and clouds. So trails high enough stay in the sun after dusk
and before dawn, redder the closer to its shadow: with the sun 2 degrees below the horizon from about 10 km up, and at 6 degrees from about 40 km.
SmokeShadowQuality (default Detailed) is for SmokeShadows and FlareSmokeShadows. Terrain gives smoke soft shadows from a coarse map of the
terrain, at any height and distance. Detailed also uses the game's own exact shadows near the camera, wherever that map can't be sure.

TerrainShadowGrid (default Ultra) is the grid of that map, for smoke and wingtip vortices: a point each 320 m with Ultra, 640 m with High, 1280 m with Medium
and 2560 m with Low. Wider is faster and less exact. It matters most further than about 2 km from the camera, and with the Terrain quality. The game's
own shadows near the camera have a grid of a few metres, which this leaves alone.

FlareSmokeShadows (default on) gives the smoke of the mod Better Flares the same shadows of terrain, and those of the volumetric clouds. It uses processor time and not the
graphics card's. Both work at once when changed, so to see what one costs, switch it while looking at the same smoke.

## Sky and sunlight

These settings are experimental. The menu only has them after a click on Show experimental, at the end of the switches (ShowExperimental in the .cfg file, default off). That shows or hides them, and does not turn them on or off.

RealisticSky (default off), shown as Realistic Sky and Sunlight, is the switch for all of it. It takes the color and strength of the sunlight on everything from how much air it passed: warm white by day, gold and then red as the sun gets low,
and whiter and stronger the higher you fly. Heat seekers see the same sun as before.

It also draws the sky from a model of the atmosphere: how air, haze and ozone scatter and absorb sunlight. Haze, ambient light and clouds take their color from it. Sunlit clouds make the light in the shade less blue.
How bright day and dusk are, and nights, stay the game's. How thick the haze is comes from the air of the settings below: clear air has little.

RealMieScattering (default on), shown as Real Mie Scattering, is one of the settings of RealisticSky and does nothing without it. It has droplets scatter light as real ones do, by Mie's own formula. Clouds get silver edges and a bright glow around the sun. Haze and the sky do the same with droplets of the size that MieDirection stands for. Small ones take more blue light, so sunlight and low suns get redder.

PhotoColors (default off), shown as Photo Colors, gives sunlight, sky and haze the green that a camera sees in them, measured from photographed skies: 11 percent more in a blue sky, so it does not lean to purple, and 3 percent in sunlight at noon.

RayleighScattering (default 1, 0 to 5), MieAmount (default 8.5, 0 to 100, shown as Mie Scattering; about 5 is an ordinary clear day, 15 hazy, 50 misty and 100 fog) and OzoneAbsorption (default 1, 0 to 5) are how much air, haze and ozone there is, as multiples of the real Earth's on a clear day.
They change the sunlight and the sky alike, within a moment.

HighAltitudeDust (default 0, 0 to 10) is desert dust some 5 km up: orange, red and brown low in the sky at sunset. HighAltitudeSulfates (default 0, 0 to 10) is fine droplets some 20 km up, as volcanoes leave them:
pink and purple light after sunset. PlantOilHaze (default 0.006, 0 to 10) is the haze over forests such as eucalyptus: bluer hills by day and redder low suns. You see less far with more of it.

MieDirection (default 0.24, 0 to 0.95), shown as Mie Direction (g), is how much of the light that haze scatters goes on ahead: close to 1 keeps it in a small, bright glow around the sun. With RealMieScattering it is the size of the droplets in haze: about 0.55 to 0.7 is fine haze, and 0.85 mist and fog.

TimeOfDayVariation (default 0, 0 to 2), shown as Time of Day Variation, is how much the air changes during the day. The other sliders are then for midday. With 1, haze is 1.65 times as thick at sunrise and 0.37 times at sunset, as measured from photographed skies, and sunlight changes with it.

SkyBrightness (default 1, 0.25 to 3) only turns the picture of the sky and haze up or down, and is not part of the model.

## Environment lighting

EnvironmentLighting (default on), shown as Environment Lighting, is the switch for the setting below. That is on by default, and works with the game's own sky and sunlight too:

FullSunBetweenClouds, shown as Full Sunlight Between Clouds, keeps sunlight as strong as on a clear day in the gaps between clouds and above them. The game dims all of it in cloudy weather, more so with a low sun. It needs the game's volumetric clouds. Below 2.9 degrees it is as in the game.

## Haze

HazeShadows (default on), shown as Shadows in Haze, works with and without RealisticSky. Without, the game's own haze gets darker in the shade, and a little brighter and in the color of sunlight towards the sun. Haze is lit by where it is instead of in one color, so valleys in the shadow of mountains get dark haze. Clouds get the same haze before them.
The fog that lies in valleys from late evening to the morning is lit the same way, if the game's volumetric clouds are on. It works at once.

HazeAmount (default 1, 0.1 to 4) is how thick haze is, times what that air has. It needs RealisticSky, but not HazeShadows. With HazeShadows it gets thinner with height all along the way to what you see. Without, all of it is as thick as the mean between you and the ground.

HazeBlue (default 1, 0 to 1), shown as Haze Blueness, makes haze lean to light blue instead of turning white things far away yellow. It needs RealisticSky. With 0.5 white stays about white by day, with 1 it turns pale blue far away, and 0 is as before this setting.

HazeAlbedo (default 1, 0.5 to 3), shown as Haze Whiteness (Albedo), is how white haze is in daylight. It needs RealisticSky. The mod keeps haze from getting brighter than the sky behind it, which can leave white haze grey. Above 1 haze may get that many times as bright, but never brighter than the light in the air makes it, and hills far away may stand out from the sky. Below 1 it is darker. It fades to 1 as the sun sets.

HazeShadowStrength (default 0.69, 0 to 1) is how dark haze and valley fog get in shadow.

HazeSunColor (default 0.38, 0 to 1), shown as Sunlight Color in Haze, is how much valley fog, and haze without RealisticSky, takes the color of sunlight and gets brighter towards the sun. 0 keeps the game's color where the sun is on it. Shadows stay the same.

ValleyFogAmount (default 1, 0 to 4) is how thick valley fog is, times the game's. 0 is none.

HazeShadowQuality (default Full) is what shades it: Terrain is mountains. TerrainAndClouds is also clouds, with shafts of light before the sky. Full is also aircraft and buildings, with sharper shadows near the camera, and flares, fires and lamps light the haze around them.
At 1080p on an RTX 4060 Laptop, Terrain costs about 0.3 ms a frame and Full about 0.75 ms or more.

HazeGlow (default 1, 0 to 20) is how much lamps light the haze around them. It only works with Full, and is grey in the menu without. 1 is as much as in reality, which is little.

## Clouds

CloudShading (default off), shown as Cloud Shading, is experimental, so the menu only has it after a click on Show experimental. It makes the game's volumetric clouds brighter on top and darker below and inside, where the game lights them about the same all over. It works at once.

CloudShadingMethod (default Both) is Surface for shading by which way the cloud faces, SelfShadows by how much cloud is between a place and the sun and sky, or Both. Both costs the most.

CloudShadingStrength (default 0.15, 0 to 3) is how strong that is. 0 is as in the game.

CloudShadowsOnlyDarken (default on) is for testing, and only shows with "Advanced settings" ticked. Off, self shadows may also make sunlight in clouds brighter than the game's.

## Sky, haze and cloud presets

In the settings menu, type a name and press Save to keep the sliders of Sky and sunlight, Haze and Clouds. Load brings them back at once, and Delete asks once more. Switches and quality stay as they are.

If the look you had is not in any preset, Load keeps it as "Before last load".

Each preset is a text file in `BepInEx/config/EffectsPlus presets`, which you can share. A setting that is missing in it goes to its default.

## Film look

AgX (default off), shown as AgX Instead of ACES, is experimental, so the menu only has it after a click on Show experimental. It changes how bright colors fit on the screen. With the game's ACES bright orange turns yellow, and with AgX it gets paler instead.
Middle brightness stays as it was. Night vision and HDR screens keep ACES. It works at once.

AgXContrast (default 1.02, 1 to 2) is 1 for plain AgX, which is soft and pale, and 1.35 for its look known as Punchy, close to the contrast of ACES.

## Banding

LessBanding (default on), shown as Less Banding, makes for fewer visible steps in dark skies, smoke and other smooth shades. All three apply at once.

HighColorPrecision (default on), shown as High Color Precision, makes the game add up its picture in 16 bits for each colour instead of 11 or 10. That helps most where many faint layers overlap.
It costs graphics memory, the more the higher the resolution and anti-aliasing, and some frame rate.

Dithering (default on) hides the steps of the screen's 8 bits with very fine noise of up to half a step, so that pure black stays black. It hardly costs anything. With it off there is no such noise.

## Motion blur

MotionBlur (default on) is the switch for all of it, in flight and in replays. With it off there is none, whatever FlightMotionBlur and the Lens panel of Nuclear Replay say.
In a replay only the Lens panel counts and in flight only FlightMotionBlur, so the two never add up.

FlightMotionBlur (default 0, from 0 to 1) is motion blur while playing, in the views from outside the aircraft. The ground and other units streak by how they
move on the screen, and what the camera follows stays sharp. 0 is off, and 1 is as strong as 100% in the Lens panel of Nuclear Replay. The cockpit and the HUD
stay sharp. It costs some frame rate, and works at once when changed. In replays the Lens panel decides instead, as below.

CockpitMotionBlur (default on) also blurs the world outside when looking out of the cockpit, in flight and in replays, by the same amounts. The cockpit, the scratches on its canopy and the HUD stay sharp. With it off there is none from the cockpit. It works at once.

## Lens

BetterLens (default on), shown as Better Lens Effects, is for the game's own lens dirt and glare. Mountains and buildings hide the glare of large explosions, which the game shows through them. The sun's glare fades as the sun goes behind a ridge, where it went on and off at once. Everything here applies at once.

LensDirtCockpit (default 0, 0 to 2), shown as Lens Dirt in Cockpit, is how much of the game's lens dirt shows in the cockpit: pale discs all over the screen near bright lights. 1 is as in the game. LensDirtOutside (default 0.5, 0 to 2), shown as Lens Dirt Outside, is the same for the views from outside.

## Canopy glass

CanopyGlass (default on), shown as Scratched Canopy, has the sun, explosions, flares and other bright lights shine on scratches and smudges when you look out of the cockpit. Scratches and smudges only shine near a light, up to about 40 degrees from it. They are not on the instruments, stay sharp with motion blur, and are not there with the canopy open. All four apply at once.

CanopyStrength (default 2.67, 0 to 4) is how bright all of it is. CanopyScratches (default 1.52, 0 to 4), shown as Scratch Amount, is for the thin glints in rings around a light, and specks. CanopySmudges (default 1, 0 to 4), shown as Smudge Amount, is for the soft, uneven glow.

## Nuclear Replay

The replay's motion blur (Lens panel, F3) blurs each unit by how it moves on the screen, so what you follow or padlock stays sharp, with clean edges and clear glass. Wingtip trails and the smoke of missiles and rockets blur by their own movement too. In slow motion the streaks are as long as at full speed. Moving the camera yourself in slow motion therefore blurs more.

## Performance

MeasureCost is a button: tick it to find out what costs frame rate in the view of the moment. For about a minute it turns off one effect, or hides one kind of smoke, at a time,
compares the frames with those just before and after, and puts everything back. Keep the view still, best in a paused replay. The result shows on the screen for a while,
and is in `BepInEx/EffectsPlus-cost.txt`. It also says how much two looks at the same view differ, as less than that means nothing.

SmokeLamps (default 4, from 0 to 4) is how many lights, such as fires, flares and motors, light each bit of smoke at most. It works at once.

MotorSparks (default 1, from 0 to 1) is how many sparks motors throw, as a share of what their look has. SparkMultiplier goes on top. It applies to what is fired after a change. It counts for both kinds: sparks that lag behind the missile, and those that the fire flings out backwards. All are thin. Heat seekers and radar air-to-air missiles throw thin ones.
It also sets how many embers come off ballistic missiles with ReentryGlow, at once.

HollowVortexRange (default 300, from 60) is up to how many metres from the camera wingtip trails are hollow tubes. Further away they are the game's ribbons, which are faster.

The other settings that cost the most are ShadowDistance, SmokeShadowQuality, FlightMotionBlur and FlareSmokeLight above 50.
