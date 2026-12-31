"""Writes camera.json, the path of the camera through the recording of the benchmark, as Nuclear Replay reads it, and where its stages start.
It follows what flew by the positions noted while recording. Places are those of make-mission.py, times are of the mission. Run after each recording: python make-camera.py <track.csv>"""
import bisect, csv, json, math, os, sys

EAST, NORTH, DOWN, GROUND = -25000, -5000, 165, 353
BEHIND = 1.05     # seconds that the clock of the replay is behind that of the mission, measured by where an aircraft was in both
here = os.path.dirname(os.path.abspath(__file__))
flown, ids, shots, stages, fired = {}, {}, [], [], {}


def place(p):
    way = math.radians(DOWN)
    return EAST + p[0] * math.cos(way) + p[2] * math.sin(way), GROUND + p[1], NORTH - p[0] * math.sin(way) + p[2] * math.cos(way)


def read(path):
    way = math.radians(DOWN)
    for row in csv.DictReader(open(path, encoding='utf8')):
        if None in row.values() or 'MAP_UNIT' in row['name'] or not row['name'] and not row['type'].startswith('Rocket'): continue
        x, z = float(row['x']) - EAST, float(row['z']) - NORTH
        at = float(row['time']), (x * math.cos(way) - z * math.sin(way), float(row['y']) - GROUND, x * math.sin(way) + z * math.cos(way))
        if not row['name']: fired.setdefault(row['id'], at); continue
        ids[row['name']] = row['id']
        flown.setdefault(row['name'], []).append(at)


def mix(a, b, part): return tuple(p + (q - p) * part for p, q in zip(a, b))
def add(a, b): return tuple(p + q for p, q in zip(a, b))
def soft(part): part = min(1, max(0, part)); return part * part * (3 - 2 * part)


def where(name, time):
    """Goes on at its first or last speed when it is not there."""
    way = flown[name]
    i = min(max(bisect.bisect(way, (time,)), 1), len(way) - 1)
    (a, p), (b, q) = way[i - 1], way[i]
    return mix(p, q, (time - a) / (b - a))


def named(type, after=0, nth=0):
    """The nth of its type that appears from then on."""
    return sorted((way[0][0], name) for name, way in flown.items() if name.rsplit('_', 1)[0] == type and way[0][0] >= after)[nth][1]


def put(start, keys, **more):
    # The lens is part of the test, so not that of the player. Effects Plus draws the motion blur, or without it Nuclear Replay does.
    shots.append({**dict(t=round(start - BEHIND, 3), camera='path', target='none', timing='keys', aim='keys', dof=False, motion_blur=0.3, target_hud='off'), **more, 'keys': keys})


def zoom(views, part):
    """views: one field of view, or from which to which."""
    return views if isinstance(views, (int, float)) else round(views[0] * (views[1] / views[0]) ** part, 2)


def wide(start, end, eye, look, view=60, every=0.5):
    """eye and look: a place, from which to which, or what gives the place for a share of the time."""
    keys, count = [], max(1, round((end - start) / every))
    at = lambda what, part: what(part) if callable(what) else mix(*what, soft(part)) if isinstance(what[0], tuple) else what
    for i in range(count + 1):
        part = i / count
        here_, there = place(at(eye, part)), place(at(look, part))
        x, y, z = (b - a for a, b in zip(here_, there))
        yaw = math.degrees(math.atan2(x, z))
        # Never the long way round.
        if keys: yaw = keys[-1]['yaw'] + (yaw - keys[-1]['yaw'] + 180) % 360 - 180
        keys.append(dict(t=round((end - start) * part, 3), pos=[round(v, 1) for v in here_], yaw=round(yaw, 2), pitch=round(-math.degrees(math.atan2(y, math.hypot(x, z))), 2), fov=zoom(view, part)))
    put(start, keys)


