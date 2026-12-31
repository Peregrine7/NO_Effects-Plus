using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using HarmonyLib;
using UnityEngine;

namespace EffectsPlus.Benchmark;

/// <summary>
/// Runs the benchmark of Effects Plus without hands, for scripts/benchmark.ps1. Arguments of the game:
/// -epMission NAME -epSeconds N   plays a mission of the user once, so that Nuclear Replay records it, notes where all units are, and quits.
/// -epScout                       with it: notes the names of all units, the heights of the ground and those of the sun.
/// -epSpace FOLDER                with it: only sets off the explosions in space, with pictures, and quits.
/// -epBench FOLDER -epVariant V   with -ncReplay: notes how long each frame of the replay takes, and quits. V: on, off (Effects Plus off), or a setting as Section|Key|Value.
/// -epPause T,T                   with it: pauses there to measure what each effect costs.
/// -epPictures T,T                pictures at these times.
/// </summary>
[BepInPlugin("effectsplus.benchmark", "Effects Plus Benchmark", "0.1.0")]
internal sealed class Bench : BaseUnityPlugin
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly CultureInfo Plain = CultureInfo.InvariantCulture;
    private static ManualLogSource _log;
    private string _folder;
    private List<float> _pictures;

    private static string Argument(string name)
    {
        string[] all = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(all, name);
        return at < 0 ? null : at + 1 < all.Length ? all[at + 1] : "";
    }

    private static List<float> Times(string name) =>
        (Argument(name) ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(each => float.Parse(each, Plain)).OrderBy(each => each).ToList();

    private void Awake()
    {
        _log = Logger;
        string mission = Argument("-epMission");
        _folder = Argument("-epBench");
        if (mission == null && _folder == null) return;
        _folder ??= Path.Combine(Paths.BepInExRootPath, "EffectsPlusBenchmark");
        Directory.CreateDirectory(_folder);
        _pictures = Times("-epPictures");
        // With somebody at the controls nothing is held back.
        if (Argument("-epHands") == null)
        {
            Harmony.CreateAndPatchAll(typeof(LostTargets));
            Harmony.CreateAndPatchAll(typeof(NoKeys));
            Harmony.CreateAndPatchAll(typeof(SteeredAlone));
        }
        DontDestroyOnLoad(gameObject);
        gameObject.hideFlags = HideFlags.HideAndDontSave;
        StartCoroutine(Guarded(mission != null ? Record(mission) : Measure()));
    }

    // Everybody has ammunition again at once, but ballistic missiles only when none is left in the air: else they come one by one and not as a salvo.
    private static IEnumerator Refills()
    {
        while (true)
        {
            yield return new WaitForSeconds(5f);
            bool flying = UnitRegistry.allUnits.OfType<Missile>().Any(each => each != null && !each.disabled && each.GetComponent<BallisticMissileGuidance>() != null);
            foreach (Unit unit in UnitRegistry.allUnits.ToArray())
            {
                if (unit == null || unit.disabled || unit is Aircraft or Missile) continue;
                bool ballistic = unit.definition.jsonKey.StartsWith("Truck2-TBM");
                foreach (WeaponStation station in unit.weaponStations)
                    if (station.Ammo <= 0 && !(ballistic && flying)) station.SetAmmoLevel(1f);
            }
        }
    }

    private static bool Skip() => false;

    internal static void Note(string what) => _log.LogInfo(what);

    // Else a failure would leave the game open for good.
    private static IEnumerator Guarded(IEnumerator run)
    {
        var steps = new Stack<IEnumerator>();
        steps.Push(run);
        while (steps.Count > 0)
        {
            bool more;
            try { more = steps.Peek().MoveNext(); }
            catch (Exception ex)
            {
                _log.LogError("Benchmark failed: " + ex);
                Application.Quit(1);
                yield break;
            }
            if (!more) steps.Pop();
            else if (steps.Peek().Current is IEnumerator inner) steps.Push(inner);
            else yield return steps.Peek().Current;
        }
        _log.LogInfo("Benchmark done.");
        Application.Quit();
    }

    private static string N(double value) => value.ToString("0.###", Plain);

    private void Picture(string name, double time)
    {
        while (_pictures.Count > 0 && _pictures[0] <= time)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(_folder, $"{name}-{_pictures[0].ToString("000", Plain)}.png"));
            _pictures.RemoveAt(0);
        }
    }

    private IEnumerator Record(string name)
    {
        Application.runInBackground = true;
        while (MainMenu.State != MainMenu.LoadingState.Loaded || NetworkManagerNuclearOption.i == null) yield return null;
        yield return new WaitForSecondsRealtime(3f);
        if (!MissionSaveLoad.TryLoad(new MissionKey(name, MissionGroup.User), out Mission mission, out string error)) throw new Exception(error);
        MissionManager.SetMission(mission, false);
        NetworkManagerNuclearOption.i.StartHost(new HostOptions(SocketType.Offline, GameState.SinglePlayer, mission.MapKey));
        while (!MissionManager.IsRunning || NetworkManagerNuclearOption.IsLoadingScene) yield return null;
        _log.LogInfo("Mission runs. Load errors: " + mission.LoadErrors.AnyMessages());
        if (Argument("-epScout") != null) yield return Scout();
        if (Argument("-epSpace") is { } space)
        {
            yield return Space(space);
            yield break;
        }
        Ground(mission);
        foreach (Unit each in Resources.FindObjectsOfTypeAll<Unit>().Where(each => !each.gameObject.scene.IsValid() && (each.name.StartsWith("Truck2-TBM") || each.name == "SAMTrailer1")))
            foreach (MissileLauncher launcher in each.GetComponentsInChildren<MissileLauncher>(true))
                _log.LogInfo($"Watch: {each.name} holds {launcher.ammo} missiles of {N(launcher.info.massPerRound)} kg, loads again in {AccessTools.Field(typeof(MissileLauncher), "reloadTime").GetValue(launcher)} s");
        foreach (Rearmer rearmer in Resources.FindObjectsOfTypeAll<Rearmer>().Where(each => !each.gameObject.scene.IsValid()))
            _log.LogInfo($"Watch: {rearmer.name} loads what is within {N(rearmer.Range)} m, holds {N(rearmer.Capacity)} kg");
        if (Argument("-epNatural") != null) Watch.Begin(this, _folder, Argument("-epHands") == null);
        if (Argument("-epNatural") != null) StartCoroutine(Refills());
        while (Argument("-epHands") != null) yield return null;
        float seconds = float.Parse(Argument("-epSeconds") ?? "30", Plain), start = Time.timeSinceLevelLoad, next = 0f;
        using var track = new StreamWriter(Path.Combine(_folder, "track.csv"));
        track.WriteLine("time,id,type,name,x,y,z,speed,disabled");
        while (Time.timeSinceLevelLoad < seconds)
        {
            // Nobody plays, so nobody can close it.
            if (Time.timeScale == 0f) TimeScaleManager.Scale = 1f;
            if (Argument("-epNatural") == null) Interceptors.Find();
            Picture("record", Time.timeSinceLevelLoad);
            if (Time.timeSinceLevelLoad >= next)
            {
                next = Time.timeSinceLevelLoad + 0.5f;
                foreach (Unit unit in UnitRegistry.allUnits)
                {
                    if (unit == null || unit.definition == null) continue;
                    GlobalPosition at = unit.GlobalPosition();
                    track.WriteLine(string.Join(",", N(Time.timeSinceLevelLoad), unit.persistentID.Id, unit.definition.jsonKey, unit.UniqueName, N(at.x), N(at.y), N(at.z), N(unit.speed), unit.disabled ? 1 : 0));
                }
            }
            yield return null;
        }
        track.Flush();
        _log.LogInfo($"Mission played from {start:0.0} to {Time.timeSinceLevelLoad:0.0} s.");
        NetworkManagerNuclearOption.i.Stop(false);
        yield return new WaitForSecondsRealtime(5f);
    }

    // Has what stands on the ground do so, and notes the heights for make-mission.py. Else it would fall, through the ground if it starts below.
    private void Ground(Mission mission)
    {
        var lines = new List<string>();
        foreach (SavedUnit unit in mission.vehicles.Cast<SavedUnit>().Concat(mission.buildings).Concat(mission.containers.Where(each => !each.type.StartsWith("Naval"))))
        {
            if (unit.HasSpawned) continue;
            GlobalPosition at = unit.globalPosition;
            if (!Physics.Raycast(new GlobalPosition(at.x, 9000f, at.z).ToLocalPosition(), Vector3.down, out RaycastHit hit, 12000f, (int)PhysicsLayers.StaticsMask)) continue;
            at.y = hit.point.GlobalY() + (unit is SavedBuilding ? 0f : 1.5f);
            unit.globalPosition = at;
            lines.Add($"  \"{unit.UniqueName}\": {N(at.y)}");
        }
        File.WriteAllText(Path.Combine(_folder, "heights.json"), "{\n" + string.Join(",\n", lines) + "\n}\n");
    }

    // Explosions in space at three times of day, from the same camera. A nuclear one lasts two minutes, so time goes faster between its pictures.
    private IEnumerator Space(string folder)
    {
        Type blasts = AccessTools.TypeByName("EffectsPlus.SpaceBlasts"), kinds = AccessTools.Inner(blasts, "Kind");
        MethodInfo show = AccessTools.Method(blasts, "Show");
        Missile Of(string name) => Resources.FindObjectsOfTypeAll<Missile>().First(each => each.name == name);
        Missile plain = Of("ballisticMissile1"), nuke = Of("ballisticMissile1_tacNuke");
        yield return new WaitForSecondsRealtime(2f);
        CameraStateManager.i.enabled = false;
        foreach (var canvas in FindObjectsByType<Behaviour>(FindObjectsSortMode.None).Where(each => each.GetType().Name == "Canvas")) canvas.enabled = false;
        Transform eye = Camera.main.transform;
        eye.SetPositionAndRotation(new GlobalPosition(-23939f, 1253f, -3163f).ToLocalPosition(), Quaternion.Euler(-22f, 180f, 0f));
        // Of all explosions, above the sea. Seen from the ground, with the ground in the picture.
        const float High = 50000f;
        Vector3 toward = Quaternion.Euler(-35f, 180f, 0f) * Vector3.forward, spot = eye.position + toward * ((High - eye.position.GlobalY()) / toward.y);
        Camera.main.fieldOfView = 70f;
        void Explode(Missile like, Vector3 at)
        {
            object warhead = AccessTools.Field(typeof(Missile), "warhead").GetValue(like);
            FieldInfo over = AccessTools.Field(warhead.GetType(), "detonated");
            over.SetValue(warhead, false);
            float yield = (float)AccessTools.Field(typeof(Missile), "blastYield").GetValue(like);
            AccessTools.Method(warhead.GetType(), "Detonate").Invoke(warhead, new object[] { null, default(PersistentID), at, Vector3.up, true, yield, false, false });
            over.SetValue(warhead, false);
        }
        var bigger = (ConfigEntry<bool>)AccessTools.Field(AccessTools.TypeByName("EffectsPlus.Plugin"), "SpaceHitBigger").GetValue(null);
        bigger.ConfigFile.SaveOnConfigSet = false;
        if (Argument("-epTime") != null)
        {
            yield return TimeNuke(() => Explode(nuke, spot), () => show.Invoke(null, new object[] { Enum.ToObject(kinds, 2), spot, Vector3.zero, false, 1f }),
                () => { bigger.Value = true; show.Invoke(null, new object[] { Enum.ToObject(kinds, 0), eye.position + eye.forward * 1500f, eye.right * 743f, false, 1f }); bigger.Value = false; });
            yield break;
        }
        if (Argument("-epFilm") != null)
        {
            // At 60 frames a second: with fewer a flash goes in steps.
            NetworkSceneSingleton<LevelInfo>.i.NetworktimeOfDay = 18.9f;
            Time.captureFramerate = 60;
            for (int i = 0; i < 40; i++) yield return null;
            int frame = 0;
            foreach ((int kind, float seconds, bool large) in new[] { (0, 1.5f, false), (0, 2.1f, true), (1, 2.7f, false), (2, 5f, false) })
            {
                for (int i = 0; i < seconds * 60f; i++)
                {
                    // Down and to the right, as fast as a ballistic missile is up there.
                    if (i == 5)
                    {
                        _log.LogInfo($"Space test: film {kind} at {spot.GlobalY():0} m, {(spot - eye.position).magnitude:0} m from the camera at {eye.position.GlobalY():0} m, sun {Mathf.Asin(-NetworkSceneSingleton<LevelInfo>.i.sun.transform.forward.y) * Mathf.Rad2Deg:0.0} degrees, view ends at {Camera.main.farClipPlane:0} m");
                        bigger.Value = large;
                        if (kind == 2) Explode(nuke, spot);
                        else show.Invoke(null, new object[] { Enum.ToObject(kinds, kind), spot, (eye.right * 0.75f - eye.up * 0.5f + eye.forward * 0.4f).normalized * 743f, false, 1f });
                    }
                    ScreenCapture.CaptureScreenshot(Path.Combine(folder, $"film {frame++:0000}.png"));
                    yield return null;
                }
            }
            Time.captureFramerate = 0;
            yield break;
        }
        foreach ((string name, float hour) in new[] { ("1 midday", 12f), ("2 golden hour", 17.4f), ("3 after twilight", 18.9f) })
        {
            NetworkSceneSingleton<LevelInfo>.i.NetworktimeOfDay = hour;
            Time.captureFramerate = 25;
            for (int i = 0; i < 40; i++) yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + " 0 before.png"));
            yield return null;
            foreach ((string what, float[] when) in new[] { ("1 hit", new[] { 0.04f, 0.4f }), ("2 payload", new[] { 0.04f, 0.6f, 1.6f }), ("3 nuclear", new[] { 0.04f, 1.5f, 20f, 70f, 125f }) })
            {
                Vector3 at = spot;
                // The game's own warheads, with their smoke. Only one on a flying ballistic missile counts as a payload.
                if (what == "2 payload") show.Invoke(null, new object[] { Enum.ToObject(kinds, 1), at, eye.right * 743f, false, 1f });
                else if (what == "3 nuclear") Explode(nuke, at);
                else show.Invoke(null, new object[] { Enum.ToObject(kinds, 0), at, eye.right * 743f, false, 1f });
                if (what == "2 payload") Explode(plain, at + eye.right * 6000f);
                float age = 0f;
                foreach (float then in when)
                {
                    while (age < then - 0.001f)
                    {
                        Time.captureFramerate = then - age > 1f ? 5 : 25;
                        yield return null;
                        age += Time.deltaTime;
                    }
                    ScreenCapture.CaptureScreenshot(Path.Combine(folder, $"{name} {what} {then.ToString("000.00", Plain)}.png"));
                    yield return null;
                    age += Time.deltaTime;
                }
                Time.captureFramerate = 25;
                for (int i = 0; i < 50; i++) yield return null;
                List<string> left = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                    .Where(each => each.enabled && Datum.origin.InverseTransformPoint(each.bounds.center).y > 10000f && !(each.TryGetComponent(out ParticleSystem system) && system.particleCount == 0))
                    .Select(each => $"{each.transform.parent?.name}/{each.name}").ToList();
                _log.LogInfo($"Space test: {name}, {what} at {at.GlobalY():0} m: {left.Count} things still drawn up there. {string.Join(", ", left.Take(8))}");
            }
        }
        Time.captureFramerate = 0;
    }

    // What the game lets each weapon shoot at, and with what.
    private static object Get(object of, string field) => of == null ? null : AccessTools.Field(of.GetType(), field)?.GetValue(of);
    private void Arms()
    {
        foreach (WeaponInfo info in Resources.FindObjectsOfTypeAll<WeaponInfo>().Where(each => each.effectiveness.antiMissile > 0f || each.name.Contains("allistic")).OrderBy(each => each.name))
        {
            Missile missile = info.weaponPrefab != null ? info.weaponPrefab.GetComponent<Missile>() : null;
            TargetRequirements needs = info.targetRequirements;
            string motors = missile == null ? "" : string.Join(" ", ((Array)Get(missile, "motors")).Cast<object>().Select(each => $"[{Get(each, "thrust")} N {Get(each, "burnTime")} s, delay {Get(each, "delayTimer")}, vectoring {Get(each, "thrustVectoring")}]"));
            MissileSeeker seeker = missile != null ? missile.GetComponent<MissileSeeker>() : null;
            _log.LogInfo($"Nuke time: ARM {info.name} | {info.weaponName} | antiMissile {info.effectiveness.antiMissile} antiAir {info.effectiveness.antiAir} | altitude {needs.minAltitude}-{needs.maxAltitude}, range {needs.minRange}-{needs.maxRange}, target speed {needs.maxSpeed}, IR {needs.minIR}, radar {needs.minRadar}, sight {needs.lineOfSight}, armour {info.armorTierEffectiveness}, pK {info.pK} | info pierce {info.pierceDamage} blast {info.blastDamage} gun {info.gun} energy {info.energy}"
                + (missile == null ? "" : $" | yield {Get(missile, "blastYield")}, pierce {Get(missile, "pierceDamage")}, impact fuse {Get(missile, "impactFuse")}, proximity {(seeker != null ? Get(seeker, "proximityFuse") : null)}/{Get(Get(missile, "proxyFuse"), "enabled")}, mass {missile.GetComponent<Rigidbody>()?.mass} {motors}"));
        }
        foreach (UnitDefinition unit in Encyclopedia.Lookup.Values.Where(each => each.unitPrefab != null))
        {
            List<string> has = unit.unitPrefab.GetComponentsInChildren<Weapon>(true).Where(each => each.info != null && each.info.effectiveness.antiMissile > 0f).Select(each => each.info.name).Distinct().ToList();
            if (has.Count > 0) _log.LogInfo($"Nuke time: UNIT {unit.unitName} ({unit.GetType().Name}): {string.Join(", ", has)}");
            if (unit.unitPrefab.TryGetComponent(out Missile its) && its.GetComponent<BallisticMissileGuidance>() != null) _log.LogInfo($"Nuke time: TARGET {unit.unitName}: missile {unit.typeIdentity.missile}, armour tier {unit.armorTier}, tolerance {unit.damageTolerance}, value {unit.value}, top speed {its.GetWeaponInfo()?.GetMaxSpeed()}");
        }
        foreach (WeaponMount mount in Encyclopedia.WeaponLookup.Values.Where(each => each.info != null && each.info.effectiveness.antiMissile > 0f)) _log.LogInfo($"Nuke time: MOUNT {mount.mountName}: {mount.info.name}");
    }

    // What each part of a nuclear one in space costs, live: milliseconds a frame, each part twice.
    private IEnumerator TimeNuke(Action explode, Action look, Action hit)
    {
        NetworkSceneSingleton<LevelInfo>.i.NetworktimeOfDay = 18.9f;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        yield return new WaitForSecondsRealtime(3f);
        Arms();
        for (int round = 0; round < 2; round++)
            foreach (string what in new[] { "nothing", "only our look", "all but our look", "all of it", "bigger intercept 1.5 km away" })
            {
                int before = Datum.origin.childCount;
                var frames = new List<(float at, float ms)>();
                yield return null;
                if (what == "only our look") look(); else if (what.StartsWith("bigger")) hit(); else if (what != "nothing") explode();
                List<Transform> made = Enumerable.Range(before, Mathf.Max(0, Datum.origin.childCount - before)).Select(Datum.origin.GetChild).ToList();
                if (what == "all but our look") foreach (Transform its in made.Where(each => each.name == "EffectsPlus space blast")) its.gameObject.SetActive(false);
                float start = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - start < 6f)
                {
                    yield return null;
                    frames.Add((Time.realtimeSinceStartup - start, Time.unscaledDeltaTime * 1000f));
                }
                string Part(float from, float to)
                {
                    List<float> those = frames.Where(each => each.at >= from && each.at < to).Select(each => each.ms).ToList();
                    return those.Count == 0 ? "none" : $"{those.Average():0.0} ({those.Max():0.0})";
                }
                _log.LogInfo($"Nuke time: {what}, mean (worst) ms: 0-0.2 s {Part(0f, 0.2f)}, 0.2-1 s {Part(0.2f, 1f)}, 1-2 s {Part(1f, 2f)}, 2-4 s {Part(2f, 4f)}, 4-6 s {Part(4f, 6f)}");
                foreach (Transform its in made.Where(each => each != null)) Destroy(its.gameObject);
                yield return new WaitForSecondsRealtime(1f);
            }
    }

    private IEnumerator Scout()
    {
        using (var names = new StreamWriter(Path.Combine(_folder, "units.csv")))
        {
            foreach (UnitDefinition unit in Encyclopedia.Lookup.Values)
                names.WriteLine($"{unit.GetType().Name},{unit.jsonKey},{(unit.unitPrefab != null ? unit.unitPrefab.name : "")},{unit.unitName},{(unit.unitPrefab != null && unit.unitPrefab.TryGetComponent(out MissileSeeker seeker) ? seeker.GetType().Name : "")}");
            foreach (WeaponMount mount in Encyclopedia.WeaponLookup.Values) names.WriteLine($"Mount,{mount.jsonKey},{mount.name},{mount.mountName},");
            foreach (AircraftDefinition aircraft in Encyclopedia.i.aircraft)
            {
                WeaponManager weapons = aircraft.unitPrefab.GetComponent<Aircraft>().weaponManager;
                for (int i = 0; i < weapons.hardpointSets.Length; i++)
                    names.WriteLine($"Hardpoint,{aircraft.jsonKey},{i},{weapons.hardpointSets[i].name},{string.Join(" ", weapons.hardpointSets[i].weaponOptions.Where(each => each != null).Select(each => each.jsonKey))}");
            }
        }
        LevelInfo level = NetworkSceneSingleton<LevelInfo>.i;
        float was = level.timeOfDay;
        using (var sun = new StreamWriter(Path.Combine(_folder, "sun.csv")))
        {
            sun.WriteLine($"map,{N(level.mapSize)}");
            for (float hour = 15f; hour < 21f; hour += 0.1f)
            {
                level.NetworktimeOfDay = hour;
                yield return null;
                yield return null;
                Vector3 to = -level.sun.transform.forward;
                sun.WriteLine($"{N(hour)},{N(Mathf.Asin(to.y) * Mathf.Rad2Deg)},{N(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg)},{level.sun.isActiveAndEnabled},{N(level.sun.color.maxColorComponent)}");
            }
        }
        level.NetworktimeOfDay = was;
        float half = 0.5f * level.mapSize;
        using var ground = new StreamWriter(Path.Combine(_folder, "ground.csv"));
        const int Steps = 250;
        for (int z = 0; z <= Steps; z++)
        {
            var row = new string[Steps + 1];
            for (int x = 0; x <= Steps; x++)
            {
                Vector3 from = new GlobalPosition(Mathf.Lerp(-half, half, x / (float)Steps), 9000f, Mathf.Lerp(-half, half, z / (float)Steps)).ToLocalPosition();
                row[x] = Physics.Raycast(from, Vector3.down, out RaycastHit hit, 12000f, (int)PhysicsLayers.StaticsMask) ? N(hit.point.GlobalY()) : "-1";
            }
            ground.WriteLine(string.Join(",", row));
            yield return null;
        }
    }

    private IEnumerator Measure()
    {
        Application.runInBackground = true;
        Assembly mod = Chainloader.PluginInfos.Values.Select(each => each.Instance).First(each => each != null && each.GetType().Namespace == "EffectsPlus").GetType().Assembly;
        Type plugin = mod.GetType("EffectsPlus.Plugin", true), meter = mod.GetType("EffectsPlus.CostMeter", true);
        BaseUnityPlugin effects = Chainloader.PluginInfos.Values.Select(each => each.Instance).First(each => each != null && each.GetType() == plugin);
        Type replays = Chainloader.PluginInfos.Values.Select(each => each.Instance).First(each => each != null && each.GetType().Name == "ReplayPlugin").GetType();
        FieldInfo instance = replays.GetField("Instance", Any), server = replays.GetField("server", Any);
        // Else what is tried here would stay in the settings of the player.
        effects.Config.SaveOnConfigSet = false;
        string variant = Argument("-epVariant") ?? "on";
        string[] setting = variant == "off" ? new[] { null, "Enabled", "false" } : variant.Contains("|") ? variant.Split('|') : null;
        if (setting != null)
        {
            BepInEx.Configuration.ConfigDefinition which = effects.Config.Keys.Single(each => each.Key == setting[1] && (string.IsNullOrEmpty(setting[0]) || each.Section == setting[0]));
            effects.Config[which].SetSerializedValue(setting[2]);
            _log.LogInfo($"{which.Section} {which.Key} = {effects.Config[which].BoxedValue}");
        }
        // ArcadeCam marks what the aircraft on screen aims at.
        if (AccessTools.Method("ArcadeCam.Helpers.ReplayTargets:OnGUI") is { } marks) new Harmony("effectsplus.benchmark.marks").Patch(marks, new HarmonyMethod(typeof(Bench), nameof(Skip)));
        object replay = null;
        while (replay == null)
        {
            replay = instance.GetValue(null) is { } player ? server.GetValue(player) : null;
            yield return null;
        }
        Type type = replay.GetType();
        object Get(string name) => type.GetProperty(name, Any)?.GetValue(replay) ?? type.GetField(name, Any)?.GetValue(replay);
        void Pause(bool on)
        {
            if (type.GetProperty("Paused", Any) is { } property) property.SetValue(replay, on);
            else type.GetField("Paused", Any).SetValue(replay, on);
        }
        // Where on the screen what the camera follows is, to find shots that shake.
        List<(float At, string Target)> followed = _pictures.Count == 0 ? new() : Regex.Matches(File.ReadAllText(Argument("-ncShots")), "\"t\": ([\\d.]+),\\s+\"camera\": \"path\",\\s+\"target\": \"([^\"]+)\"").Cast<Match>()
            .Select(each => (float.Parse(each.Groups[1].Value, Plain), each.Groups[2].Value.Replace("unit:", ""))).ToList();
        using StreamWriter view = followed.Count == 0 ? null : new StreamWriter(Path.Combine(_folder, "view.csv"));
        view?.WriteLine("time,shot,x,y,fov");
        double Now() => Convert.ToDouble(Get("Clock"), Plain) - Convert.ToDouble(Get("StartTime"), Plain);
        while (Convert.ToInt32(Get("ScenesLoaded"), Plain) == 0 || NetworkManagerNuclearOption.IsLoadingScene) yield return null;
        yield return new WaitForSecondsRealtime(1f);
        _log.LogInfo($"Replay runs at {N(Now())} s, {Screen.width} x {Screen.height}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}");
        List<float> pauses = Times("-epPause");
        var timing = new FrameTiming[1];
        string label = string.Concat(variant.Select(each => char.IsLetterOrDigit(each) ? each : '_')) + "-" + (Argument("-epRun") ?? "1");
        using var frames = new StreamWriter(Path.Combine(_folder, $"frames-{label}.csv"));
        frames.WriteLine($"time,ms,cpu,gpu,puffs");
        int puffs = 0;
        float counts = 0f;
        ParticleSystem[] systems = Array.Empty<ParticleSystem>();
        // As it is drawn: earlier in a frame the camera or the target may not have moved yet.
        if (view != null) UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += (_, eye) =>
        {
            if (eye != Camera.main || (bool)Get("Finished") || followed.FindLastIndex(each => each.At <= Now()) is not (>= 0 and var shot)
                || UnitRegistry.allUnits.Find(each => each != null && each.persistentID.ToString() == followed[shot].Target) is not { } seen) return;
            Vector3 on = eye.WorldToViewportPoint(seen.transform.position);
            view.WriteLine($"{Now().ToString("0.0000", Plain)},{shot},{on.x.ToString("0.00000", Plain)},{on.y.ToString("0.00000", Plain)},{N(eye.fieldOfView)}");
        };
        while (!(bool)Get("Finished"))
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            yield return null;
            if (!(bool)Get("Paused"))
            {
                FrameTimingManager.CaptureFrameTimings();
                bool timed = FrameTimingManager.GetLatestTimings(1, timing) > 0;
                frames.WriteLine($"{N(Now())},{N(Time.unscaledDeltaTime * 1000f)},{N(timed ? timing[0].cpuMainThreadFrameTime : 0)},{N(timed ? timing[0].gpuFrameTime : 0)},{puffs}");
            }
            // Only now and then, as finding them all costs time itself.
            if (Time.unscaledTime > counts)
            {
                counts = Time.unscaledTime + 5f;
                systems = FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None);
                puffs = systems.Sum(each => each != null ? each.particleCount : 0);
            }
            Picture(label, Now());
            if (pauses.Count == 0 || Now() < pauses[0]) continue;
            int at = Mathf.RoundToInt(pauses[0]);
            pauses.RemoveAt(0);
            Pause(true);
            yield return new WaitForSecondsRealtime(2f);
            string cost = Path.Combine(Paths.BepInExRootPath, "EffectsPlus-cost.txt");
            DateTime before = File.Exists(cost) ? File.GetLastWriteTimeUtc(cost) : DateTime.MinValue;
            meter.GetMethod("Begin", Any).Invoke(null, new object[] { effects.gameObject, effects.Config });
            PropertyInfo running = meter.GetProperty("Counts", Any);
            do yield return new WaitForSecondsRealtime(0.5f); while ((bool)running.GetValue(null));
            if (File.Exists(cost) && File.GetLastWriteTimeUtc(cost) != before) File.Copy(cost, Path.Combine(_folder, $"paused-{at:000}.txt"), true);
            else _log.LogWarning($"No cost measured at {at} s.");
            if (effects.GetComponent(meter) is { } shown) Destroy(shown);
            effects.Config.SaveOnConfigSet = false;
            Pause(false);
            yield return new WaitForSecondsRealtime(0.5f);
        }
        _log.LogInfo($"Replay ended at {N(Now())} s.");
    }
}

