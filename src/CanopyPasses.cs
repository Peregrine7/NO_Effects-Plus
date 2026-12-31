using UnityEngine;
using UnityEngine.Rendering;

namespace EffectsPlus;

/// <summary>The steps of CanopyGlass.shader, for any command buffer.</summary>
internal static class CanopyPasses
{
    internal static readonly int Marks = Shader.PropertyToID("_CanopyMarks");
    private static readonly int Scene = Shader.PropertyToID("_CanopyScene"), Small = Shader.PropertyToID("_CanopySmall"), Light = Shader.PropertyToID("_CanopyLight"), Way = Shader.PropertyToID("_CanopyWay"),
        Size = Shader.PropertyToID("_CanopySize"), Lens = Shader.PropertyToID("_CanopyLens"), How = Shader.PropertyToID("_CanopyHow"), Turn = Shader.PropertyToID("_CanopyTurn"), Eye = Shader.PropertyToID("_CanopyEye");
    private static readonly RenderTargetIdentifier[] Both = { Light, Way };

    /// <param name="turn">From the camera to the cockpit.</param>
    /// <param name="eye">Where the camera is, from the pilot's usual place, in the cockpit's directions.</param>
    /// <param name="white">What the screen multiplies the picture by.</param>
    /// <param name="how">Scratches, smudges.</param>
    internal static void Record(CommandBuffer cmd, Material material, RenderTargetIdentifier colour, int width, int height, Matrix4x4 projection, Quaternion turn, Vector3 eye, float white, Vector4 how)
    {
        const int high = 24;
        int wide = Mathf.Clamp(Mathf.RoundToInt((float)high * width / height), 1, 128);
        cmd.SetGlobalVector(Size, new Vector4(width, height, wide, high));
        cmd.SetGlobalVector(Lens, new Vector4(projection.m00, projection.m11, 300f / white, white));
        cmd.SetGlobalVector(How, how);
        cmd.SetGlobalMatrix(Turn, Matrix4x4.Rotate(turn));
        cmd.SetGlobalVector(Eye, Vector3.ClampMagnitude(eye, 0.3f));
        cmd.SetGlobalTexture(Scene, colour);
        cmd.GetTemporaryRT(Small, wide, high, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf);
        cmd.SetRenderTarget(Small);
        Draw(0);
        cmd.SetGlobalTexture(Small, Small);
        cmd.GetTemporaryRT(Light, wide, high, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf);
        cmd.GetTemporaryRT(Way, wide, high, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf);
        cmd.SetRenderTarget(Both, Light);
        Draw(1);
        cmd.SetGlobalTexture(Light, Light);
        cmd.SetGlobalTexture(Way, Way);
        cmd.SetRenderTarget(colour);
        Draw(2);
        cmd.ReleaseTemporaryRT(Small);
        cmd.ReleaseTemporaryRT(Light);
        cmd.ReleaseTemporaryRT(Way);

        void Draw(int pass) => cmd.DrawProcedural(Matrix4x4.identity, material, pass, MeshTopology.Triangles, 3);
    }
}
