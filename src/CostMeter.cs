using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

namespace EffectsPlus;

/// <summary>
/// Finds out what costs frame rate in the view of the moment: turns off one effect, or hides one kind of smoke, at a time, and compares the
/// frames with those just before and after. Puts everything back.
/// </summary>
internal sealed class CostMeter : MonoBehaviour
{
    private const float Measures = 1f, Settles = 0.4f, SettlesAfterSetting = 1.6f, Shows = 90f;
    private const int Kinds = 8;

    private sealed class Test
    {
        internal string Name;
        internal Action Off, Back;
        internal float Wait, Frame, Gpu;
    }

    private static readonly Dictionary<string, long> Spent = new();
    private static CostMeter _running;
    private readonly List<float> _frames = new(), _gpu = new();
    private readonly FrameTiming[] _timing = new FrameTiming[1];
    private ConfigFile _config;
    private Test _off;
    private string _text = "";
    private float _frame, _gpuFrame, _hideAt;
    private int _vsync, _rate, _counted;
    private bool _saves, _changed;

    /// <summary>Whether the time that each part of the mod takes on the processor is wanted.</summary>
    internal static bool Counts => _running != null && _running._changed;

    internal static void Add(string part, long ticks) => Spent[part] = (Spent.TryGetValue(part, out long before) ? before : 0L) + ticks;

    internal static void Begin(GameObject on, ConfigFile config)
    {
        if (_running != null && _running._changed) return;
        if (_running != null) Destroy(_running);
        _running = on.AddComponent<CostMeter>();
        _running._config = config;
        _running.StartCoroutine(_running.Guarded());
    }

    // As a coroutine that throws would just stop, with things left hidden.
    private IEnumerator Guarded()
    {
        // Steps within steps too, as Unity would not say that one of those failed.
        var steps = new Stack<IEnumerator>();
        steps.Push(All());
        while (steps.Count > 0)
        {
            bool more;
            try { more = steps.Peek().MoveNext(); }
            catch (Exception ex)
            {
                Restore();
                _text = "Measuring failed, and everything is as it was. See the log.";
                _hideAt = Time.unscaledTime + 15f;
                Plugin.Logger.LogWarning("Measuring failed: " + ex);
                yield break;
            }
            if (!more) steps.Pop();
            else if (steps.Peek().Current is IEnumerator inner) steps.Push(inner);
            else yield return null;
        }
    }

    private IEnumerator All()
    {
        _vsync = QualitySettings.vSyncCount;
        _rate = Application.targetFrameRate;
        _saves = _config.SaveOnConfigSet;
        _changed = true;
        Spent.Clear();
        _counted = 0;
        // Else all frames take as long as the screen does.
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        // Else a crash on the way would leave something off for good.
        _config.SaveOnConfigSet = false;

        List<Test> tests = Settings().ToList();
        List<string> smoke = new();
        tests.AddRange(Smoke(smoke));
        float whole = tests.Sum(test => 2f * Measures + 2f * test.Wait);
        yield return Measure("everything on", SettlesAfterSetting, whole);
        float before = _frame, gpuBefore = _gpuFrame, first = before, noise = 0f;
        var usual = new List<float> { before };
        for (int i = 0; i < tests.Count; i++)
        {
            Test test = tests[i];
            whole = tests.Skip(i).Sum(each => 2f * Measures + 2f * each.Wait);
            _off = test;
            test.Off();
            yield return Measure("without " + test.Name, test.Wait, whole);
            float without = _frame, gpuWithout = _gpuFrame;
            test.Back();
            _off = null;
            yield return Measure("everything on", test.Wait, whole - Measures - test.Wait);
            test.Frame = 0.5f * (before + _frame) - without;
            test.Gpu = 0.5f * (gpuBefore + _gpuFrame) - gpuWithout;
            noise += Mathf.Abs(before - _frame);
            before = _frame;
            gpuBefore = _gpuFrame;
            usual.Add(before);
        }
        noise /= Mathf.Max(tests.Count, 1);
        float all = usual.OrderBy(frame => frame).ElementAt(usual.Count / 2);
        Restore();
        Report(tests, smoke, all, gpuBefore, noise);
    }