/// <summary>The game's guided artillery rockets log an error in every frame once their target is gone, which costs more than all that is measured.</summary>
[HarmonyPatch(typeof(InertialSeekerShell), "UpdateTargetPosition")]
internal static class LostTargets
{
    private static bool Prefix(Unit ___targetUnit) => ___targetUnit != null;
}

/// <summary>Notes each launch and each end of a missile as the game has them, and takes pictures of the explosions in space from nearby.</summary>
internal static class Watch
{
    private static MonoBehaviour _runs;
    private static string _folder;
    private static int _shots;
    private static bool _busy;

    private static object Get(object of, string field) => AccessTools.Field(of.GetType(), field)?.GetValue(of);
    private static string At(Vector3 place) => $"{place.GlobalY():0} m up";

    internal static void Begin(MonoBehaviour runs, string folder, bool pictures)
    {
        (_runs, _folder, _busy) = (runs, folder, !pictures);
        foreach (Missile each in Resources.FindObjectsOfTypeAll<Missile>().Where(each => each.name.StartsWith("ballisticMissile1") && each.GetComponent<BallisticMissileGuidance>() != null))
        {
            var guides = each.GetComponent<BallisticMissileGuidance>();
            Bench.Note($"Watch: {each.name}: armed from the start {each.IsArmed()}, arms after {Get(guides, "armDelay")} s, airburst at {Get(guides, "airburstHeight")} m");
        }
        var harmony = new Harmony("effectsplus.benchmark.watch");
        harmony.Patch(AccessTools.Method(typeof(Missile), "UserCode_RpcDetonate_897349600"), prefix: new HarmonyMethod(typeof(Watch), nameof(Ends)));
        harmony.Patch(AccessTools.Method(typeof(Spawner), "SpawnMissile", new[] { typeof(MissileDefinition), typeof(Vector3), typeof(Quaternion), typeof(Vector3), typeof(Unit), typeof(Unit) }), prefix: new HarmonyMethod(typeof(Watch), nameof(Starts)));
        harmony.Patch(AccessTools.Method(AccessTools.TypeByName("EffectsPlus.SpaceBlasts"), "Show"), postfix: new HarmonyMethod(typeof(Watch), nameof(Shows)));
    }

