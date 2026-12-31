using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace EffectsPlus;

/// <summary>
/// Motion blur for Nuclear Replay in place of the game's, which takes everything for still ground, and smears what is in front
/// into what is behind it. Here each unit is blurred by how it moves on the screen itself: one that the camera flies along
/// with, or keeps in view, stays sharp. The viewer's Lens panel still says how much there is of it. Outside replays the game has none,
/// and the setting FlightMotionBlur says how much there is of this one.
/// </summary>
internal static class ReplayBlur
{
    private const float Refresh = 1f;       // parts come off, and missiles leave
    private const float Range = 6000f;      // further away it is a few pixels
    private const float FrameTime = 1f / 60f;       // strength 1 is the motion of this long, whatever the frame rate
    private const float Boost = 2f;     // for the viewer's 100%
    private const float CutTurn = 25f, CutWay = 150f;       // a frame with more is another shot, not motion

    private sealed class Mover
    {
        internal readonly List<(Renderer, int, bool)> Meshes = new();
        internal Vector3 Place;
        internal Quaternion Turn;
        internal int Frame;
        internal float RefreshAt;
    }

    // Units, and the parts that have come off them, which fly their own way.
    private static readonly Dictionary<Component, Mover> Movers = new();
    private static readonly List<Component> Gone = new();
    private static readonly List<UnitPart> Loose = new();
    private static readonly List<BlurMover> Moving = new();
    private static readonly List<(Mesh, Matrix4x4)> Trails = new();
    /// <summary>Flames of this mod, which move with what they burn on. Else they would be blurred as what is behind them, and by the smoke around them.</summary>
    internal static readonly List<(Missile On, Renderer Drawn)> Fires = new();
    private static readonly List<(Matrix4x4, Matrix4x4)> Burning = new();
    private static readonly Dictionary<Missile, Matrix4x4> Flown = new();
    private static readonly List<Renderer> Scratch = new();
    private static readonly HashSet<Renderer> Seen = new();
    private static FieldInfo _blur;
    private static Material _material;
    private static Pass _pass;
    private static Camera _eye;
    private static int _appliedAt = -1, _seenAt = -1;
    private static float _amount, _listAt;
    private static bool _failed;
    private static readonly FieldInfo ClearDepth = AccessTools.Field(typeof(UniversalAdditionalCameraData), "m_ClearDepth");
    private static UniversalAdditionalCameraData _kept;     // the camera whose depth is kept, which the game clears

    private static Vector3 _place, _origin;
    private static Quaternion _turn;

    internal static void Initialize() => RenderPipelineManager.beginCameraRendering += CameraStarts;

    internal static void InitializeReplay(Harmony harmony)
    {
        Type lens = AccessTools.TypeByName("NuclearReplay.Playback.LensRig");
        MethodInfo apply = lens == null ? null : AccessTools.Method(lens, "Apply");
        _blur = lens == null ? null : AccessTools.Field(lens, "blur");
        if (_blur?.FieldType != typeof(MotionBlur) || apply == null || apply.GetParameters().Length == 0 || apply.GetParameters()[0].ParameterType != typeof(Camera))
        {
            Plugin.Logger.LogWarning("Replay view: this version of Nuclear Replay keeps its own motion blur.");
            return;
        }
        harmony.Patch(apply, postfix: new HarmonyMethod(typeof(ReplayBlur), nameof(Applied)));
    }

    // Every frame while the viewer has any lens effect on. It sets its own blur anew each time.
    private static void Applied(object __instance, object[] __args)
    {
        if (!Plugin.Enabled.Value || !Replay.Running || _failed && Plugin.MotionBlur.Value) return;
        try
        {
            if (_blur.GetValue(__instance) is not MotionBlur blur || !blur.active) return;
            if (!Plugin.MotionBlur.Value)
            {
                blur.active = false;
                return;
            }
            if (_material == null) Load();
            _eye = (Camera)__args[0];
            _amount = blur.intensity.value * Boost;
            _appliedAt = Time.frameCount;
            blur.active = false;
        }
        catch (Exception ex) { Fail(ex); }
    }