    // What changes at once, and is on.
    private static IEnumerable<Test> Settings()
    {
        Test Of(string name, ConfigEntryBase setting, object off)
        {
            object own = setting.BoxedValue;
            return new Test { Name = name, Off = () => setting.BoxedValue = off, Back = () => setting.BoxedValue = own, Wait = SettlesAfterSetting };
        }
        if (!Plugin.Enabled.Value) yield break;
        yield return Of("the whole mod (Enabled)", Plugin.Enabled, false);
        if (Plugin.On(Plugin.TerrainShadows) && Plugin.ShadowDistance.Value > 0) yield return Of($"ShadowDistance {Plugin.ShadowDistance.Value} (0 instead)", Plugin.ShadowDistance, 0);
        if (Plugin.LessBanding.Value) yield return Of("LessBanding", Plugin.LessBanding, false);
        if (Plugin.SmokeShadows.Value) yield return Of("SmokeShadows (the game's shader instead)", Plugin.SmokeShadows, false);
        if (Plugin.SmokeShadows.Value && Plugin.SmokeShadowQuality.Value == SmokeShadowQuality.Detailed) yield return Of("SmokeShadowQuality Detailed (Terrain instead)", Plugin.SmokeShadowQuality, SmokeShadowQuality.Terrain);
        if (Plugin.SmokeShadows.Value && Plugin.SmokeLamps.Value > 0) yield return Of($"SmokeLamps {Plugin.SmokeLamps.Value} (0 instead)", Plugin.SmokeLamps, 0);
        if (Plugin.FlareSmokeShadows.Value && BetterFlaresSmoke.Drawing) yield return Of("FlareSmokeShadows", Plugin.FlareSmokeShadows, false);
        if (Plugin.HollowVortices.Value) yield return Of("HollowVortices", Plugin.HollowVortices, false);
        if (Plugin.Contrails.Value) yield return Of("Contrails", Plugin.Contrails, false);
        if (Plugin.HazeShadows.Value) yield return Of("HazeShadows", Plugin.HazeShadows, false);
        if (Plugin.HazeShadows.Value && Plugin.HazeShadowQuality.Value == HazeShadowQuality.Full) yield return Of("HazeShadowQuality Full (Terrain + Clouds instead)", Plugin.HazeShadowQuality, HazeShadowQuality.TerrainAndClouds);
        if (Plugin.CloudShading.Value) yield return Of("CloudShading", Plugin.CloudShading, false);
        if (Plugin.MotionBlur.Value && (Replay.Running || Plugin.FlightMotionBlur.Value > 0f)) yield return Of("MotionBlur", Plugin.MotionBlur, false);
    }

    // The kinds of smoke, fire and other particles that cover the most of the picture.
    private static IEnumerable<Test> Smoke(List<string> found)
    {
        Camera eye = Camera.main;
        if (eye == null) yield break;
        var kinds = new Dictionary<string, (List<ParticleSystemRenderer> Drawn, int Puffs, float Covers)>();
        var some = new ParticleSystem.Particle[256];
        Vector3 from = eye.transform.position, ahead = eye.transform.forward;
        float high = 2f * Mathf.Tan(0.5f * eye.fieldOfView * Mathf.Deg2Rad);
        foreach (ParticleSystemRenderer drawn in FindObjectsByType<ParticleSystemRenderer>(FindObjectsSortMode.None))
        {
            if (!drawn.enabled || drawn.forceRenderingOff || !drawn.isVisible || !drawn.TryGetComponent(out ParticleSystem system) || system.particleCount == 0) continue;
            Material material = drawn.renderMode == ParticleSystemRenderMode.None ? drawn.trailMaterial : drawn.sharedMaterial;
            if (material == null) continue;
            string name = material.name.Replace(" (Instance)", "").Replace("EffectsPlus ", "");
            ParticleSystem.MainModule main = system.main;
            Transform space = main.simulationSpace == ParticleSystemSimulationSpace.Local ? system.transform : main.simulationSpace == ParticleSystemSimulationSpace.Custom ? main.customSimulationSpace : null;
            int all = system.particleCount, looked = system.GetParticles(some, some.Length);
            float covers = 0f;
            for (int i = 0; i < looked; i++)
            {
                Vector3 at = (space != null ? space.TransformPoint(some[i].position) : some[i].position) - from;
                float away = Vector3.Dot(at, ahead);
                if (away < 0.5f) continue;
                float tall = Mathf.Min(some[i].GetCurrentSize(system) / (away * high), 1f);
                covers += tall * tall / eye.aspect;
            }
            if (!kinds.TryGetValue(name, out var kind)) kind = (new List<ParticleSystemRenderer>(), 0, 0f);
            kind.Drawn.Add(drawn);
            kinds[name] = (kind.Drawn, kind.Puffs + all, kind.Covers + covers * all / Mathf.Max(looked, 1));
        }
        foreach (var kind in kinds.OrderByDescending(each => each.Value.Covers).Take(Kinds))
        {
            List<ParticleSystemRenderer> drawn = kind.Value.Drawn;
            string name = $"{kind.Key} ({kind.Value.Puffs} puffs, {kind.Value.Covers:0.0} screens)";
            found.Add(name);
            yield return new Test
            {
                Name = name, Wait = Settles,
                Off = () => { foreach (ParticleSystemRenderer each in drawn) if (each != null) each.forceRenderingOff = true; },
                Back = () => { foreach (ParticleSystemRenderer each in drawn) if (each != null) each.forceRenderingOff = false; }
            };
        }
    }

