using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace EffectsPlus;

/// <summary>Looking out of the cockpit, bright lights shine on scratches and smudges in the canopy. The cockpit has a camera of its own that draws after this, so none of it is on the instruments.</summary>
internal static class CanopyGlass
{
    private static readonly AccessTools.FieldRef<ColorAdjustments> Exposure = AccessTools.StaticFieldRefAccess<ColorAdjustments>(AccessTools.Field(typeof(ExposureController), "colorAdjustments"));
    private static Material _material;
    private static Pass _pass;
    private static bool _failed;

    internal static void Initialize()
    {
        RenderPipelineManager.beginCameraRendering += CameraStarts;
        // While the game starts, as it takes a moment.
        if (Plugin.On(Plugin.CanopyGlass)) Load();
    }

    private static void Load()
    {
        _material = ModShaders.Material("CanopyGlass");
        _material.SetTexture(CanopyPasses.Marks, CanopyMarks.Draw());
    }

    private static void CameraStarts(ScriptableRenderContext context, Camera camera)
    {
        if (_failed || !Plugin.On(Plugin.CanopyGlass) || Plugin.CanopyStrength.Value <= 0f || CameraStateManager.cameraMode != CameraMode.cockpit) return;
        try
        {
            CameraStateManager cameras = CameraStateManager.i;
            if (cameras == null || camera != cameras.mainCamera || cameras.cockpitCamRender == null || !cameras.cockpitCamRender.enabled
                || cameras.followingUnit is not Aircraft aircraft || aircraft.cockpit == null || aircraft.cockpitViewPoint == null) return;
            // Nothing in the way with it open, or gone.
            float closed = 1f - Mathf.Clamp01(aircraft.MeanOpening);
            if (closed <= 0f || !camera.TryGetComponent(out UniversalAdditionalCameraData data)) return;
            if (_material == null) Load();
            _pass ??= new Pass();
            Quaternion back = Quaternion.Inverse(aircraft.cockpit.transform.rotation);
            _pass.Turn = back * camera.transform.rotation;
            _pass.Eye = back * (camera.transform.position - aircraft.cockpitViewPoint.position);
            _pass.Projection = camera.projectionMatrix;
            ColorAdjustments exposure = Exposure();
            _pass.White = exposure != null ? Mathf.Pow(2f, exposure.postExposure.value) : 1f;
            float strength = closed * Plugin.CanopyStrength.Value;
            _pass.How = new Vector4(strength * Plugin.CanopyScratches.Value, strength * Plugin.CanopySmudges.Value);
            data.scriptableRenderer.EnqueuePass(_pass);
        }
        catch (Exception ex) { Fail(ex); }
    }

    private static void Fail(Exception ex)
    {
        _failed = true;
        Plugin.Logger.LogWarning("The canopy stays clean. " + ex);
    }

    private sealed class Pass : ScriptableRenderPass
    {
        internal Quaternion Turn;
        internal Vector3 Eye;
        internal Matrix4x4 Projection;
        internal float White;
        internal Vector4 How;

        private sealed class Data
        {
            internal TextureHandle Colour;
            internal int Width, Height;
        }

        internal Pass()
        {
            // After the motion blur: the marks move with the head, and stay sharp.
            renderPassEvent = RenderPassEvent.AfterRenderingTransparents + 1;
            requiresIntermediateTexture = true;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var textures = frame.Get<UniversalResourceData>();
            RenderTextureDescriptor size = frame.Get<UniversalCameraData>().cameraTargetDescriptor;
            if (!textures.activeColorTexture.IsValid()) return;
            using IUnsafeRenderGraphBuilder builder = graph.AddUnsafePass("EffectsPlus canopy", out Data data);
            (data.Colour, data.Width, data.Height) = (textures.activeColorTexture, size.width, size.height);
            builder.UseTexture(data.Colour, AccessFlags.ReadWrite);
            builder.AllowPassCulling(false);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc((Data d, UnsafeGraphContext context) =>
                CanopyPasses.Record(CommandBufferHelpers.GetNativeCommandBuffer(context.cmd), _material, ((RTHandle)d.Colour).nameID, d.Width, d.Height, Projection, Turn, Eye, White, How));
        }
    }
}
