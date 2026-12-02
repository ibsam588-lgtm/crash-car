#if UNITY_IOS
using System;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarCrashEditor
{
    public static class iOSReleaseBuilder
    {
        private const string BundleIdentifier = "com.corsairlabs.crashCarElysian";
        private const string ScenePath = "Assets/CarCrash/Scenes/ImpactRunPrototype.unity";
        private const string BadgeMaterialPath = "Assets/CarCrash/Materials/RoadCars/M_RoadCar_bmw_m3_e30_Trim_2.mat";
        private const string ClearBadgeTexturePath = "Assets/CarCrash/Textures/RoadCars/CrashCarIosClearBadges.asset";

        public static void Export()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.iOS)
                throw new InvalidOperationException("Launch Unity with -buildTarget iOS.");
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
            var output = Environment.GetEnvironmentVariable("CRASH_IOS_XCODE_PROJECT") ??
                Path.Combine(repository, "build/iOS/CrashCar");
            var version = Environment.GetEnvironmentVariable("CRASH_IOS_VERSION") ?? Argument("-crashIosVersion") ?? "1.1.0";
            var build = Environment.GetEnvironmentVariable("CRASH_IOS_BUILD_NUMBER") ?? Argument("-crashIosBuildNumber");
            if (string.IsNullOrEmpty(output) || !Path.IsPathRooted(output) ||
                !Regex.IsMatch(version, @"^[1-9][0-9]{0,3}(\.[0-9]{1,2}){2}$") ||
                string.IsNullOrEmpty(build) || !Regex.IsMatch(build, @"^[1-9][0-9]{0,3}(\.[0-9]{1,2}){0,2}$"))
                throw new InvalidOperationException("Set an absolute iOS output path and valid Apple version and build numbers.");
            if (Directory.Exists(output))
                throw new InvalidOperationException("Use a new output directory for each iOS export.");

            PlayerSettings.companyName = "Corsair Labs";
            PlayerSettings.productName = "Crash Car: Elysian";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, BundleIdentifier);
            PlayerSettings.bundleVersion = version;
            PlayerSettings.iOS.buildNumber = build;
            PlayerSettings.iOS.targetOSVersionString = "17.0";
            PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneAndiPad;
            PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;
            PlayerSettings.iOS.requiresFullScreen = true;
            PlayerSettings.SetArchitecture(NamedBuildTarget.iOS, 1);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.iOS, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.iOS, new[] { GraphicsDeviceType.Metal });
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;

            var report = ExportWithIosAssets(output, Path.Combine(repository, "ci/ios/assets"));
            if (report.summary.result != BuildResult.Succeeded ||
                !Directory.Exists(Path.Combine(output, "Unity-iPhone.xcodeproj")))
                throw new InvalidOperationException("iOS export failed: " + report.summary.result);
            Debug.Log("IOS_EXPORT_PASS bundle=" + BundleIdentifier + " version=" + version + " build=" + build);
        }

        private static BuildReport ExportWithIosAssets(string output, string replacements)
        {
            var audio = Path.Combine(Application.dataPath, "CarCrash/Resources/Audio/ArcadeRush.mp3");
            var textureRoot = Path.Combine(Application.dataPath, "CarCrash/Textures/RoadCars");
            var trim = Path.Combine(textureRoot, "bmw-m3-e30_00.png");
            var metallic = Path.Combine(textureRoot, "bmw-m3-e30_02_mask.png");
            var staging = Path.Combine(Application.dataPath, "../Temp", Guid.NewGuid().ToString("N"));
            var excluded = Path.Combine(staging, "ArcadeRush.mp3");
            var originalTrim = Path.Combine(staging, "original-trim.png");
            var originalMetallic = Path.Combine(staging, "original-metallic.png");
            var badgeMaterial = Path.Combine(Application.dataPath, "..", BadgeMaterialPath);
            var unmodifiedBadges = Path.Combine(staging, "original-badges.mat");
            var clearBadgeTexture = Path.Combine(Application.dataPath, "..", ClearBadgeTexturePath);
            if (File.Exists(clearBadgeTexture))
                throw new InvalidOperationException("The temporary iOS badge asset already exists.");
            Directory.CreateDirectory(staging);
            try
            {
                File.Move(audio, excluded);
                File.Move(audio + ".meta", excluded + ".meta");
                File.Move(trim, originalTrim);
                File.Move(metallic, originalMetallic);
                File.Copy(Path.Combine(replacements, "roadbreaker-trim.png"), trim);
                File.Copy(Path.Combine(replacements, "roadbreaker-metallic.png"), metallic);
                File.Copy(badgeMaterial, unmodifiedBadges);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                HideRoadbreakerBadges();
                return BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = output,
                    target = BuildTarget.iOS,
                    options = BuildOptions.CompressWithLz4HC
                });
            }
            finally
            {
                if (File.Exists(excluded)) File.Move(excluded, audio);
                if (File.Exists(excluded + ".meta")) File.Move(excluded + ".meta", audio + ".meta");
                RestoreFile(originalTrim, trim);
                RestoreFile(originalMetallic, metallic);
                RestoreFile(unmodifiedBadges, badgeMaterial);
                if (File.Exists(clearBadgeTexture)) AssetDatabase.DeleteAsset(ClearBadgeTexturePath);
                Directory.Delete(staging);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }
        }

        private static void HideRoadbreakerBadges()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(BadgeMaterialPath);
            var shader = Shader.Find("Unlit/Transparent");
            if (material == null || shader == null)
                throw new InvalidOperationException("Cannot remove the Roadbreaker GT emblems from this iOS build.");
            var clear = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            clear.SetPixel(0, 0, Color.clear);
            clear.Apply();
            AssetDatabase.CreateAsset(clear, ClearBadgeTexturePath);
            material.shader = shader;
            material.mainTexture = clear;
            material.SetShaderPassEnabled("ShadowCaster", false);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
        }

        private static void RestoreFile(string backup, string asset)
        {
            if (!File.Exists(backup)) return;
            File.Copy(backup, asset, true);
            File.Delete(backup);
        }

        private static string Argument(string name)
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }
    }
}
#endif
