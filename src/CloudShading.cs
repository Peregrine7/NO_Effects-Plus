using System;
using System.Reflection;
using HarmonyLib;
using NuclearOption.Effects.VolumetricClouds;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace EffectsPlus;

/// <summary>Surface: by which way the cloud faces. SelfShadows: by how much cloud is in the way of the sun and sky.</summary>
public enum CloudShadingMethod { Surface, SelfShadows, Both }

/// <summary>
/// The game lights a cloud by one look towards the sun, and the same light of the sky everywhere in it. This changes its picture of the clouds before it goes on the screen, by the clouds' own shape.
/// It draws with the game's own values for its clouds, so they are the same ones.
/// </summary>
internal static class CloudShading
{
    private const int Looks = 5;
    private static readonly int From = Shader.PropertyToID("_CloudShadeFrom"), How = Shader.PropertyToID("_CloudShadeHow"),
        Up = Shader.PropertyToID("_CloudShadeUp"), Side = Shader.PropertyToID("_CloudShadeSide"), Down = Shader.PropertyToID("_CloudShadeDown"), Hazy = Shader.PropertyToID("_HazeClouds"), Far = Shader.PropertyToID("_HazeCloudsFar"),
        Lit = Shader.PropertyToID("_HazeCloudsLit"), Game = Shader.PropertyToID("_CloudShadeGame"), Ours = Shader.PropertyToID("_CloudShadeOurs");
    private static readonly Type Clouds = AccessTools.Inner(typeof(VolumetricCloudFeature), "CloudPass");
    private static readonly FieldInfo Values = Clouds == null ? null : AccessTools.Field(Clouds, "raymarchProperties");

    private static Material _material, _edge;
    // The game's picture of its clouds, while ours goes on the screen in its place.
    private static TextureHandle _game;
    private static bool _failed;

    private sealed class Data
    {
        internal TextureHandle Clouds, Far, Lit;
        internal MaterialPropertyBlock Values;
    }