    private static void Starts(MissileDefinition __0, Unit __4, Unit __5) =>
        Bench.Note($"Watch: {Time.timeSinceLevelLoad:0.0} s: {__5?.definition?.unitName} fires {__0.unitName} at {__4?.definition?.unitName} {(__4 is Missile ? At(__4.transform.position) + $", {(__4.transform.position - __5.transform.position).magnitude / 1000f:0} km away" : "")}");

    private static void Ends(Missile __instance, bool armed)
    {
        float near = UnitRegistry.allUnits.OfType<Missile>().Where(each => each != null && each != __instance && each.GetComponent<BallisticMissileGuidance>() != null)
            .Select(each => (each.transform.position - __instance.transform.position).magnitude).DefaultIfEmpty(float.MaxValue).Min();
        Bench.Note($"Watch: {Time.timeSinceLevelLoad:0.0} s: {__instance.definition.unitName} ends {At(__instance.transform.position)}, armed {armed}, {(near < 1e6f ? $"{near:0} m from a ballistic missile" : "no ballistic missile left")}");
    }

    private static void Shows(object kind, Vector3 at, Vector3 flew)
    {
        Bench.Note($"Watch: {Time.timeSinceLevelLoad:0.0} s: looks like {kind}, {At(at)}, flew {flew.magnitude:0} m/s");
        if (!_busy) _runs.StartCoroutine(Picture(kind.ToString(), at, flew));
    }