    private IEnumerator Measure(string what, float wait, float left)
    {
        _text = $"Effects Plus measures what costs frame rate. Keep the view still, best in a paused replay.\n{what}, about {left:0} s to go";
        for (float until = Time.unscaledTime + wait; Time.unscaledTime < until;) yield return null;
        _frames.Clear();
        _gpu.Clear();
        for (float until = Time.unscaledTime + Measures; Time.unscaledTime < until || _frames.Count < 10;)
        {
            yield return null;
            _frames.Add(Time.unscaledDeltaTime * 1000f);
            _counted++;
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _timing) > 0 && _timing[0].gpuFrameTime > 0) _gpu.Add((float)_timing[0].gpuFrameTime);
        }
        _frame = Middle(_frames);
        _gpuFrame = Middle(_gpu);
    }

    /// <summary>The mean of the middle half, so that a hitch does not count.</summary>
    internal static float Middle(List<float> of)
    {
        if (of.Count == 0) return 0f;
        of.Sort();
        int skip = of.Count / 4;
        return of.Skip(skip).Take(of.Count - 2 * skip).Average();
    }

    private void Report(List<Test> tests, List<string> smoke, float all, float gpu, float noise)
    {
        var text = new StringBuilder();
        text.AppendLine($"Effects Plus: what costs frame rate in this view. Everything on: {all:0.00} ms, {1000f / all:0} fps" + (gpu > 0f ? $", {gpu:0.00} ms of it on the graphics card." : "."));
        text.AppendLine($"Two looks at the same view differ by {noise:0.00} ms, so less than that says nothing.");
        void Lines(IEnumerable<Test> of)
        {
            foreach (Test test in of.OrderByDescending(each => each.Frame))
                text.AppendLine($"  {test.Frame,6:+0.00;-0.00} ms" + (gpu > 0f ? $" (graphics card {test.Gpu:+0.00;-0.00})" : "") + $"  {1000f / Mathf.Max(all - test.Frame, 0.1f),4:0} fps without  {test.Name}" + (Mathf.Abs(test.Frame) <= noise ? "  - too little to tell" : ""));
        }
        text.AppendLine("Settings:");
        Lines(tests.Where(test => !smoke.Contains(test.Name)));
        text.AppendLine("Smoke, fire and other particles, the game's too, by the name of the material. Screens: how many times they would cover the whole picture:");
        Lines(tests.Where(test => smoke.Contains(test.Name)));
        text.AppendLine("On the main processor core, a frame:");
        foreach (KeyValuePair<string, long> part in Spent.OrderByDescending(each => each.Value).Take(6))
            text.AppendLine($"  {part.Value * 1000.0 / System.Diagnostics.Stopwatch.Frequency / Mathf.Max(_counted, 1),6:0.000} ms  {part.Key}");
        string file = Path.Combine(Paths.BepInExRootPath, "EffectsPlus-cost.txt");
        File.WriteAllText(file, text.ToString());
        Plugin.Logger.LogInfo(text.ToString());
        _text = text + "Also in " + file;
        _hideAt = Time.unscaledTime + Shows;
    }

    private void Restore()
    {
        if (!_changed) return;
        _changed = false;
        _off?.Back();
        _off = null;
        _config.SaveOnConfigSet = _saves;
        QualitySettings.vSyncCount = _vsync;
        Application.targetFrameRate = _rate;
    }

    private void OnDestroy() => Restore();

    private void OnGUI()
    {
        if (_hideAt > 0f && Time.unscaledTime > _hideAt)
        {
            Destroy(this);
            return;
        }
        var text = new GUIContent(_text);
        var style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = Mathf.Max(12, Screen.height / 80), wordWrap = false };
        Vector2 size = style.CalcSize(text);
        GUI.Box(new Rect(20f, 20f, size.x + 10f, size.y + 10f), text, style);
        // More than once, so that it is not see-through.
        GUI.Box(new Rect(20f, 20f, size.x + 10f, size.y + 10f), text, style);
    }
}
