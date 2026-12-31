"""Writes the mission of the benchmark into the user's missions, where the mission editor of the game opens it too.
All times are seconds since the mission started. Run: python make-mission.py [path of a mission JSON to take the factions from]"""
import json, math, os, sys

NAME = 'Effects Plus Benchmark'
FOLDER = os.path.expandvars(r'%USERPROFILE%\AppData\LocalLow\Shockfront\NuclearOption\Missions')
# A valley in the hills, which at dusk lies in the shadow of its western ridge up to about 300 m above the ground. All places below are metres to the right (x) and ahead (z)
# of its upper end, and all directions are from the way down it.
EAST, NORTH, DOWN, GROUND = -25000, -5000, 165, 353
X = Z = 0
INTERCEPT = 212
# Of what stands on the ground, as measured in the game by the benchmark plugin, which also corrects them when it records.
heights = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'heights.json')
HEIGHTS = json.load(open(heights, encoding='utf8')) if os.path.exists(heights) else {}
OWN, ENEMY = 'Boscali', 'Primeva'
KEYS = dict(aircraft='aircraft', vehicle='vehicles', ship='ships', building='buildings', missile='missiles')
m = {key: [] for key in ('aircraft vehicles ships buildings scenery containers missiles pilots airbases unitGroups objectives outcomes').split()}
starts = []


def turn(yaw, pitch=0):
    """Degrees, pitch up."""
    y, p = math.radians(yaw) / 2, -math.radians(pitch) / 2
    return dict(x=math.sin(p) * math.cos(y), y=math.sin(y) * math.cos(p), z=-math.sin(y) * math.sin(p), w=math.cos(y) * math.cos(p))


def unit(kind, type, x, y, z, yaw=0, pitch=0, faction=OWN, **more):
    of = m[KEYS[kind]]
    name = f'{type}_{len(of) + 1}'
    way = math.radians(DOWN)
    x, z = EAST + x * math.cos(way) + z * math.sin(way), NORTH - x * math.sin(way) + z * math.cos(way)
    if kind in ('vehicle', 'building'): y = HEIGHTS.get(name, y)
    off = dict(IsOverride=False, Value=0.0)
    of.append(dict(type=type, faction=faction, UniqueName=name, globalPosition=dict(x=float(x), y=float(y), z=float(z)), rotation=turn(DOWN + yaw, pitch),
                   CaptureStrength=off, CaptureDefense=off, **more))
    return name


def missile(type, x, y, z, yaw=0, pitch=0, speed=100, target='', by='', faction=OWN):
    return unit('missile', type, x, y, z, yaw, pitch, faction, startingSpeed=float(speed), targetUnitName=target, guidingUnit=by)


def plane(type, x, y, z, yaw, speed, loadout, faction=OWN, skill=1.0):
    return unit('aircraft', type, x, y, z, yaw, 0, faction, playerControlled=False, playerControlledPriority=0, savedLoadout=dict(Selected=[dict(Key=key) for key in loadout]),
                livery=0, liveryType='Builtin', liveryName='', fuel=1.0, skill=skill, bravery=1.0, startingSpeed=float(speed))


def truck(type, x, z, yaw=0, faction=OWN, y=GROUND + 5):
    return unit('vehicle', type, x, y, z, yaw, 0, faction, holdPosition=True, skill=1.0, waypoints=[])


def at(seconds, units=(), **environment):
    """Has units appear, or the light change."""
    name = f'At {seconds:g}' + (' light' if environment else '')
    while any(each['UniqueName'] == name for each in m['objectives']): name += '+'
    if environment: outcome = dict(Type='ModifyEnvironment', UniqueName=name + ' out', **{key: dict(IsOverride=True, Value=value) for key, value in environment.items()})
    else: outcome = dict(Type='SpawnUnit', UniqueName=name + ' out', UnitsToSpawn=list(units))
    m['outcomes'].append(outcome)
    m['objectives'].append(dict(Type='WaitSeconds', UniqueName=name, Faction='', DisplayName=name, Hidden=True, Outcomes=[outcome['UniqueName']], seconds=float(seconds)))
    starts.append(name)


