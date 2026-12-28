using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarCrashEditor
{
    // The signing file is provisioned outside Assets, ignored by git, and deleted by CI.
    public static class AndroidReleaseBuilder
    {
        private const string PackageName="com.corsairlabs.guardian";
        private const int MinimumVersionCode=292; // Guardian's previous Play version is 291.
        [Serializable] private sealed class Signing
        {
            public string keystore,storePassword,keyAlias,keyPassword,versionName,packageName;
            public int versionCode;
        }

        [Serializable] private sealed class NativeReceipt
        {
            public int formatVersion=1,versionCode;
            public long aabBytes;
            public string repository="ibsam588-lgtm/crash-car",packageName=PackageName;
            public string versionName,unityVersion,sourceCommit,unityTreeSha,sha256;
        }

        // Export with temporary signing only. The registered Guardian private key
        // remains in GitHub; its workflow replaces and verifies this signature.
        public static void BuildForGitHubSigning()
        {
#if UNITY_ANDROID
            if(EditorUserBuildSettings.activeBuildTarget!=BuildTarget.Android)
                throw new InvalidOperationException("Start Unity with -buildTarget Android.");
            if(!int.TryParse(Environment.GetEnvironmentVariable("CRASH_VERSION_CODE"),out var code))
                throw new InvalidOperationException("An explicit Android version code is required.");
            var commit=Environment.GetEnvironmentVariable("CRASH_SOURCE_COMMIT")??"";
            var tree=Environment.GetEnvironmentVariable("CRASH_SOURCE_TREE")??"";
            if(!Regex.IsMatch(commit,"^[a-f0-9]{40}$")||!Regex.IsMatch(tree,"^[a-f0-9]{40}$"))
                throw new InvalidOperationException("The archived Git source identity is required.");
            var output=Environment.GetEnvironmentVariable("CRASH_NATIVE_AAB");
            if(string.IsNullOrEmpty(output)||!Path.IsPathRooted(output)||Path.GetExtension(output)!=".aab")
                throw new InvalidOperationException("An absolute Android App Bundle output path is required.");
            var sdk=Environment.GetEnvironmentVariable("CRASH_ANDROID_SDK");
            var ndk=Environment.GetEnvironmentVariable("CRASH_ANDROID_NDK");
            var jdk=Environment.GetEnvironmentVariable("CRASH_ANDROID_JDK");
            if(!Directory.Exists(sdk)||!Directory.Exists(ndk)||!Directory.Exists(jdk))
                throw new InvalidOperationException("Matching Android SDK, NDK and JDK directories are required.");
            UnityEditor.Android.AndroidExternalToolsSettings.sdkRootPath=sdk;
            UnityEditor.Android.AndroidExternalToolsSettings.ndkRootPath=ndk;
            UnityEditor.Android.AndroidExternalToolsSettings.jdkRootPath=jdk;
            var version=Environment.GetEnvironmentVariable("CRASH_VERSION_NAME")??"1.1.0";
            ConfigurePlayer(version,code);
            ClearSigning();
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var receiptPath=Path.Combine(Path.GetDirectoryName(output),"native-source.json");
            if(File.Exists(receiptPath))File.Delete(receiptPath);
            try
            {
                var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/CarCrash/Scenes/ImpactRunPrototype.unity"},locationPathName=output,target=BuildTarget.Android,options=BuildOptions.CompressWithLz4HC});
                if(report.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("Native Android bundle build failed: "+report.summary.result);
                string digest;
                using(var file=File.OpenRead(output))
                using(var hash=SHA256.Create())digest=BitConverter.ToString(hash.ComputeHash(file)).Replace("-","").ToLowerInvariant();
                var receipt=new NativeReceipt{versionName=version,versionCode=code,unityVersion=Application.unityVersion,sourceCommit=commit,unityTreeSha=tree,sha256=digest,aabBytes=new FileInfo(output).Length};
                File.WriteAllText(receiptPath,JsonUtility.ToJson(receipt,true)+"\n");
                Debug.Log("ANDROID_NATIVE_CANDIDATE_PASS package="+PackageName+" versionCode="+code+" sha256="+digest);
            }
            finally{ClearSigning();}
#else
            throw new InvalidOperationException("Install Android Build Support and start Unity with -buildTarget Android.");
#endif
        }

        private static void ClearSigning()
        {
            PlayerSettings.Android.useCustomKeystore=false;
            PlayerSettings.Android.keystoreName="";PlayerSettings.Android.keystorePass="";
            PlayerSettings.Android.keyaliasName="";PlayerSettings.Android.keyaliasPass="";
        }

        // Unity Build Automation supplies its own Editor activation. No human account
        // password or upload key is passed to that service; GitHub signs the AAB later.
        public static void PrepareCloudBuild()
        {
            if(!int.TryParse(Environment.GetEnvironmentVariable("UCB_BUILD_NUMBER"),out var build)||build<1||build>2000000000)
                throw new InvalidOperationException("A Unity Build Automation build number is required.");
            var version=Environment.GetEnvironmentVariable("CRASH_VERSION_NAME")??"1.1.0";
            ConfigurePlayer(version,checked(100000+build));
            PlayerSettings.Android.useCustomKeystore=false;
            PlayerSettings.Android.keystoreName="";PlayerSettings.Android.keystorePass="";
            PlayerSettings.Android.keyaliasName="";PlayerSettings.Android.keyaliasPass="";
            EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene("Assets/CarCrash/Scenes/ImpactRunPrototype.unity",true)};
            Debug.Log("ANDROID_CLOUD_CONFIG_PASS package="+PackageName+" versionCode="+PlayerSettings.Android.bundleVersionCode);
        }

        public static void Build()
        {
            var project=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
            var config=Path.Combine(project,".ci/android-signing.json");
            if(!File.Exists(config))throw new InvalidOperationException("Missing private Android signing configuration. Run ci/android_release.py prepare first.");
            var signing=JsonUtility.FromJson<Signing>(File.ReadAllText(config));
            if(signing==null||signing.packageName!=PackageName||signing.versionCode<MinimumVersionCode||signing.versionCode>2100000000||string.IsNullOrWhiteSpace(signing.versionName))
                throw new InvalidOperationException("Invalid Android release identity or version.");
            var keystore=Path.GetFullPath(Path.Combine(project,signing.keystore));
            if(!File.Exists(keystore)||string.IsNullOrEmpty(signing.storePassword)||string.IsNullOrEmpty(signing.keyAlias)||string.IsNullOrEmpty(signing.keyPassword))
                throw new InvalidOperationException("Incomplete Android upload signing configuration.");
            ConfigurePlayer(signing.versionName,signing.versionCode);
            PlayerSettings.Android.useCustomKeystore=true;
            PlayerSettings.Android.keystoreName=keystore;
            PlayerSettings.Android.keystorePass=signing.storePassword;
            PlayerSettings.Android.keyaliasName=signing.keyAlias;
            PlayerSettings.Android.keyaliasPass=signing.keyPassword;
            // Use the committed scene: reflection capture needs a GPU and should not run in headless CI.
            var output=Path.GetFullPath(Path.Combine(project,"../../build/Android/CrashCar.aab"));
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            try
            {
                var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/CarCrash/Scenes/ImpactRunPrototype.unity"},locationPathName=output,target=BuildTarget.Android,options=BuildOptions.CompressWithLz4HC});
                if(report.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("Android bundle build failed: "+report.summary.result);
                Debug.Log("ANDROID_RELEASE_PASS package="+PackageName+" versionCode="+signing.versionCode+" bytes="+report.summary.totalSize);
            }
            finally
            {
                PlayerSettings.Android.keystorePass="";PlayerSettings.Android.keyaliasPass="";
                PlayerSettings.Android.keystoreName="";PlayerSettings.Android.keyaliasName="";
                PlayerSettings.Android.useCustomKeystore=false;
            }
        }

        private static void ConfigurePlayer(string versionName,int versionCode)
        {
            var scene=Path.Combine(Application.dataPath,"CarCrash/Scenes/ImpactRunPrototype.unity");
            if(!File.Exists(scene))throw new InvalidOperationException("The verified game scene is missing. Regenerate it locally before releasing.");
            if(string.IsNullOrWhiteSpace(versionName)||versionCode<MinimumVersionCode||versionCode>2100000000)
                throw new InvalidOperationException("Invalid Android release version.");
            PlayerSettings.companyName="Corsair Labs";
            PlayerSettings.productName="Crash Car: Elysian";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android,PackageName);
            PlayerSettings.bundleVersion=versionName;
            PlayerSettings.Android.bundleVersionCode=versionCode;
            PlayerSettings.Android.minSdkVersion=(AndroidSdkVersions)26;
            PlayerSettings.Android.targetSdkVersion=(AndroidSdkVersions)36;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android,false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,new[]{GraphicsDeviceType.OpenGLES3});
            PlayerSettings.defaultInterfaceOrientation=UIOrientation.AutoRotation;
            PlayerSettings.Android.autoRotationBehavior=AndroidAutoRotationBehavior.User;
            PlayerSettings.allowedAutorotateToLandscapeLeft=true;PlayerSettings.allowedAutorotateToLandscapeRight=true;
            PlayerSettings.allowedAutorotateToPortrait=false;PlayerSettings.allowedAutorotateToPortraitUpsideDown=false;
            EditorUserBuildSettings.buildAppBundle=true;
            EditorUserBuildSettings.development=false;
        }
    }
}
