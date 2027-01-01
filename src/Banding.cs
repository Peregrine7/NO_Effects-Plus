using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace EffectsPlus;

/// <summary>
/// Fewer steps in dark skies and smoke. The game adds up its picture in 11 bits for red and green and 10 for blue, which loses a little with each faint layer: here in 16.
/// The screen then has only 8, and noise too fine to see hides their steps.
/// </summary>
internal static class Banding
{
    // What the game had, to put back.
    private static readonly Dictionary<UniversalRenderPipelineAsset, HDRColorBufferPrecision> Precisions = new();
    private static readonly Dictionary<UniversalAdditionalCameraData, bool> Noise = new();
    private static readonly int NoiseId = Shader.PropertyToID("_BlueNoise_Texture");
    // The game's pictures of noise, and the same ones weaker.
    private static readonly Dictionary<Texture, Texture2D> Weaker = new();
    private static Texture2D[] _wanted;
    private static bool _told, _failed;

    /// <summary>Right before these cameras draw.</summary>
    internal static void Poll(List<Camera> cameras)
    {
        bool on = Plugin.On(Plugin.LessBanding), precise = on && Plugin.BandingPrecision.Value;
        if (precise)
        {
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset asset && asset.hdrColorBufferPrecision != HDRColorBufferPrecision._64Bits)
            {
                Precisions[asset] = asset.hdrColorBufferPrecision;
                asset.hdrColorBufferPrecision = HDRColorBufferPrecision._64Bits;
            }
        }
        else if (Precisions.Count > 0)
        {
            foreach (KeyValuePair<UniversalRenderPipelineAsset, HDRColorBufferPrecision> each in Precisions)
                if (each.Key != null) each.Key.hdrColorBufferPrecision = each.Value;
            Precisions.Clear();
        }
        if (on)
        {
            foreach (Camera camera in cameras)
            {
                if (camera.cameraType != CameraType.Game || camera.targetTexture != null || !camera.TryGetComponent(out UniversalAdditionalCameraData its) || its.dithering == Plugin.BandingDither.Value) continue;
                if (!Noise.ContainsKey(its)) Noise[its] = its.dithering;
                its.dithering = Plugin.BandingDither.Value;
            }
        }
        else if (Noise.Count > 0)
        {
            foreach (KeyValuePair<UniversalAdditionalCameraData, bool> each in Noise)
                if (each.Key != null) each.Key.dithering = each.Value;
            Noise.Clear();
        }
        if (_wanted != null) Weaken();
        if (_told || !on || Noise.Count == 0 && Precisions.Count == 0) return;
        _told = true;
        // With the first, the game has 16 bits for each colour anyway.
        Plugin.Logger.LogInfo($"Less banding: the game keeps the picture's alpha: {Graphics.preserveFramebufferAlpha}, precision {string.Join(", ", Precisions.Values)}, had noise {string.Join(", ", Noise.Values)}.");
    }

    /// <summary>
    /// Unity's noise is up to a whole step of the screen, so an eighth of the pixels of pure black turn grey, and as none can turn darker, black is lifted.
    /// Up to half a step never does, and still hides the steps: on average each shade is as bright as it should be.
    /// </summary>
    private static void Weaken()
    {
        Texture2D[] all = _wanted;
        _wanted = null;
        RenderTexture was = RenderTexture.active;
        try
        {
            foreach (Texture2D each in all)
            {
                if (each == null || Weaker.ContainsKey(each)) continue;
                // The game's cannot be read directly.
                RenderTexture copy = RenderTexture.GetTemporary(each.width, each.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                Graphics.Blit(each, copy);
                RenderTexture.active = copy;
                var weaker = new Texture2D(each.width, each.height, TextureFormat.RGBA32, false, true) { name = "EffectsPlus weaker noise", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.HideAndDontSave };
                weaker.ReadPixels(new Rect(0, 0, each.width, each.height), 0, 0);
                RenderTexture.ReleaseTemporary(copy);
                Color32[] pixels = weaker.GetPixels32();
                byte least = 255, most = 0;
                for (int i = 0; i < pixels.Length; i++)
                {
                    byte its = pixels[i].a;
                    least = Math.Min(least, its);
                    most = Math.Max(most, its);
                    pixels[i].a = Weak(its);
                }
                if (most - least < 200) throw new InvalidOperationException($"its noise reads as {least} to {most}");
                weaker.SetPixels32(pixels);
                weaker.Apply(false, true);
                Weaker[each] = weaker;
            }
        }
        catch (Exception ex)
        {
            _failed = true;
            Plugin.Logger.LogWarning("Dithering also lifts pure black a little, as Unity has it. " + ex);
        }
        finally { RenderTexture.active = was; }
    }

    /// <summary>What Unity's shader has to read for even noise of just under half a step: it makes more of the values around the middle.</summary>
    private static byte Weak(byte its)
    {
        float noise = (its - 127.5f) / 256f * 0.996f, left = 1f - Mathf.Abs(noise);
        return (byte)Mathf.RoundToInt((1f + Mathf.Sign(noise) * (1f - left * left)) * 127.5f);
    }

    [HarmonyPatch(typeof(PostProcessUtils), nameof(PostProcessUtils.ConfigureDithering), typeof(PostProcessData), typeof(int), typeof(int), typeof(int), typeof(Material))]
    private static class Patch
    {
        private static void Postfix(PostProcessData data, Material material, int __result)
        {
            if (_failed || !Plugin.On(Plugin.LessBanding) || !Plugin.BandingDither.Value) return;
            // Not from the material: Unity's shader does not declare it, so each look there is an error in the log.
            Texture2D[] all = data.textures.blueNoise16LTex;
            Texture2D its = all != null && __result < all.Length ? all[__result] : null;
            if (its == null) return;
            if (Weaker.TryGetValue(its, out Texture2D weaker)) material.SetTexture(NoiseId, weaker);
            // Not in the middle of drawing: before the next picture.
            else _wanted = all;
        }
    }
}