    private static IEnumerator Picture(string kind, Vector3 at, Vector3 flew)
    {
        _busy = true;
        Transform eye = Camera.main.transform;
        CameraStateManager.i.enabled = false;
        float scale = TimeScaleManager.Scale, away = kind == "Hit" ? 1200f : kind == "Payload" ? 9000f : 60000f;
        TimeScaleManager.Scale = 1f;
        Vector3 side = Vector3.Cross(flew.sqrMagnitude > 1f ? flew.normalized : Vector3.forward, Vector3.up).normalized;
        eye.SetPositionAndRotation(at + side * away, Quaternion.LookRotation(-side));
        Camera.main.fieldOfView = 60f;
        _shots++;
        float from = Time.time;
        foreach (float then in new[] { 0.1f, 0.4f, 1f })
        {
            while (Time.time - from < then) yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(_folder, $"intercept {_shots:00} {kind} {then.ToString("0.0", CultureInfo.InvariantCulture)}.png"));
            yield return null;
        }
        TimeScaleManager.Scale = scale;
        CameraStateManager.i.enabled = true;
        _busy = false;
    }
}

/// <summary>Steers missiles that were launched at a ballistic missile, by small rockets as real ones do in space: the game only has them steer by their fins.</summary>
internal sealed class Interceptors : MonoBehaviour
{
    private const float Hardest = 60f;     // m/s2
    private const float Hits = 25f;     // metres