# 0: nothing but the land, for the shadows of the terrain.

FIGHTER = ['gun_20mm_internal', 'AAM3_triple_internal_flat', 'AAM2_single', 'AAM1_single']
SMALL = ['gun_20mm_internal_500', 'AAM1_double_internal', 'AAM3_single_internal', 'AAM2_single', 'AAM1_single']
MULTI = ['autocannon_27mm_internal', 'AAM2_triple_internal', 'AAM1_internalx3', 'AAM3_single_internal', '', '', '']
HELO = ['turret_30mmHE_750', 'IRMS1_internalx2', 'RocketPod1_triple', 'RocketPod1_single', 'RocketPod1_single']
CAS = ['gun_ammo_35mm_720', 'gun_57mm_pod', '', '', 'Rocket2_4Podx3', 'Rocket2_4Pod', 'AAM3_double', 'AAM3_double']
COIN = ['12.7mm_internal', '', 'RocketPod1_single', 'RocketPod1_single', 'RocketPod1_single', 'RocketPod1_single']

# 10: ballistic missiles that go up into space and come down in the valley again at the end, but for one that is shot down up there.
home = [truck('Truck2-L', X + 600 + 100 * i, Z - 250 - 50 * i, 180) for i in range(3)]
at(7, home)
tbm = []
for i in range(3):
    tbm.append(missile('ballisticMissile1', X + 80 * i, GROUND + 60, Z, 0, 85, 40, home[i]))
    at(10 + 1.5 * i, [tbm[-1]])

# 25: aircraft. Low ones for the wingtip vortices, high ones for contrails.
at(25, [plane('Fighter1', X + 60 * i, GROUND + 430 + 15 * i, Z - 2500 - 60 * i, 0, 260, FIGHTER) for i in range(2)]
   + [plane('SmallFighter1', X - 80 - 60 * i, GROUND + 430, Z - 2600 - 60 * i, 0, 260, SMALL) for i in range(2)]
   + [plane('Multirole1', X + 400 * i, 8200, Z - 3000 - 300 * i, 0, 260, MULTI) for i in range(2)]
   + [plane('Darkreach', X - 500, 8000, Z - 2500, 0, 230, ['', '', '', ''])])

# 48: unguided and laser rockets, from just above the ground.
for i in range(8): at(48 + 0.25 * i, [missile('Rocket1', X + 12 * i, GROUND + 60, Z, 0, 12, 60)])
for i in range(6): at(52 + 0.4 * i, [missile('Rocket2', X + 15 * i, GROUND + 60, Z, 0, 12, 60)])
far = truck('Truck2-L', X, Z + 8000, 180, ENEMY)
at(56, [far])
for i in range(6): at(56.2 + 0.5 * i, [missile('Rocket_MLRS1', X + 15 * i, GROUND + 40, Z, 0, 42, 40, far)])

# 63: every missile, one by one, side by side.
# On a hill, or it would not see the aircraft below.
radar = truck('HLT-R', X - 1750, Z + 1500)
at(60, [radar])
LANES = ['Missile_G2G', 'AGM1', 'AGM_scanner1', 'AGM2', 'AGM_heavy', 'SAM_IR1', 'AAM3', 'AAM1', 'AAM2', 'ARH1', 'AAM4', 'ARM1']


# These give up at once without a target.
SEEKERS = ['AAM2', 'ARH1', 'AAM4', 'SAM_Radar1', 'SAM_Radar2']


def heading(i, yaw=0):
    """Each lane a little more to the right than the one before, so that none flies through older smoke."""
    return yaw + 3 * (i - 5.5)


