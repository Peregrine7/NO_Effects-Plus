using System;
using System.Reflection;
using HarmonyLib;
using NuclearOption.Effects.VolumetricClouds;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace EffectsPlus;

/// <summary>Terrain: mountains shade haze. TerrainAndClouds: clouds do too. Full: what is near as well, and lamps, flares and fires light it.</summary>
public enum HazeShadowQuality { Terrain, [System.ComponentModel.Description("Terrain + Clouds")] TerrainAndClouds, Full }

/// <summary>
/// The game gives all haze in the picture one colour. This puts light by distance, height and direction in its place, after the sea and before clouds and smoke are drawn, and gives clouds the colour of the haze
/// up there instead of that down here. <see cref="RealSky"/> has the light. Without the realistic sky it darkens the game's own haze in the shade, and gives it the colour of sunlight towards the sun.
/// </summary>
internal static class Haze
{
    private const int Most = 16;
    private static readonly int Depth = Shader.PropertyToID("_HazeDepth"), Lit = Shader.PropertyToID("_HazeLit"), Scene = Shader.PropertyToID("_HazeScene"), Turn = Shader.PropertyToID("_HazeTurn"),
        Size = Shader.PropertyToID("_HazeSize"), Lens = Shader.PropertyToID("_HazeLens"), Look = Shader.PropertyToID("_HazeLook"), More = Shader.PropertyToID("_HazeMore"),
        Lamps = Shader.PropertyToID("_HazeLamps"), LampLight = Shader.PropertyToID("_HazeLampLight"), Fog = Shader.PropertyToID("unity_FogColor"), Air = Shader.PropertyToID("_HazeAir"), Plain = Shader.PropertyToID("_HazePlain"),
        FogClouds = Shader.PropertyToID("_FogClouds"), FogCloudsPart = Shader.PropertyToID("_FogCloudsPart"), FogParams = Shader.PropertyToID("_VC_FogParams"), Shaded = Shader.PropertyToID("_HazeShaded"), SunColor = Shader.PropertyToID("_HazeSunColor"), SkyHue = Shader.PropertyToID("_HazeSkyHue"), CloudSize = Shader.PropertyToID("_VC_CloudViewportSize"), FogWhich = Shader.PropertyToID("_HazeFogWhich"), WeatherHaze = Shader.PropertyToID("_VC_WeatherHazeDensity"),
        GlowClouds = Shader.PropertyToID("_HazeGlowClouds"), GlowPart = Shader.PropertyToID("_HazeGlowPart");
    private static readonly Vector4[] Where = new Vector4[Most], Light = new Vector4[Most];
    private static readonly float[] Strongest = new float[Most];

    private static Pass _before, _after;
    private static bool _failed;
    // Haze of this camera was drawn by day, so all that valley fog needs is set.
    private static bool _drew;
    // The first pass of this camera waits for the sea.
    private static bool _due;
    // Lamps of this camera that light haze, which waits for the clouds, and those if the game draws any.
    private static int _lamps;
    private static TextureHandle _clouds, _through;
    private static MaterialPropertyBlock _cloudValues;
    private static GraphicsFormat _format;
    private static Vector2Int _size;

    internal static bool On => Plugin.On(Plugin.HazeShadows) && !_failed;
    /// <summary>Whether clouds of the picture that is being made get its haze too.</summary>
    internal static bool OnClouds => _drew && On;
    private static bool Full => Plugin.HazeShadowQuality.Value == HazeShadowQuality.Full;

    /// <summary>The clouds that this camera got, with the game's values of them.</summary>
    internal static void CloudsDrawn(MaterialPropertyBlock values, TextureHandle clouds, TextureHandle through) => (_cloudValues, _clouds, _through) = (values, clouds, through);

    /// <summary>For <see cref="RealSky"/> to put its maps on.</summary>
    internal static Material Material { get; private set; }

    internal static void Initialize() => RenderPipelineManager.beginCameraRendering += CameraStarts;

    private static void CameraStarts(ScriptableRenderContext context, Camera camera)
    {
        if (_failed || !RealSky.Painted || !camera.TryGetComponent<VolumetricCloudCamera>(out _) || !camera.TryGetComponent(out UniversalAdditionalCameraData data)) return;
        try
        {
            if (On && Material == null) Material = ModShaders.Material("Haze");
            _before ??= new Pass(true);
            _after ??= new Pass(false);
            _before.Eye = camera;
            data.scriptableRenderer.EnqueuePass(_before);
            data.scriptableRenderer.EnqueuePass(_after);
        }
        catch (Exception ex) { Fail(ex); }
    }

