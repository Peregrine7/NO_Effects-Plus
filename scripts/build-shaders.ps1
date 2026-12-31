# Builds Assets/shaders.bundle, which is in the repository, so this is only needed after a change to a shader.
# Use a Unity no newer than the game's (6000.3): a newer one's files may not load.
param([Parameter(Mandatory)][string]$UnityExe)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$project = Join-Path $repo '.tools\shader-project'
New-Item -ItemType Directory -Force "$project\Assets\Editor", "$project\Packages", "$repo\Assets" | Out-Null
Copy-Item "$repo\Shaders\*" "$project\Assets" -Force
# Of Unity's render pipeline only the shader source, from this Unity itself: its scripts would need more packages.
$packages = Join-Path (Split-Path $UnityExe) 'Data\Resources\PackageManager\BuiltInPackages'
foreach ($name in 'core', 'universal', 'universal-config') {
    $from = Join-Path $packages "com.unity.render-pipelines.$name"
    $to = "$project\Packages\com.unity.render-pipelines.$name"
    robocopy $from $to *.hlsl *.cginc /S /NJH /NJS /NFL /NDL /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Unity's render pipeline is not in $packages" }
    "{`"name`":`"com.unity.render-pipelines.$name`",`"version`":`"17.0.0`"}" | Set-Content "$to\package.json" -Encoding ascii
}
# Without its version, Unity takes the project for an old one and adds packages of its own.
New-Item -ItemType Directory -Force "$project\ProjectSettings" | Out-Null
"m_EditorVersion: $((Get-Item $UnityExe).VersionInfo.ProductVersion.Split('_')[0])" | Set-Content "$project\ProjectSettings\ProjectVersion.txt" -Encoding ascii
'{"dependencies":{"com.unity.modules.assetbundle":"1.0.0"}}' | Set-Content "$project\Packages\manifest.json" -Encoding ascii
@'
using System.IO; using System.Linq; using UnityEditor; using UnityEngine; using UnityEngine.Rendering;
public static class Build
{
    public static void Run()
    {
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Direct3D12, GraphicsDeviceType.Vulkan });
        // As the game. In the other one, Unity's sky light comes out too bright.
        PlayerSettings.colorSpace = ColorSpace.Linear;
        // Else it leaves out the versions with fog, as no scene here has any.
        var graphics = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
        graphics.FindProperty("m_FogStripping").intValue = 1;
        graphics.FindProperty("m_FogKeepExp").boolValue = true;
        graphics.ApplyModifiedPropertiesWithoutUndo();
        string[] shaders = Directory.GetFiles("Assets", "*.shader").Select(path => path.Replace('\\', '/')).ToArray();
        var bundle = new AssetBundleBuild { assetBundleName = "shaders.bundle", assetNames = shaders };
        Directory.CreateDirectory("Out");
        bool built = BuildPipeline.BuildAssetBundles("Out", new[] { bundle }, BuildAssetBundleOptions.ChunkBasedCompression
            | BuildAssetBundleOptions.ForceRebuildAssetBundle | BuildAssetBundleOptions.StrictMode, BuildTarget.StandaloneWindows64) != null;
        EditorApplication.Exit(built && !shaders.Any(path => ShaderUtil.ShaderHasError(AssetDatabase.LoadAssetAtPath<Shader>(path))) ? 0 : 1);
    }
}
'@ | Set-Content "$project\Assets\Editor\Build.cs" -Encoding ascii
$run = Start-Process $UnityExe -ArgumentList '-batchmode', '-projectPath', "`"$project`"", '-executeMethod', 'Build.Run', '-logFile', "`"$project\log.txt`"" -Wait -PassThru
if ($run.ExitCode -ne 0) { throw "Unity could not build the shaders: see $project\log.txt" }
Copy-Item "$project\Out\shaders.bundle" "$repo\Assets\shaders.bundle" -Force
Write-Host 'Built Assets/shaders.bundle'