def baits(seconds, x, big_x, yaw=0):
    """Unarmed aircraft for the radar missiles, by the missile that each is for, and straight ahead of it."""
    ahead = [x + 45 * i + 10000 * math.tan(math.radians(heading(i, yaw))) for i in (LANES.index(type) for type in SEEKERS[:3])] + [big_x - 300, big_x + 700]
    names = [plane('trainer', place, GROUND + 2500, Z + 10000, 180, 180, [''] * 5, ENEMY) for place in ahead]
    at(seconds, names)
    return dict(zip(SEEKERS, names))


def lanes(start, x, y, z, bait, every=2.4, yaw=0):
    for i, type in enumerate(LANES): at(start + every * i, [missile(type, x + 45 * i, y, z, heading(i, yaw), 4 + 3 * (i % 3), 150, target=bait.get(type, ''))])


bait = baits(76, X, X)
lanes(63, X, GROUND + 280, Z, bait)


# 93: the big ones, up from the ground.
# The boosters that ships launch with stay on whenever the launcher is not an aircraft, so a truck does as well.
def big(start, x, z, by, bait, every=3):
    for i, (type, pitch) in enumerate([('SAM_Radar1', 45), ('SAM_Radar2', 55), ('AShM3', 40), ('ballisticMissile1', 80), ('ballisticMissile1_tacNuke', 80), ('AShM2', 80), ('AShM1', 80)]):
        at(start + every * i, [missile(type, x + 60 * i, GROUND + 60, z, 4 * i, pitch, 40, target=bait.get(type, ''), by=by if type.startswith(('SAM', 'AShM1', 'AShM2')) else '')])


big(93, X, Z, radar, baits(90, X, X))
# Not in the finale, as it goes off like the nuclear weapon that it is.
at(114, [missile('AIR-2_Genie', X, GROUND + 60, Z, 0, 35, 200)])

# 119: air defence against aircraft: MANPADS with the smoke of flares, flares, and air bursts of all guns.
def defence(x, z):
    return [unit('building', 'Emplacement1_MANPADS', x + 80 * i, GROUND, z + 40 * (i % 2), 0, 0, OWN) for i in range(4)] \
        + [truck(type, x - 120 - 45 * i, z - 60 * (i % 2)) for i, type in enumerate(['SPAAG2', 'SPAAG1', 'SPAAG2', 'Truck2-CRAM', 'CRAMTrailer1', 'Linebreaker_SAM'])]


guns = defence(X, Z + 800)
at(119, guns)
at(124, [plane('COIN', X - 150 + 150 * i, GROUND + 330 + 40 * i, Z + 6500 + 200 * i, 180, 130, COIN, ENEMY, 0.6) for i in range(3)])
# Within reach of the MANPADS, which the others never come.
near = [plane('CAS1', X - 200 + 200 * i, GROUND + 330, Z + 3800 + 300 * i, 180, 180, CAS, ENEMY, 0.6) for i in range(3)]
at(120, near)
# They seldom fire on their own.
for i in range(4): at(122.5 + 0.8 * i, [missile('SAM_IR1', X + 80 * i, HEIGHTS.get(guns[i], GROUND) + 3, Z + 800 + 40 * (i % 2), 0, 14, 40, target=near[i % 3], by=guns[i])])
for i in range(6): at(129 + i, [missile('AGM_heavy', X - 200 + 60 * i, GROUND + 380, Z + 5000, 180, -4, 200, faction=ENEMY)])

# 137: rocket pods fired by aircraft, for the blast behind the pod.
at(133, [truck(type, X + 150 * i, Z + 5200 + 90 * (i % 3), 180, ENEMY) for i, type in enumerate(['MBT', 'Truck2-L', 'AFV8_APC', 'MBT', 'Truck2-L', 'Linebreaker_APC'])])
at(137, [plane('AttackHelo1', X + 100 * i, GROUND + 130, Z + 2300, 0, 50, HELO) for i in range(3)] + [plane('CAS1', X + 500, GROUND + 480, Z - 500, 0, 190, CAS)])