    private static void Fail(Exception ex)
    {
        _failed = true;
        Plugin.Logger.LogWarning("Haze stays without shadows. " + ex);
    }

    // The lamps that light the most haze here.
    private static int Choose(NativeArray<VisibleLight> lights, Vector3 eye)
    {
        int count = 0;
        foreach (VisibleLight light in lights)
        {
            if (light.lightType != LightType.Point) continue;
            Color color = light.finalColor;
            Vector3 at = light.localToWorldMatrix.GetColumn(3);
            float strength = color.maxColorComponent / Mathf.Max((at - eye).magnitude, 10f);
            if (strength <= 0f) continue;
            int i = count < Most ? count++ : Most;
            for (; i > 0 && Strongest[i - 1] < strength; i--)
                if (i < Most) (Strongest[i], Where[i], Light[i]) = (Strongest[i - 1], Where[i - 1], Light[i - 1]);
            if (i < Most) (Strongest[i], Where[i], Light[i]) = (strength, new Vector4(at.x, at.y, at.z, light.range), color);
        }
        return count;
    }

    private sealed class FogData
    {
        internal TextureHandle Through, Depth, Colour;
        internal MaterialPropertyBlock Values;
        internal GraphicsFormat Format;
        internal Vector2Int Size;
    }

    /// <summary>What lighting the fog in the game's small picture of its clouds needs, as it gets drawn.</summary>
    internal static void SetFog(MaterialPropertyBlock values, TextureHandle depth)
    {
        Vector4 small = values.GetVector(CloudSize);
        SetFog(values, (RTHandle)depth, new Vector4(_size.x, _size.y, small.x, small.y), 2f);
    }

    // All in these, as what was set there once stays.
    private static void SetFog(MaterialPropertyBlock values, RTHandle depth, Vector4 size, float which)
    {
        Color sky = RenderSettings.ambientSkyColor.linear;
        values.SetVector(SkyHue, sky / Mathf.Max(0.2126f * sky.r + 0.7152f * sky.g + 0.0722f * sky.b, 1e-6f));
        values.SetTexture(Depth, depth);
        values.SetVector(Size, size);
        values.SetFloat(FogWhich, which);
    }

    /// <summary>Lights the fog in valleys in the morning as the haze, right after the game drew it behind its clouds, whose values these are. Or where it works it out for each pixel: see FogAlone.hlsl. What is in the picture of its clouds is lit there: see <see cref="CloudShading"/>.</summary>
    internal static void LightFog(RenderGraph graph, MaterialPropertyBlock values, TextureHandle through, TextureHandle depth, TextureHandle colour)
    {
        // By night it has the game's color.
        if (!_drew || !On) return;
        _drew = false;
        using IUnsafeRenderGraphBuilder builder = graph.AddUnsafePass("EffectsPlus valley fog", out FogData data);
        (data.Through, data.Depth, data.Colour, data.Values, data.Format, data.Size) = (through, depth, colour, values, _format, _size);
        if (through.IsValid()) builder.UseTexture(through);
        builder.UseTexture(depth);
        builder.UseTexture(colour, AccessFlags.ReadWrite);
        builder.AllowPassCulling(false);
        builder.AllowGlobalStateModification(true);
        builder.SetRenderFunc((FogData d, UnsafeGraphContext context) =>
        {
            // Only there from about 22 to 10 o'clock.
            bool behind = d.Through.IsValid();
            if (d.Values.GetVector(FogParams).x <= 0f || !behind && d.Values.GetFloat(WeatherHaze) > 0f) return;
            SetFog(d.Values, d.Depth, new Vector4(d.Size.x, d.Size.y, (d.Size.x + 1) / 2, (d.Size.y + 1) / 2), behind ? 0f : 1f);
            RenderTargetIdentifier clouds = Texture2D.whiteTexture;
            Vector4 part = new(1f, 1f);
            if (behind)
            {
                RTHandle picture = d.Through;
                Vector2Int used = picture.GetScaledSize(picture.rtHandleProperties.currentViewportSize);
                (clouds, part) = (picture.nameID, new Vector4((float)used.x / picture.rt.width, (float)used.y / picture.rt.height));
            }
            RecordFog(CommandBufferHelpers.GetNativeCommandBuffer(context.cmd), Material, d.Values, clouds, part,
                ((RTHandle)d.Colour).nameID, d.Format, d.Size.x, d.Size.y);
        });
    }

