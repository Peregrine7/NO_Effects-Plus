"""Writes the mission that scripts/space-test.ps1 uses: the map of the benchmark with nothing on it and a clear sky. Run after make-mission.py."""
import json, os

FOLDER = os.path.expandvars(r'%USERPROFILE%\AppData\LocalLow\Shockfront\NuclearOption\Missions')
FROM, NAME = 'Effects Plus Benchmark', 'Effects Plus Space Test'
m = json.load(open(os.path.join(FOLDER, FROM, FROM + '.json'), encoding='utf8'))
for key in 'aircraft vehicles ships buildings scenery containers missiles pilots airbases unitGroups objectives outcomes'.split(): m[key] = []
# The game does not load a mission without it.
m['objectives'] = [dict(Type='None', UniqueName='Mission Start', Faction='', DisplayName='Mission Start', Hidden=True, Outcomes=[])]
m['missionSettings']['description'] = 'An empty map with a clear sky, to test the explosions in space of Effects Plus.'
m['environment'].update(timeOfDay=12.0, timeFactor=0.0, weatherIntensity=0.0)
os.makedirs(os.path.join(FOLDER, NAME), exist_ok=True)
json.dump(m, open(os.path.join(FOLDER, NAME, NAME + '.json'), 'w', encoding='utf8'), indent=1)