    private static void Shade(MaterialPropertyBlock values, RenderGraph renderGraph, ref TextureHandle cloudTexture, bool fogBehind, TextureHandle depth)
    {
        _game = TextureHandle.nullHandle;
        float strength = Plugin.On(Plugin.CloudShading) ? Plugin.CloudShadingStrength.Value : 0f;
        bool mie = RealMie.On();
        if (_failed || strength <= 0f && !mie && !Haze.OnClouds) return;
        try
        {
            if (_material == null) _material = ModShaders.Material("CloudShade");
            if (_edge == null) _edge = ModShaders.Material("CloudEdge");
            Palette(strength);
            TextureDesc like = renderGraph.GetTextureDesc(cloudTexture);
            like.name = "EffectsPlus shaded clouds";
            TextureHandle shaded = renderGraph.CreateTexture(like);
            TextureDesc place = like;
            place.name = "EffectsPlus where clouds are";
            place.colorFormat = GraphicsFormat.R16G16_SFloat;
            TextureHandle far = renderGraph.CreateTexture(place);
            using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("EffectsPlus cloud shading", out Data data))
            {
                data.Clouds = cloudTexture;
                data.Values = values;
                builder.UseTexture(cloudTexture);
                builder.SetRenderAttachment(shaded, 0, AccessFlags.WriteAll);
                builder.SetRenderAttachment(far, 1, AccessFlags.WriteAll);
                builder.SetRenderFunc((Data d, RasterGraphContext context) =>
                {
                    // The game fills them in as it draws its clouds, which is right before.
                    d.Values.SetTexture(From, d.Clouds);
                    context.cmd.DrawProcedural(Matrix4x4.identity, _material, 0, MeshTopology.Triangles, 3, 1, d.Values);
                });
            }
            _game = cloudTexture;
            cloudTexture = shaded;
            if (!Haze.OnClouds) return;
            like.name = "EffectsPlus haze before clouds";
            TextureHandle lit = renderGraph.CreateTexture(like);
            using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("EffectsPlus haze before clouds", out Data data))
            {
                (data.Far, data.Values) = (far, values);
                builder.UseTexture(far);
                builder.SetRenderAttachment(lit, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc((Data d, RasterGraphContext context) =>
                {
                    d.Values.SetTexture(Far, d.Far);
                    context.cmd.DrawProcedural(Matrix4x4.identity, Haze.Material, 5, MeshTopology.Triangles, 3, 1, d.Values);
                });
            }
            like.name = "EffectsPlus clouds in haze";
            TextureHandle hazy = renderGraph.CreateTexture(like);
            using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("EffectsPlus haze on clouds", out Data data))
            {
                (data.Clouds, data.Far, data.Lit, data.Values) = (shaded, far, lit, values);
                builder.UseTexture(shaded);
                builder.UseTexture(far);
                builder.UseTexture(lit);
                builder.SetRenderAttachment(hazy, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc((Data d, RasterGraphContext context) =>
                {
                    d.Values.SetTexture(Hazy, d.Clouds);
                    d.Values.SetTexture(Lit, d.Lit);
                    d.Values.SetTexture(Far, d.Far);
                    context.cmd.DrawProcedural(Matrix4x4.identity, Haze.Material, 6, MeshTopology.Triangles, 3, 1, d.Values);
                });
            }
            cloudTexture = hazy;
            if (fogBehind) return;
            // Valley fog is in that picture too.
            like.name = "EffectsPlus light in fog";
            TextureHandle fogLit = renderGraph.CreateTexture(like);
            using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("EffectsPlus light in fog", out Data data))
            {
                (data.Far, data.Values) = (depth, values);
                builder.UseTexture(depth);
                builder.SetRenderAttachment(fogLit, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc((Data d, RasterGraphContext context) =>
                {
                    Haze.SetFog(d.Values, d.Far);
                    context.cmd.DrawProcedural(Matrix4x4.identity, Haze.Material, 3, MeshTopology.Triangles, 3, 1, d.Values);
                });
            }
            like.name = "EffectsPlus clouds with fog";
            TextureHandle foggy = renderGraph.CreateTexture(like);
            using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("EffectsPlus fog in clouds", out Data data))
            {
                (data.Clouds, data.Lit, data.Far, data.Values) = (hazy, fogLit, depth, values);
                builder.UseTexture(hazy);
                builder.UseTexture(fogLit);
                builder.UseTexture(depth);
                builder.SetRenderAttachment(foggy, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc((Data d, RasterGraphContext context) =>
                {
                    d.Values.SetTexture(Hazy, d.Clouds);
                    d.Values.SetTexture(Lit, d.Lit);
                    context.cmd.DrawProcedural(Matrix4x4.identity, Haze.Material, 7, MeshTopology.Triangles, 3, 1, d.Values);
                });
            }
            cloudTexture = foggy;
        }
        catch (Exception ex)
        {
            _failed = true;
            Plugin.Logger.LogWarning("Clouds stay as the game shades them. " + ex);
        }
    }

    // Along the edges of hills the game lets the sky behind its clouds through, or draws them anew as it had them: see CloudEdge.shader.
    private static void Edges(MaterialPropertyBlock values, RenderGraph renderGraph, TextureHandle clouds, TextureHandle through, TextureHandle depth, TextureHandle colour)
    {
        if (!_game.IsValid()) return;
        using IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("EffectsPlus edges of clouds", out Data data);
        (data.Clouds, data.Lit, data.Values) = (_game, clouds, values);
        builder.UseTexture(_game);
        builder.UseTexture(clouds);
        builder.UseTexture(depth);
        // The game has set it in these values.
        if (through.IsValid()) builder.UseTexture(through);
        builder.SetRenderAttachment(colour, 0, AccessFlags.ReadWrite);
        builder.SetRenderFunc((Data d, RasterGraphContext context) =>
        {
            d.Values.SetTexture(Game, d.Clouds);
            d.Values.SetTexture(Ours, d.Lit);
            context.cmd.DrawProcedural(Matrix4x4.identity, _edge, 0, MeshTopology.Triangles, 3, 1, d.Values);
            context.cmd.DrawProcedural(Matrix4x4.identity, _edge, 1, MeshTopology.Triangles, 3, 1, d.Values);
        });
        _game = TextureHandle.nullHandle;
    }

    // The light of the sky from above, the sides and below, in parts of what the game has everywhere, with the hues of the ambient light.
    private static void Palette(float strength)
    {
        CloudShadingMethod method = Plugin.CloudShadingMethod.Value;
        Vector3 up = Hue(RenderSettings.ambientSkyColor), side = Hue(RenderSettings.ambientEquatorColor), down = Hue(RenderSettings.ambientGroundColor), all = up * 0.75f + down * 0.25f;
        _material.SetVector(How, new Vector4(method != EffectsPlus.CloudShadingMethod.SelfShadows ? 1f : 0f, method == EffectsPlus.CloudShadingMethod.Surface ? 0f : Plugin.CloudShadowsOnlyDarken.Value ? 1f : 2f, strength, Looks));
        _material.SetVector(Up, Part(up, 0.75f));
        _material.SetVector(Side, Part(side, 0.5f));
        _material.SetVector(Down, Part(down, 0.25f));

        Vector4 Part(Vector3 hue, float much) => new Vector3(Mathf.Clamp(hue.x / all.x, 0.5f, 2f), Mathf.Clamp(hue.y / all.y, 0.5f, 2f), Mathf.Clamp(hue.z / all.z, 0.5f, 2f)) * much;
    }

    // Never quite without a color, as it is divided by.
    private static Vector3 Hue(Color color)
    {
        color = color.linear;
        float bright = 0.2126f * color.r + 0.7152f * color.g + 0.0722f * color.b;
        return bright < 1e-6f ? Vector3.one : new Vector3(Mathf.Max(color.r / bright, 0.05f), Mathf.Max(color.g / bright, 0.05f), Mathf.Max(color.b / bright, 0.05f));
    }

    [HarmonyPatch]
    private static class FogAmount
    {
        private static MethodBase TargetMethod() => AccessTools.Method(Clouds, "SetFrameData");

        // It sets this anew each time.
        private static void Postfix(ref Vector4 ___fogParams)
        {
            if (Haze.On) ___fogParams.x *= Plugin.ValleyFogAmount.Value;
        }
    }

    [HarmonyPatch]
    private static class Drawn
    {
        private static MethodBase TargetMethod() => AccessTools.Method(Clouds, "RecordCompositePass");

        private static void Prefix(object __instance, RenderGraph renderGraph, ref TextureHandle cloudTexture, TextureHandle cloudTransmittance, TextureHandle depthTexture) =>
            Shade((MaterialPropertyBlock)Values.GetValue(__instance), renderGraph, ref cloudTexture, Behind(cloudTransmittance), depthTexture);

        // The game makes this picture only then.
        private static bool Behind(TextureHandle through) => through.IsValid();

        // From above clouds the game draws valley fog behind them as it puts them on the screen, so it can only be lit after that.
        private static void Postfix(object __instance, RenderGraph renderGraph, TextureHandle cloudTexture, TextureHandle cloudTransmittance, TextureHandle depthTexture, TextureHandle cameraColor)
        {
            var values = (MaterialPropertyBlock)Values.GetValue(__instance);
            Edges(values, renderGraph, cloudTexture, cloudTransmittance, depthTexture, cameraColor);
            Haze.LightFog(renderGraph, values, cloudTransmittance, depthTexture, cameraColor);
            Haze.CloudsDrawn(values, cloudTexture, cloudTransmittance);
        }
    }
}