    private static readonly AccessTools.FieldRef<Missile, float> FuseDelay = AccessTools.FieldRefAccess<Missile, float>("impactFuseDelay");

    private Missile _missile, _target;

    internal static void Find()
    {
        foreach (Unit unit in UnitRegistry.allUnits)
            // Else it goes off deep in the ground, where nobody sees it.
            if (unit is Missile falls && falls.GetComponent<BallisticMissileGuidance>() != null) FuseDelay(falls) = 0f;
            else if (unit is Missile missile && !missile.disabled && UnitRegistry.TryGetUnit(missile.targetID, out Unit target)
                && target is Missile ballistic && ballistic.GetComponent<BallisticMissileGuidance>() != null && missile.GetComponent<Interceptors>() == null)
            {
                Interceptors steers = missile.gameObject.AddComponent<Interceptors>();
                steers._missile = missile;
                steers._target = ballistic;
                Bench.Note($"{missile.UniqueName} goes for {ballistic.UniqueName}.");
            }
    }

    private void FixedUpdate()
    {
        if (_missile == null || _missile.disabled || _target == null || _target.disabled) { enabled = false; return; }
        Vector3 apart = _target.rb.position - _missile.rb.position, closes = _target.rb.linearVelocity - _missile.rb.linearVelocity;
        float left = Mathf.Max(-Vector3.Dot(apart, closes) / closes.sqrMagnitude, 0f);
        Vector3 miss = apart + closes * left;
        _missile.SetAimpoint(_target.GlobalPosition() + _target.rb.linearVelocity * Mathf.Min(left, 30f), _target.rb.linearVelocity);
        if (_missile.timeSinceSpawn < 3f) return;
        if (left < 2f * Time.fixedDeltaTime && miss.magnitude < Hits)
        {
            Bench.Note($"Hit at {_missile.GlobalPosition().y:0} m, {miss.magnitude:0.0} m off, {Time.timeSinceLevelLoad:0.0} s.");
            _missile.Arm();
            _target.Arm();
            _missile.Detonate(_missile.rb.linearVelocity, false, false);
            _target.Detonate(_target.rb.linearVelocity, false, false);
            return;
        }
        if (left < 0.05f) return;
        // While its motor burns it is not yet as fast as it will be, so it only steers a little.
        Vector3 steer = Vector3.ProjectOnPlane(3f * miss / (left * left), _missile.rb.linearVelocity.normalized);
        _missile.rb.AddForce(Vector3.ClampMagnitude(steer, Hardest), ForceMode.Acceleration);
    }
}

/// <summary>Else such a missile gives up when its radar is destroyed.</summary>
[HarmonyPatch]
internal static class SteeredAlone
{
    private static IEnumerable<MethodBase> TargetMethods() => new[] { AccessTools.Method(typeof(SARHSeeker), "SlowChecks"), AccessTools.Method(typeof(SARHSeeker), "Seek") };

    private static bool Prefix(SARHSeeker __instance) => __instance.GetComponent<Interceptors>() == null;
}

/// <summary>The game comes to the front as it starts, so what somebody types elsewhere would end up in it, and switch on night vision and the like.</summary>
[HarmonyPatch]
internal static class NoKeys
{
    private static IEnumerable<MethodBase> TargetMethods() => typeof(Input).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(each => each.Name is "GetKey" or "GetKeyDown" or "GetKeyUp" && each.ReturnType == typeof(bool))
        .Append<MethodBase>(AccessTools.Method(typeof(NightVision), "Toggle"));

    private static bool Prefix() => false;
}