def ride(start, end, name, a, b=None, view=50, calm=0.1):
    """Flies along with it: metres to the right, up and ahead of it, from a to b. calm: 0 for what goes so fast that a camera that lags shakes."""
    put(start, [dict(t=round((end - start) * i / 4, 3), pos=list(mix(a, b or a, soft(i / 4))), fov=zoom(view, i / 4)) for i in range(5)],
        target='unit:' + ids[name], space='target', aim='target', lag=3 * calm, look_smooth=calm)


def track(start, end, name, eye, view=50, every=0.5):
    """Watches it from a place."""
    count = max(1, round((end - start) / every))
    put(start, [dict(t=round((end - start) * i / count, 3), pos=[round(v, 1) for v in place(eye)], fov=zoom(view, i / count)) for i in range(count + 1)],
        target='unit:' + ids[name], aim='target', look_smooth=0.2)


def wreck(start, end, name, a, b, view):
    """As ride, but goes on with what is left of it, where the replay loses its target: that flies on, is slowed and falls."""
    gone, spot = flown[name][-1]
    way = tuple((q - p) / 0.5 for p, q in zip(where(name, gone - 0.5), spot))

    def at(time):
        if time <= gone: return where(name, time)
        since = time - gone
        far = 15 * (1 - math.exp(-since / 15))
        return spot[0] + way[0] * far, max(spot[1] + way[1] * far - 2.2 * since * since, 5), spot[2] + way[2] * far

    def eye(part):
        # Level with the way it went, over a second, so that it does not swing.
        time = start + (end - start) * part
        p, q = where(name, min(time, gone) - 0.5), where(name, min(time, gone) + 0.5)
        x, z = q[0] - p[0], q[2] - p[2]
        x, z = x / math.hypot(x, z), z / math.hypot(x, z)
        right, up, ahead = mix(a, b, soft(part))
        return add(at(time), (right * z + ahead * x, up, ahead * z - right * x))

    wide(start, end, eye, lambda part: at(start + (end - start) * part), view, 0.25)


def stage(name, start, pause): stages.append(dict(name=name, t=round(start - BEHIND, 3), pause=round(pause - BEHIND, 3)))


def shooter(after, before):
    """The aircraft that fires the most rockets then, and when it starts."""
    by = {}
    for time, spot in fired.values():
        if not after < time < before: continue
        gap, name = min((math.dist(spot, where(name, time)), name) for name, way in flown.items() if name.startswith(('COIN', 'CAS1', 'AttackHelo1')) and way[0][0] <= time <= way[-1][0])
        if gap < 500: by.setdefault(name, []).append(time)
    name = max(by, key=lambda name: len(by[name]))
    return name, min(by[name]), len(by[name])