    /// <summary>Every frame: outside replays.</summary>
    internal static void Fly()
    {
        CameraStateManager cameras = SceneSingleton<CameraStateManager>.i;
        bool on = !_failed && Plugin.On(Plugin.MotionBlur) && Plugin.FlightMotionBlur.Value > 0f && !Replay.Running && !Replay.Unknown && cameras != null && cameras.mainCamera != null
            && CameraStateManager.cameraMode is (CameraMode.orbit or CameraMode.chase or CameraMode.tv or CameraMode.free or CameraMode.relative or CameraMode.cockpit);
        if (!on)
        {
            Keep(null);
            return;
        }
        try
        {
            if (_material == null) Load();
            UniversalAdditionalCameraData effects = null;
            // From the cockpit the camera for the world has its own depth.
            if (!Cockpit && cameras.mainCamera.TryGetComponent(out UniversalAdditionalCameraData main))
                foreach (Camera camera in main.cameraStack)
                    if (camera != null && camera.isActiveAndEnabled && camera.TryGetComponent(out UniversalAdditionalCameraData data) && data.renderPostProcessing) effects = data;
            Keep(effects);
            _eye = cameras.mainCamera;
            _amount = Plugin.FlightMotionBlur.Value * Boost;
            _appliedAt = Time.frameCount;
        }
        catch (Exception ex) { Fail(ex); }
    }

    // The camera for the effects draws nothing itself, but clears how far away everything is before they run. Nuclear Replay stops that too.
    private static void Keep(UniversalAdditionalCameraData effects)
    {
        if (_kept != effects && _kept != null) ClearDepth.SetValue(_kept, true);
        if (_kept != effects) _kept = null;
        if (effects == null || !effects.clearDepth) return;
        if (ClearDepth == null) throw new MissingFieldException("UniversalAdditionalCameraData", "m_ClearDepth");
        ClearDepth.SetValue(effects, false);
        _kept = effects;
    }

    private static void Load()
    {
        _material = ModShaders.Material("ReplayMotionBlur");
        _pass = new Pass();
        Plugin.Logger.LogInfo("Motion blur by how each unit moves is on.");
    }

    // The cockpit has a camera of its own, which draws after the one for the world.
    private static bool Cockpit
    {
        get
        {
            CameraStateManager cameras = CameraStateManager.i;
            return cameras != null && cameras.cockpitCamRender != null && cameras.cockpitCamRender.enabled;
        }
    }

    // The camera that draws the game's effects, on top of the one that draws the world. From the cockpit that one itself, so that the cockpit goes over the blur and stays sharp.
    private static void CameraStarts(ScriptableRenderContext context, Camera camera)
    {
        if (_failed || _appliedAt != Time.frameCount || _seenAt == Time.frameCount || _eye == null || !camera.transform.IsChildOf(_eye.transform)) return;
        try
        {
            if (!camera.TryGetComponent(out UniversalAdditionalCameraData data) || !(Cockpit ? camera == _eye : data.renderPostProcessing)) return;
            if (Cockpit && !Plugin.CockpitMotionBlur.Value) return;
            // Before the marks on the canopy.
            _pass.renderPassEvent = Cockpit ? RenderPassEvent.AfterRenderingTransparents : RenderPassEvent.BeforeRenderingPostProcessing;
            if (Look()) data.scriptableRenderer.EnqueuePass(_pass);
        }
        catch (Exception ex) { Fail(ex); }
    }