# 178: everything at once.
F = 178
for wing in range(2):
    side, facing, z = (OWN, 0, Z - 5000) if wing == 0 else (ENEMY, 180, Z + 9000)
    at(F - 4, [plane('Fighter1', X + 150 * i, GROUND + 900 + 60 * i, z, facing, 270, FIGHTER, side) for i in range(3)]
       + [plane('SmallFighter1', X - 300 - 150 * i, GROUND + 1100, z, facing, 270, SMALL, side) for i in range(3)]
       + [plane('Multirole1', X + 700 + 300 * i, 7500, z, facing, 260, MULTI, side) for i in range(2)]
       + [plane('CAS1', X - 800 - 200 * i, GROUND + 700, z, facing, 190, CAS, side) for i in range(2)])
# The first is destroyed by then.
radar = truck('HLT-R', X - 1750, Z + 1600)
at(F - 4, [radar])
for salvo in range(3):
    bait = baits(F + 12 * salvo, X - 500 + 150 * salvo, X + 400, 2 * salvo)
    lanes(F + 12 * salvo, X - 500 + 150 * salvo, GROUND + 280 + 50 * salvo, Z, bait, 0.7, 2 * salvo)
    big(F + 1 + 12 * salvo, X + 400, Z - 200 * salvo, radar, bait, 2.2)
    for i in range(8): at(F + 3 + 12 * salvo + 0.2 * i, [missile('Rocket1', X - 100 + 12 * i, GROUND + 60, Z, 0, 14, 60)])
    for i in range(6): at(F + 6 + 12 * salvo + 0.4 * i, [missile('Rocket_MLRS1', X + 200 + 15 * i, GROUND + 40, Z, 0, 42, 40, far)])
at(F + 2, [truck(type, X + 200 + 60 * i, Z - 700, 0) for i, type in enumerate(['Truck2-MLRS', 'Truck2-MLRS', 'HLT-MART'])])

# The benchmark plugin steers it, as there is no air for its fins.
at(INTERCEPT, [missile('SAM_Radar2', X - 300, GROUND + 60, Z, 0, 85, 40, target=tbm[0], by=radar)])

# The sun goes down, more quickly than before. What is high up stays lit.
for i in range(25): at(F + 40 + 0.5 * i, timeOfDay=round(17.6 + 0.0217 * i, 3))
at(F + 28, weather=0.0, changeDelay=15.0)
# These come out of the shadow of the Earth as they climb.
for i in range(4): at(F + 53 + 1.5 * i, [missile('ballisticMissile1', X + 80 * i, GROUND + 60, Z, 0, 85, 40)])

m['objectives'].insert(0, dict(Type='None', UniqueName='Mission Start', Faction='', DisplayName='Mission Start', Hidden=True, Outcomes=['Begin']))
m['outcomes'].insert(0, dict(Type='StartObjective', UniqueName='Begin', objectivesToStart=starts))

base = json.load(open(sys.argv[1] if len(sys.argv) > 1 else os.path.join(FOLDER, NAME, NAME + '.json'), encoding='utf8'))
base.update(m)
base['missionSettings']['description'] = 'Shows every effect of Effects Plus by itself, and then all at once. It plays by itself: spectate it, or let scripts/benchmark.ps1 run it.'
base['missionSettings']['cameraStartPosition'] = dict(IsOverride=True, Value=dict(Position=dict(x=EAST + 900.0, y=GROUND + 500.0, z=NORTH + 300.0), Rotation=turn(DOWN + 40)))
base['missionSettings']['allowEventContent'] = True
# 1 stands for ten times as fast as real, so the light of 17:30 is reached in the middle of all at once.
base['environment'].update(timeOfDay=16.96, timeFactor=1.0, weatherIntensity=0.2, cloudAltitude=2600.0)
folder = os.path.join(FOLDER, NAME)
os.makedirs(folder, exist_ok=True)
json.dump(base, open(os.path.join(folder, NAME + '.json'), 'w', encoding='utf8'), indent=1)
print({key: len(value) for key, value in m.items() if value})