    // The game draws the sea, rivers and roads with its own haze after all else that is solid, and then its clouds. This has to be between the two.
    [HarmonyPatch]
    private static class SeaDrawn
    {
        private static MethodBase TargetMethod() => AccessTools.Method(AccessTools.Inner(typeof(VolumetricCloudFeature), "PreCloudObjectsPass"), "RecordRenderGraph");

        private static void Postfix(RenderGraph renderGraph, ContextContainer frameContext)
        {
            if (!_due) return;
            _due = false;
            _before.Add(renderGraph, frameContext);
        }
    }

    // Two of them, right before and right after the game's clouds.
    private sealed class Pass : ScriptableRenderPass
    {
        private readonly bool _first;
        internal Camera Eye;

        private sealed class Data
        {
            internal TextureHandle Colour, Depth, Clouds;
            internal MaterialPropertyBlock Values;
            internal GraphicsFormat Format;
            internal int Width, Height, Lamps;
            internal bool Draws, Glows;
        }

        internal Pass(bool first)
        {
            _first = first;
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents + (first ? -1 : 1);
            if (first) ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            // The first is only in line here so that there is a picture of how far things are.
            if (_first) _due = true;
            else Add(graph, frame);
        }

        internal void Add(RenderGraph graph, ContextContainer frame)
        {
            using IUnsafeRenderGraphBuilder builder = graph.AddUnsafePass(_first ? "EffectsPlus haze" : "EffectsPlus haze after clouds", out Data data);
            var textures = frame.Get<UniversalResourceData>();
            // This is one of an earlier frame, with all that it had.
            (data.Glows, data.Clouds, data.Values) = (false, TextureHandle.nullHandle, null);
            data.Draws = _first && On && textures.activeColorTexture.IsValid() && textures.cameraDepthTexture.IsValid();
            data.Lamps = data.Draws && Full ? Choose(frame.Get<UniversalLightData>().visibleLights, Eye.transform.position) : 0;
            // By night only lamps are left.
            data.Draws &= RealSky.HazeLook.z > 0f || data.Lamps > 0;
            _drew = data.Draws && RealSky.HazeLook.z > 0f;
            if (data.Draws)
            {
                RenderTextureDescriptor size = frame.Get<UniversalCameraData>().cameraTargetDescriptor;
                data.Colour = textures.activeColorTexture;
                data.Depth = textures.cameraDepthTexture;
                data.Format = size.graphicsFormat;
                data.Width = size.width;
                data.Height = size.height;
                (_format, _size) = (size.graphicsFormat, new Vector2Int(size.width, size.height));
                builder.UseTexture(data.Colour, AccessFlags.ReadWrite);
                builder.UseTexture(data.Depth);
            }
            if (_first)
            {
                _lamps = data.Lamps;
                (_cloudValues, _clouds, _through) = (null, TextureHandle.nullHandle, TextureHandle.nullHandle);
            }
            else if (_lamps > 0)
            {
                _lamps = 0;
                data.Glows = true;
                (data.Width, data.Height) = (_size.x, _size.y);
                data.Colour = textures.activeColorTexture;
                builder.UseTexture(data.Colour, AccessFlags.ReadWrite);
                data.Depth = textures.cameraDepthTexture;
                builder.UseTexture(data.Depth);
                (data.Clouds, data.Values) = (_clouds, _cloudValues);
                if (_clouds.IsValid()) builder.UseTexture(_clouds);
                // The game has set it in these values.
                if (_through.IsValid()) builder.UseTexture(_through);
            }
            builder.AllowPassCulling(false);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc((Data d, UnsafeGraphContext context) =>
            {
                // Else the whole frame stops here, and never gives back its graphics memory.
                try { Draw(d, CommandBufferHelpers.GetNativeCommandBuffer(context.cmd)); }
                catch (Exception ex) { Fail(ex); }
            });
        }