    // Where everything is, and with that how it has moved since the last frame. False if there is no last frame to compare with.
    private static bool Look()
    {
        Vector3 place = _eye.transform.position, origin = Datum.originPosition;
        Quaternion turn = _eye.transform.rotation, back = Quaternion.Inverse(turn);
        // The game moves the whole world now and then to stay near its origin.
        Vector3 shift = origin - _origin, placeBefore = _place + shift;
        Quaternion backBefore = Quaternion.Inverse(_turn);
        int frame = Time.frameCount;
        bool follows = _seenAt == frame - 1 && !Replay.Jumping && Quaternion.Angle(turn, _turn) < CutTurn && (place - placeBefore).magnitude < CutWay;

        List(place);
        Unit inside = Cockpit ? CameraStateManager.i.followingUnit : null;
        Moving.Clear();
        Flown.Clear();
        foreach (KeyValuePair<Component, Mover> pair in Movers)
        {
            if (pair.Key == null) continue;
            Mover mover = pair.Value;
            Transform unit = pair.Key.transform;
            Vector3 at = unit.position, was = mover.Place + shift;
            Quaternion facing = unit.rotation, faced = mover.Turn;
            bool known = mover.Frame == frame - 1;
            mover.Place = at;
            mover.Turn = facing;
            mover.Frame = frame;
            // What stands still moves as the ground does. What has just been put somewhere has not flown there.
            if (!follows || !known || (at - was).sqrMagnitude < 1e-6f && Quaternion.Angle(facing, faced) < 0.01f || (at - was).magnitude > CutWay) continue;
            Matrix4x4 delta = MotionBlurPasses.EyeDelta(back * (at - place), back * facing, backBefore * (was - placeBefore), backBefore * faced);
            Moving.Add(new BlurMover { Meshes = mover.Meshes, Delta = delta, LooksOut = inside != null && pair.Key == inside });
            if (pair.Key is Missile missile) Flown[missile] = delta;
        }
        Burning.Clear();
        Fires.RemoveAll(fire => fire.On == null || fire.Drawn == null);
        foreach ((Missile on, Renderer drawn) in Fires)
            if (drawn.enabled && Flown.TryGetValue(on, out Matrix4x4 delta)) Burning.Add((drawn.transform.localToWorldMatrix, delta));
        Trails.Clear();
        if (follows)
        {
            Trails.AddRange(WingtipVortex.Drawn);
            TrailMotion.Collect(place, Trails);
            // A clip is made slower or faster than it plays.
            float step = Mathf.Max(Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Time.unscaledDeltaTime, 1e-4f);
            _pass.World = Matrix4x4.TRS(backBefore * (place - placeBefore), backBefore * turn, Vector3.one);
            // Slow motion looks as it does at full speed. The viewer keeps the replay's speed here, 0 when paused.
            float slowed = Time.timeScale > 0f ? Mathf.Clamp(Time.timeScale, 0.1f, 1f) : 1f;
            _pass.Amount = _amount * Mathf.Clamp(FrameTime / step, 0.1f, 4f) / slowed;
        }
        _place = place;
        _turn = turn;
        _origin = origin;
        _seenAt = frame;
        return follows;
    }

    private static void List(Vector3 place)
    {
        float now = Time.unscaledTime;
        if (now >= _listAt)
        {
            _listAt = now + 0.5f;
            foreach (Unit unit in UnitRegistry.allUnits)
                if (unit is Aircraft or Missile or Ship or GroundVehicle or PilotDismounted && !Movers.ContainsKey(unit) && Near(unit, place)) Movers.Add(unit, new Mover());
            // From those known, as a wreck may no longer be among the game's units.
            Loose.Clear();
            foreach (KeyValuePair<Component, Mover> pair in Movers)
            {
                if (pair.Key == null || pair.Key is not Unit unit || unit.partLookup == null) continue;
                foreach (UnitPart part in unit.partLookup)
                {
                    if (part == null || !part.IsDetached() || Movers.ContainsKey(part) || !Near(part, place)) continue;
                    Loose.Add(part);
                    // It no longer moves with the rest.
                    pair.Value.RefreshAt = 0f;
                }
            }
            foreach (UnitPart part in Loose) Movers[part] = new Mover();
            Gone.Clear();
            foreach (Component mover in Movers.Keys)
                if (mover == null || !Near(mover, place)) Gone.Add(mover);
            foreach (Component mover in Gone) Movers.Remove(mover);
        }
        // One a frame, as it takes a while for a whole aircraft.
        Component next = null;
        foreach (KeyValuePair<Component, Mover> pair in Movers)
            if (pair.Key != null && pair.Value.RefreshAt <= now && (next == null || pair.Value.RefreshAt < Movers[next].RefreshAt)) next = pair.Key;
        if (next == null) return;
        Movers[next].RefreshAt = now + Refresh;
        Collect(next, Movers[next].Meshes);
    }

