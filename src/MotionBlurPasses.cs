using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace EffectsPlus;

/// <summary>Something rigid that moves: what draws it, and how it stood to the camera, a frame ago and now.</summary>
internal struct BlurMover
{
    internal IReadOnlyList<(Renderer Renderer, int Submesh, bool Glass)> Meshes;
    internal Matrix4x4 Delta;
    /// <summary>The camera is inside: the world blurs through its glass.</summary>
    internal bool LooksOut;
}

/// <summary>The steps of ReplayMotionBlur.shader, for any command buffer.</summary>
internal static class MotionBlurPasses
{
    private static readonly int Depth = Shader.PropertyToID("_BlurDepth"), Motion = Shader.PropertyToID("_BlurMotion"), Tiles = Shader.PropertyToID("_BlurTiles"),
        Longest = Shader.PropertyToID("_BlurLongest"), Source = Shader.PropertyToID("_BlurSource"), WorldToEye = Shader.PropertyToID("_BlurWorldToEye"),
        EyeToClip = Shader.PropertyToID("_BlurEyeToClip"), Delta = Shader.PropertyToID("_BlurEyeDelta"), Size = Shader.PropertyToID("_BlurSize"), Lens = Shader.PropertyToID("_BlurLens");

    // Half the longest blur, and the size of a tile, of the picture's height.
    private const float Longest1080 = 40f / 1080f;

    /// <summary>From where something is now to where it was, both as the camera had it.</summary>
    internal static Matrix4x4 EyeDelta(Vector3 now, Quaternion nowTurn, Vector3 before, Quaternion beforeTurn) =>
        Matrix4x4.TRS(before, beforeTurn, Vector3.one) * Matrix4x4.TRS(now, nowTurn, Vector3.one).inverse;

    internal static void Record(CommandBuffer cmd, Material material, RenderTargetIdentifier colour, RenderTargetIdentifier depth, GraphicsFormat format,
        int width, int height, Vector3 eye, Quaternion eyeTurn, Matrix4x4 projection, float near, float far, Matrix4x4 world, IReadOnlyList<BlurMover> movers, float amount, float strength,
        IReadOnlyList<(Mesh, Matrix4x4)> tubes = null, IReadOnlyList<(Matrix4x4 At, Matrix4x4 Delta)> fires = null)
    {
        int tile = Mathf.Max(8, Mathf.CeilToInt(height * Longest1080 * Mathf.Max(1f, strength)));
        int across = Mathf.CeilToInt((float)width / tile), down = Mathf.CeilToInt((float)height / tile);
        cmd.SetGlobalVector(Size, new Vector4(width, height, amount, tile));
        cmd.SetGlobalVector(Lens, new Vector4(projection.m00, projection.m11, near, far));
        cmd.SetGlobalMatrix(WorldToEye, Matrix4x4.TRS(eye, eyeTurn, Vector3.one).inverse);
        cmd.SetGlobalMatrix(EyeToClip, GL.GetGPUProjectionMatrix(projection, true) * Matrix4x4.Scale(new Vector3(1f, 1f, -1f)));
        cmd.SetGlobalTexture(Depth, depth);

        cmd.GetTemporaryRT(Motion, width, height, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf);
        cmd.SetRenderTarget(Motion);
        cmd.SetGlobalMatrix(Delta, world);
        Full(cmd, material, 0);
        Units(cmd, material, movers, glass: false);
        Units(cmd, material, movers, glass: true);
        cmd.SetGlobalMatrix(Delta, world);
        if (tubes != null)
            foreach ((Mesh mesh, Matrix4x4 at) in tubes) cmd.DrawMesh(mesh, at, material, 0, 7);
        // Last, as they shine through the smoke around them.
        if (fires != null)
            foreach ((Matrix4x4 at, Matrix4x4 delta) in fires)
            {
                cmd.SetGlobalMatrix(Delta, delta);
                cmd.DrawMesh(MotorFlame.Core(), at, material, 0, 8);
            }
        cmd.SetGlobalTexture(Motion, Motion);

        cmd.GetTemporaryRT(Longest, across, down, 0, FilterMode.Point, RenderTextureFormat.RGHalf);
        cmd.SetRenderTarget(Longest);
        Full(cmd, material, 2);
        // Making one also makes it what the shader reads by that name.
        cmd.GetTemporaryRT(Tiles, across, down, 0, FilterMode.Point, RenderTextureFormat.RGHalf);
        cmd.SetGlobalTexture(Tiles, Longest);
        cmd.SetRenderTarget(Tiles);
        Full(cmd, material, 3);
        cmd.SetGlobalTexture(Tiles, Tiles);

        cmd.GetTemporaryRT(Source, width, height, 0, FilterMode.Point, format);
        cmd.SetGlobalTexture(Source, colour);
        cmd.SetRenderTarget(Source);
        Full(cmd, material, 4);
        cmd.SetGlobalTexture(Source, Source);
        cmd.SetRenderTarget(colour);
        Full(cmd, material, 5);

        cmd.ReleaseTemporaryRT(Motion);
        cmd.ReleaseTemporaryRT(Longest);
        cmd.ReleaseTemporaryRT(Tiles);
        cmd.ReleaseTemporaryRT(Source);
    }

    private static void Units(CommandBuffer cmd, Material material, IReadOnlyList<BlurMover> movers, bool glass)
    {
        foreach (BlurMover mover in movers)
        {
            if (glass && mover.LooksOut) continue;
            cmd.SetGlobalMatrix(Delta, mover.Delta);
            foreach ((Renderer renderer, int submesh, bool isGlass) in mover.Meshes)
                // Those out of sight include the coarser and finer versions of what is shown.
                if (isGlass == glass && renderer != null && renderer.enabled && renderer.isVisible) cmd.DrawRenderer(renderer, material, submesh, glass ? 6 : 1);
        }
    }

    private static void Full(CommandBuffer cmd, Material material, int pass) =>
        cmd.DrawProcedural(Matrix4x4.identity, material, pass, MeshTopology.Triangles, 3);
}