def main():
    read(sys.argv[1])
    shot_down, back, last = 'ballisticMissile1_1', 'ballisticMissile1_2', 'ballisticMissile1_3'

    stage('Terrain shadows alone', 3, 9)
    wide(3, 12, ((-1500, 900, -1500), (900, 520, 600)), ((0, 200, 4000), (1500, 350, 2600)))

    stage('Ballistic missiles launch', 12, 18)
    wide(12, 15.9, (-80, 95, -90), ((60, 90, 0), (90, 190, 0)), 65)
    ride(15.9, 20.5, last, (15, -5, -13), (20, -9, -14), (55, 45), 0.5)
    track(20.5, 27.6, last, (-350, 120, -450), (45, 10))

    stage('Wingtip vortices', 27.6, 32)
    ride(27.6, 35.5, named('Fighter1'), (38, 14, -62), (-26, 9, -54), (55, 40), 0.3)

    stage('High contrails', 35.5, 41)
    ride(35.5, 43.5, named('Multirole1'), (110, 45, 130), (75, 35, -130), (60, 45), 0.3)

    stage('Ballistic trails in the wind', 43.5, 48)
    wide(43.5, 50.2, ((1500, 700, -900), (1300, 680, -1100)), ((200, 1500, 0), (200, 3000, 0)), 65)

    stage('Rockets', 50.2, 63.5)
    low, over = (125, 100, -75), (20, 150, 200)
    wide(50.2, 51.3, low, over, 65)
    # Close to each while its motor burns.
    for type, nth, burns, a, b in ('Rocket1', 3, 1.3, (3, 1, -4.5), (2.5, 1, -6.5)), ('Rocket2', 2, 1.6, (4, 1.5, -7), (3, 1.2, -9)), ('Rocket_MLRS1', 2, 1.8, (6, 0, -10), (5, -1, -14)):
        name = named(type, 49, nth)
        begin = flown[name][0][0] + 0.1
        ride(begin, begin + burns, name, a, b, (50, 38), 0)
        if type != 'Rocket_MLRS1': wide(begin + burns, flown[named(*(('Rocket2', 49, 2) if type == 'Rocket1' else ('Rocket_MLRS1', 49, 2)))][0][0] + 0.1, low, over, 65)
    wide(begin + burns, 65.6, low, ((30, 250, 250), (30, 700, 900)), 65)

    stage('Each missile by itself', 65.6, 78)
    lanes = [named(type, 60) for type in ('Missile_G2G', 'AGM1', 'AGM_scanner1', 'AGM2', 'AGM_heavy', 'SAM_IR1', 'AAM3', 'AAM1', 'AAM2', 'ARH1', 'AAM4', 'ARM1')]
    for i, name in enumerate(lanes):
        begin, end = flown[name][0][0] + 0.3, flown[lanes[i + 1]][0][0] + 0.3 if i < 11 else flown[named('SAM_Radar1', 90)][0][0] + 0.3
        # From the left, as the trails of those before it are there, and would seem to be its own ahead of it.
        ride(begin, end, name, (-5, 1.6, -7.5 + i % 3), (-3, 1.2, -11), (52, 34), 0)

    begin = flown[named('SAM_Radar1', 90)][0][0] + 0.3
    stage('Heavy missiles and boosters', begin, 106)
    heavy = [named(type, 90) for type in ('SAM_Radar1', 'SAM_Radar2', 'AShM3', 'ballisticMissile1', 'ballisticMissile1_tacNuke', 'AShM2', 'AShM1')]
    genie = named('AIR-2_Genie')
    for i, name in enumerate(heavy):
        begin, end = flown[name][0][0] + 0.3, flown[(heavy + [genie])[i + 1]][0][0] + 0.3
        if i < 3: ride(begin, end, name, (-9, -1, -12), (-6, -3, -17), (55, 40), 0)
        else: ride(begin, end, name, (-13, -6, -11), (-16, -9, -13), (58, 45), 0.5)
    track(end, 121.5, genie, (-60, 110, -90), (60, 14))

    stage('Air defence and flares', 121.5, 137)
    fired_at = sorted((way[0][0], name) for name, way in flown.items() if name.startswith('SAM_IR1') and 120 < way[0][0] < 131)
    print('MANPADS fire at', [time for time, _ in fired_at])
    begin = min(max(fired_at[0][0], 122), 128) if fired_at else 129
    wide(121.5, begin, (150, -60, 640), ((-60, -120, 810), (-60, 0, 1300)), (60, 50))
    if begin < 129: ride(begin, 129, fired_at[0][1], (3, 1.2, -5), (2.5, 1, -9), (55, 40), 0)
    name, begin, count = shooter(127, 165)
    print(name, 'fires', count, 'rockets from', begin)
    wreck(129, 136, named('CAS1', 120), (50, 16, 70), (60, 20, -80), (60, 45))
    if begin > 139: wide(136, begin - 1.5, ((110, -20, 600), (90, 0, 560)), ((-120, 60, 1300), (-120, 90, 1500)), (65, 55))
    begin = max(begin - 1.5, 136)

    stage('Rocket pods', begin, begin + 4)
    ride(begin, begin + 7, name, (24, 6, -28), (20, 5, 18), (58, 48), 0.3)
    if begin < 144: ride(begin + 7, 152, named('AttackHelo1'), (26, 8, -36), (-24, 7, -32), (58, 45), 0.4)
    if begin < 152: ride(max(begin + 7, 152), 160, named('CAS1', 135), (38, 13, -60), (-32, 11, -54), (55, 42), 0.3)

    # Nothing new until the next.
    stage('Air bursts and smoke clearing', max(160, begin + 7), 172)
    wide(max(160, begin + 7), 178.5, ((90, 0, 560), (-500, 420, -500)), ((-100, 200, 1800), (0, 420, 1200)), 60)

    stage('Everything at once', 178.5, 196)
    wide(178.5, 190, ((-500, 420, -500), (-300, 440, -650)), ((0, 420, 1200), (100, 450, 1100)), 70)
    ride(190, 192.5, named('AGM_heavy', 185), (6, 2, -9), (4, 1.5, -13), (52, 38))
    wide(192.5, 203, ((-300, 440, -650), (100, 480, -850)), ((100, 450, 1100), (200, 500, 900)), 70)
    name = named('ballisticMissile1', 205)
    up = flown[name][0][0] + 0.1
    ride(203, up, named('Fighter1', 170), (40, 14, -62), (-30, 11, -56), (58, 42), 0.3)
    ride(up, up + 7, name, (24, -2, -24), (20, -9, -14), (60, 45), 0.5)
    wide(up + 7, 230, ((1100, 750, -900), (1400, 700, -900)), ((300, 700, 300), (300, 1200, 300)), (70, 60))

    hit = flown[shot_down][-1][0]
    if hit > 270: sys.exit('Nothing was shot down.')
    stage('Launch after sunset, from afar', 230, 243)
    # With the sun behind it, so that what climbs into its light stands out from the dark side of the sky.
    afar = (9500, 1600, 2500)
    wide(230, hit - 6, afar, ((0, 1500, 0), (0, 3200, 0)), (40, 60))

    stage('Interception in space', hit - 6, hit + 1)
    # They are last noted up to half a second before, and it falls some 900 m in each.
    by = min(flown.items(), key=lambda way: math.dist(way[1][-1][1], flown[shot_down][-1][1]) if way[0].startswith('SAM_Radar2') and abs(way[1][-1][0] - hit) < 1 else 1e9)[0]
    met = min((math.dist(where(shot_down, hit + i / 100), where(by, hit + i / 100)), where(shot_down, hit + i / 100)) for i in range(101))[1]
    print(by, 'meets it', round(math.dist(met, flown[shot_down][-1][1])), 'm further on')
    # From above, or there would be nothing behind them but black.
    ride(hit - 6, hit - 3.5, named('SAM_Radar2', 205), (14, 16, -14), (18, 20, -10), (55, 45), 0.5)
    ride(hit - 3.5, hit - 1, shot_down, (18, 24, 16), (24, 30, 14), (55, 45), 0.5)
    wide(hit - 1, hit + 4, add(met, (3000, 2500, -2500)), met, (60, 50))

    stage('Trails in the last sunlight', hit + 4, hit + 8)
    wide(hit + 4, hit + 14, afar, ((0, 6000, 0), (0, 10000, 0)), (75, 85))

    stage('Falling back to earth', hit + 14, hit + 22)
    ride(hit + 14, hit + 22, back, (20, 8, 15), (26, 14, -12), (55, 40), 0.5)
    lands, ground = flown[last][-1][0], flown[back][-1]
    ride(hit + 22, hit + 27, back, (30, 24, -30), (90, 60, -120), (50, 60), 0.5)
    # As one sees it from the ground.
    track(hit + 27, ground[0] - 1.5, back, (-5000, 900, -5000), (3, 34))
    wide(ground[0] - 1.5, lands + 7, (100, 330, -1000), (add(ground[1], (0, 120, 0)), ground[1]), (60, 45))

    json.dump(dict(seconds=round(lands + 8), stages=stages, target_hud='off', shots=shots), open(os.path.join(here, 'camera.json'), 'w', encoding='utf8'), indent=1)
    print(len(shots), 'shots, hit at', hit, ', back at', lands)


main()