    private static bool Near(Component mover, Vector3 place) => mover != null && (mover.transform.position - place).sqrMagnitude < Range * Range;

    private static void Collect(Component mover, List<(Renderer, int, bool)> meshes)
    {
        meshes.Clear();
        Seen.Clear();
        Add(mover, meshes);
        // Parts with physics of their own are not under the aircraft.
        if (mover is not Unit unit || unit.partLookup == null) return;
        foreach (UnitPart part in unit.partLookup)
            if (part != null && !part.IsDetached()) Add(part, meshes);
    }

    private static void Add(Component root, List<(Renderer, int, bool)> meshes)
    {
        root.GetComponentsInChildren(false, Scratch);
        foreach (Renderer renderer in Scratch)
        {
            if (renderer is not (MeshRenderer or SkinnedMeshRenderer) || renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly || !Seen.Add(renderer)) continue;
            Material[] materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] == null) continue;
                // The game's windows are all called that. Other see-through things, such as the discs of turning propellers and
                // exhaust, blur with what is behind them.
                bool glass = materials[i].name.IndexOf("glass", StringComparison.OrdinalIgnoreCase) >= 0;
                if (glass || materials[i].renderQueue <= (int)RenderQueue.GeometryLast) meshes.Add((renderer, i, glass));
            }
        }
    }

    // In replays back to the viewer's own blur, elsewhere to none, until the game restarts.
    private static void Fail(Exception ex)
    {
        _failed = true;
        RenderPipelineManager.beginCameraRendering -= CameraStarts;
        Plugin.Logger.LogWarning("Motion blur by how each unit moves is off. Replays use their own. " + ex);
    }

    private sealed class Pass : ScriptableRenderPass
    {
        internal Matrix4x4 World;
        internal float Amount;

        private sealed class Data
        {
            internal TextureHandle Colour, Depth;
            internal GraphicsFormat Format;
            internal int Width, Height;
        }

        internal Pass()
        {
            requiresIntermediateTexture = true;
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var textures = frame.Get<UniversalResourceData>();
            RenderTextureDescriptor size = frame.Get<UniversalCameraData>().cameraTargetDescriptor;
            if (!textures.activeColorTexture.IsValid() || !textures.cameraDepthTexture.IsValid())
            {
                Fail(new InvalidOperationException("the camera has no picture or depth to work with"));
                return;
            }
            using IUnsafeRenderGraphBuilder builder = graph.AddUnsafePass("EffectsPlus motion blur", out Data data);
            data.Colour = textures.activeColorTexture;
            data.Depth = textures.cameraDepthTexture;
            data.Format = size.graphicsFormat;
            data.Width = size.width;
            data.Height = size.height;
            builder.UseTexture(data.Colour, AccessFlags.ReadWrite);
            builder.UseTexture(data.Depth);
            builder.AllowPassCulling(false);
            builder.SetRenderFunc((Data d, UnsafeGraphContext context) => Draw(d, CommandBufferHelpers.GetNativeCommandBuffer(context.cmd)));
        }

        private void Draw(Data data, CommandBuffer cmd)
        {
            if (_failed || _eye == null) return;
            try
            {
                MotionBlurPasses.Record(cmd, _material, ((RTHandle)data.Colour).nameID, ((RTHandle)data.Depth).nameID, data.Format, data.Width, data.Height,
                    _eye.transform.position, _eye.transform.rotation, _eye.projectionMatrix, _eye.nearClipPlane, _eye.farClipPlane, World, Moving, Amount, _amount, Trails, Burning);
            }
            catch (Exception ex) { Fail(ex); }
        }
    }
}
