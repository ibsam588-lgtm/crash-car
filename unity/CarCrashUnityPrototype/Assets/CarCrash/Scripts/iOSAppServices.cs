#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
using UnityEngine;

namespace CarCrash
{
    internal static class iOSAppServices
    {
        [DllImport("__Internal")]
        private static extern void CrashCarInitializeAppServices();

        [DllImport("__Internal")]
        private static extern int CrashCarAdControlsAvailable();

        [DllImport("__Internal")]
        private static extern void CrashCarOpenAdPrivacy();

        [DllImport("__Internal")]
        private static extern void CrashCarOpenAssetCredits();

        [DllImport("__Internal")]
        private static extern void CrashCarReportAd();

        [DllImport("__Internal")]
        private static extern void CrashCarFinishedRun();

        public static bool AdControlsAvailable => CrashCarAdControlsAvailable() == 1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize() => CrashCarInitializeAppServices();

        public static void OpenAdPrivacy() => CrashCarOpenAdPrivacy();
        public static void OpenAssetCredits() => CrashCarOpenAssetCredits();
        public static void ReportAd() => CrashCarReportAd();
        public static void FinishedRun() => CrashCarFinishedRun();
    }
}
#endif
