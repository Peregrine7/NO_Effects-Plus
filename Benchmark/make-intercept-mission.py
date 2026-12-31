"""Writes the mission "Effects Plus Space Intercepts": a field of launchers fires some 30 ballistic missiles at once at a town of factories, and the game's own air defence there
shoots at them. Nothing in it needs the benchmark plugin, which only fills everybody's launchers again at once. Run after make-mission.py. scripts/intercept-test.ps1 measures the
heights of the ground, and runs it again."""
import json, math, os

HERE = os.path.dirname(os.path.abspath(__file__))
FOLDER = os.path.expandvars(r'%USERPROFILE%\AppData\LocalLow\Shockfront\NuclearOption\Missions')
FROM, NAME = 'Effects Plus Benchmark', 'Effects Plus Space Intercepts'
heights = os.path.join(HERE, 'heights-intercepts.json')
HEIGHTS = json.load(open(heights, encoding='utf8')) if os.path.exists(heights) else {}
OWN, ENEMY = 'Boscali', 'Primeva'
m = {key: [] for key in 'aircraft vehicles ships buildings scenery containers missiles pilots airbases unitGroups objectives outcomes'.split()}


def unit(key, type, x, y, z, yaw, faction, **more):
    name = f'{type}_{len(m[key]) + 1}'
    half, off = math.radians(yaw) / 2, dict(IsOverride=False, Value=0.0)
    m[key].append(dict(type=type, faction=faction, UniqueName=name, globalPosition=dict(x=float(x), y=float(HEIGHTS.get(name, y)), z=float(z)),
                       rotation=dict(x=0.0, y=math.sin(half), z=0.0, w=math.cos(half)), CaptureStrength=off, CaptureDefense=off, **more))
    return name


def truck(type, x, z, y, yaw, faction=OWN):
    return unit('vehicles', type, x, y + 5, z, yaw, faction, holdPosition=True, skill=1.0, waypoints=[])


def plane(type, x, y, z, yaw, loadout, faction=OWN):
    return unit('aircraft', type, x, y, z, yaw, faction, playerControlled=False, playerControlledPriority=0, savedLoadout=dict(Selected=[dict(Key=key) for key in loadout]),
                livery=0, liveryType='Builtin', liveryName='', fuel=1.0, skill=1.0, bravery=1.0, startingSpeed=250.0)


def at(seconds, name, type, faction='', **more):
    m['outcomes'].append(dict(Type=type, UniqueName=name + ' out', **more))
    m['objectives'].append(dict(Type='WaitSeconds', UniqueName=name, Faction=faction, DisplayName=name, Hidden=True, Outcomes=[name + ' out'], seconds=float(seconds)))