        private void Draw(Data data, CommandBuffer cmd)
        {
            if (data.Draws)
            {
                cmd.SetGlobalFloat(Shaded, Plugin.HazeShadowStrength.Value);
                cmd.SetGlobalFloat(SunColor, Plugin.HazeSunColor.Value);
                cmd.SetGlobalVector(Plain, RealSky.HazePlain);
                Record(cmd, Material, ((RTHandle)data.Colour).nameID, ((RTHandle)data.Depth).nameID, data.Format, data.Width, data.Height, Eye.transform.rotation, Eye.projectionMatrix, Eye.nearClipPlane, Eye.farClipPlane,
                    RealSky.HazeLook, RealSky.HazeAir, new Vector4(RealSky.Forward, (float)Plugin.HazeShadowQuality.Value, data.Lamps, Plugin.HazeGlow.Value), Where, Light);
            }
            if (data.Glows)
            {
                // The rest is as the haze of this camera has set it.
                Vector4 part = Vector4.zero;
                if (data.Clouds.IsValid())
                {
                    RTHandle picture = data.Clouds;
                    Vector2Int used = picture.GetScaledSize(picture.rtHandleProperties.currentViewportSize);
                    part = new Vector4((float)used.x / picture.rt.width, (float)used.y / picture.rt.height, 1f);
                    cmd.SetGlobalTexture(GlowClouds, picture.nameID);
                }
                cmd.SetGlobalVector(GlowPart, part);
                // They may still have those of another camera.
                if (data.Values != null) SetFog(data.Values, data.Depth, new Vector4(data.Width, data.Height, (data.Width + 1) / 2, (data.Height + 1) / 2), 0f);
                cmd.SetRenderTarget(((RTHandle)data.Colour).nameID);
                cmd.DrawProcedural(Matrix4x4.identity, Material, 8, MeshTopology.Triangles, 3, 1, data.Values);
            }
            cmd.SetGlobalVector(Fog, (_first ? RealSky.CloudHaze : RenderSettings.fogColor).linear);
        }
    }

    // After Record for the same picture, which sets the rest.
    internal static void RecordFog(CommandBuffer cmd, Material material, MaterialPropertyBlock values, RenderTargetIdentifier clouds, Vector4 part, RenderTargetIdentifier colour,
        GraphicsFormat format, int width, int height)
    {
        cmd.SetGlobalTexture(FogClouds, clouds);
        cmd.SetGlobalVector(FogCloudsPart, part);
        cmd.GetTemporaryRT(Lit, (width + 1) / 2, (height + 1) / 2, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf);
        cmd.SetRenderTarget(Lit);
        Draw(3);
        cmd.SetGlobalTexture(Lit, Lit);
        cmd.GetTemporaryRT(Scene, width, height, 0, FilterMode.Point, format);
        cmd.SetGlobalTexture(Scene, colour);
        cmd.SetRenderTarget(Scene);
        Draw(2);
        cmd.SetGlobalTexture(Scene, Scene);
        cmd.SetRenderTarget(colour);
        Draw(4);
        cmd.ReleaseTemporaryRT(Lit);
        cmd.ReleaseTemporaryRT(Scene);

        void Draw(int pass) => cmd.DrawProcedural(Matrix4x4.identity, material, pass, MeshTopology.Triangles, 3, 1, values);
    }

    internal static void Record(CommandBuffer cmd, Material material, RenderTargetIdentifier colour, RenderTargetIdentifier depth, GraphicsFormat format, int width, int height, Quaternion turn, Matrix4x4 projection,
        float near, float far, Vector4 look, Vector4 air, Vector4 more, Vector4[] where, Vector4[] light)
    {
        int wide = (width + 1) / 2, high = (height + 1) / 2;
        cmd.SetGlobalVector(Size, new Vector4(width, height, wide, high));
        cmd.SetGlobalVector(Lens, new Vector4(projection.m00, projection.m11, near, far));
        cmd.SetGlobalMatrix(Turn, Matrix4x4.Rotate(turn));
        cmd.SetGlobalVector(Look, look);
        cmd.SetGlobalVector(Air, air);
        cmd.SetGlobalVector(More, more);
        cmd.SetGlobalVectorArray(Lamps, where);
        cmd.SetGlobalVectorArray(LampLight, light);
        cmd.SetGlobalTexture(Depth, depth);
        // By night only lamps light it: see the last pass.
        if (look.z <= 0f) return;
        cmd.GetTemporaryRT(Lit, wide, high, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf);
        cmd.SetRenderTarget(Lit);
        Draw(0);
        cmd.SetGlobalTexture(Lit, Lit);
        cmd.GetTemporaryRT(Scene, width, height, 0, FilterMode.Point, format);
        cmd.SetGlobalTexture(Scene, colour);
        cmd.SetRenderTarget(Scene);
        Draw(2);
        cmd.SetGlobalTexture(Scene, Scene);
        cmd.SetRenderTarget(colour);
        Draw(1);
        cmd.ReleaseTemporaryRT(Lit);
        cmd.ReleaseTemporaryRT(Scene);

        void Draw(int pass) => cmd.DrawProcedural(Matrix4x4.identity, material, pass, MeshTopology.Triangles, 3);
    }
}