def supplies(x, z, y, faction, type='MunitionsContainer1', count=6, near=25):
    """Containers in rows of two beside something that shoots. Whoever is near one loads from it."""
    return [unit('containers', type, x - 8 + 16 * (i % 2), y + 1.5, z - near - 12 * (i // 2), 0, faction) for i in range(count)]


def site(x, z, y, launchers):
    """What a StratoLance needs: fire control, with a radar and the launchers within 300 m of it, and munitions to load again."""
    names = [truck('HLT-FC', x, z + 30, y, 190), truck('HLT-R', x + 40, z + 30, y, 190), truck('HLT-M', x - 40, z + 30, y, 190)]
    for i in range(launchers):
        at_x, at_z = x - 150 + 60 * (i % 6), z - 30 - 60 * (i // 6) if i < 18 else z + 90 + 60 * (i // 6 - 3)
        names += [truck('SAMTrailer1', at_x, at_z, y, 190)] + supplies(at_x, at_z, y, OWN, count=2, near=20)
    return names


# All ballistic missiles come from one field, 55 km from their targets. A fire control gives each of its launchers another target, so most are at one site.
X, Z = 57016, 57672
units = site(58982, 60293, 486, 30) + site(65536, 60293, 125, 6) + site(50463, 59638, 94, 6)
# They only fire as many at a target as it takes to destroy it, so a big salvo needs many targets.
targets = [unit('buildings', ['factory_large', 'enrichmentPlant1'][i % 2], X + 300 * (i % 6), 480, Z + 300 * (i // 6) - 600, 0, OWN) for i in range(24)]
units += [unit('ships', type, 41943 + 900 * i, 0, 58327 + 900 * i, 190, OWN, holdPosition=True, skill=1.0, waypoints=[]) for i, type in enumerate(['Frigate1', 'Destroyer1'])]
for i in range(2): units += supplies(41943 + 900 * i, 58327 + 900 * i, 1, OWN, 'NavalSupplyContainer1', near=90)
SCIMITARS = ['autocannon_27mm_internal', 'AAM2_triple_internal', 'AAM2_triple_internal', '', 'AAM4_single', 'AAM4_double', '']
planes = [plane('Multirole1', 54000 + 900 * i, 11000, 45000, 190, SCIMITARS) for i in range(2)]
# Two power modules, as the laser and the radar do not work without one. Behind the targets and toward the launchers, as the laser only fires forwards. Early, so that they are charged.
LASER = ['', 'Capacitor_20MJ_CJ1', 'Capacitor_20MJ_CJ1', '', '', 'laser_CargoJet1', 'Radar_CJ1']
lasers = [plane('CargoJet1', 56000 + 3000 * i, 10000, 74000, 190, LASER) for i in range(2)]
# Two missiles each: 24 HE and 8 nuclear.
launchers = []
for i in range(16):
    x, z = 47841 - 140 + 40 * (i % 8), 3277 - 80 * (i // 8)
    launchers += [truck('Truck2-TBM-N' if i % 4 == 3 else 'Truck2-TBM', x, z, 392, 10, ENEMY)] + supplies(x, z, 392, ENEMY, count=4)
at(1, 'Defence', 'SpawnUnit', UnitsToSpawn=units + targets)
at(5, 'Lasers', 'SpawnUnit', UnitsToSpawn=lasers)
at(12, 'Launchers', 'SpawnUnit', UnitsToSpawn=launchers)
# They only fire at what their side knows of.
at(15, 'Targets', 'RevealUnit', ENEMY, UnitsToReveal=targets)
at(60, 'Aircraft', 'SpawnUnit', UnitsToSpawn=planes)

m['outcomes'].insert(0, dict(Type='StartObjective', UniqueName='Begin', objectivesToStart=[each['UniqueName'] for each in m['objectives']]))
m['objectives'].insert(0, dict(Type='None', UniqueName='Mission Start', Faction='', DisplayName='Mission Start', Hidden=True, Outcomes=['Begin']))
base = json.load(open(os.path.join(FOLDER, FROM, FROM + '.json'), encoding='utf8'))
base.update(m)
# Launchers of ballistic missiles wait until the fight has gone further than this.
base['missionSettings'].update(description='A field of launchers fires some 30 ballistic missiles at once, and StratoLance sites, two ships, aircraft with Scimitars and two C-75s with lasers try to stop them in space. It plays by itself: spectate it.',
                               nuclearEscalationThreshold=-1.0, strategicEscalationThreshold=-1.0)
base['missionSettings']['cameraStartPosition'] = dict(IsOverride=True, Value=dict(Position=dict(x=47760.0, y=425.0, z=2950.0), Rotation=dict(x=0.0, y=math.sin(math.radians(5)), z=0.0, w=math.cos(math.radians(5)))))
base['environment'].update(timeOfDay=18.9, timeFactor=0.0, weatherIntensity=0.0)
os.makedirs(os.path.join(FOLDER, NAME), exist_ok=True)
json.dump(base, open(os.path.join(FOLDER, NAME, NAME + '.json'), 'w', encoding='utf8'), indent=1)
