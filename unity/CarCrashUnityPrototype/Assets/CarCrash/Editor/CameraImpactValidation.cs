using System;
using System.Collections;
using CarCrash;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CarCrashEditor
{
    // -batchmode -noaudio -executeMethod CarCrashEditor.CameraImpactValidation.Validate (no -quit)
    [InitializeOnLoad]
    public static class CameraImpactValidation
    {
        private const string Active = "CarCrash.CameraImpactQA";

        static CameraImpactValidation() => EditorApplication.playModeStateChanged += OnPlay;

        public static void Validate()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Use a dedicated batch editor.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SessionState.SetBool(Active, true);
            EditorApplication.isPlaying = true;
        }

        private static void OnPlay(PlayModeStateChange phase)
        {
            if (phase != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Active, false)) return;
            SessionState.EraseBool(Active);
            var lens = new GameObject("Test camera").AddComponent<Camera>();
            lens.aspect = 16f / 9f;
            lens.enabled = false;
            var rig = lens.gameObject.AddComponent<CarCrashCameraFollow>();
            rig.StartCoroutine(Watch(Exercise(rig)));
        }

        private static IEnumerator Watch(IEnumerator test)
        {
            while (true)
            {
                try { if (!test.MoveNext()) break; }
                catch (Exception ex)
                {
                    Debug.LogError("CAMERA_IMPACT_QA_FAIL " + ex);
                    EditorApplication.Exit(1);
                    yield break;
                }
                yield return null;
            }
            Debug.Log("CAMERA_IMPACT_QA_PASS");
            EditorApplication.Exit(0);
        }

        private static IEnumerator Exercise(CarCrashCameraFollow rig)
        {
            var body = new GameObject("Kinematic test car").AddComponent<Rigidbody>();
            body.isKinematic = true;
            rig.target = body.transform;
            var score = body.gameObject.AddComponent<CrashScoring>();
            rig.scoring = score;
            var effects = body.gameObject.AddComponent<VehicleImpactEffects>();
            var lens = rig.transform;
            foreach (int fps in new[] { 30, 60 })
            {
                Time.captureFramerate = fps;
                for (int view = 0; view < 3; view++)
                {
                    rig.SetShowcase(false);
                    yield return null;
                    yield return null;
                    var gap = lens.position - body.position;
                    var direction = lens.forward;
                    foreach (var scenario in new[] { "hard", "scrape", "pileup", "stop" })
                    {
                        int bursts = effects.TotalBursts, hits = score.Hits;
                        float peak = 0, path = 0, angle = 0, tail = 0;
                        var previous = gap;
                        int last = scenario == "pileup" ? 3 * fps / 5 : scenario == "stop" ? fps / 2 : 0;
                        for (int i = 0; i <= last + fps * 3 / 5; i++)
                        {
                            // Horizontal travel up to a sudden stop at 120 km/h.
                            if (scenario == "stop" && i < last)
                            {
                                body.transform.position += Vector3.forward * (120f / 3.6f / fps);
                                Physics.SyncTransforms();
                            }
                            // A gentle scoring event must not reuse the previous burst's speed.
                            if (scenario == "scrape" && i == 0)
                                score.RegisterCityPropBreak(VehicleImpactSurface.Metal, 12f);
                            else if (i == last || (scenario == "pileup" && i < last && i % (fps / 5) == 0))
                            {
                                // Alternate bumpers. The effects system merges nearby hits
                                // using wall time, which can run faster or slower than capture.
                                var side = effects.TotalBursts % 2 == 0 ? Vector3.forward : Vector3.back;
                                effects.EmitImpact(body.position + side * 2.3f, -side, side * (150f / 3.6f), 150f);
                            }
                            yield return null; // Sample the result of LateUpdate.
                            var current = lens.position - body.transform.position;
                            var drift = Vector3.Distance(gap, current);
                            peak = Mathf.Max(peak, drift);
                            path += Vector3.Distance(previous, current);
                            previous = current;
                            angle = Mathf.Max(angle, Vector3.Angle(direction, lens.forward));
                            if (i >= last + fps * 2 / 5) tail = Mathf.Max(tail, drift);
                        }
                        var label = $"{fps} fps {rig.View} {scenario}";
                        Debug.Log($"[Camera QA] {label} peak={peak:F5}m path={path:F5}m settled={tail:F5}m aim={angle:F3}deg");
                        if (scenario == "scrape" ? score.Hits != hits + 1 :
                            effects.TotalBursts != bursts + (scenario == "pileup" ? 4 : 1))
                            throw new InvalidOperationException(label + " missing fixture hits");
                        if (!(peak < .002f && path < .012f && angle < .1f && tail < .001f))
                            throw new InvalidOperationException(label + " lens moved relative to vehicle");
                    }
                    rig.CycleView();
                }
            }

            // A wall behind the stopped car should shorten the chase arm. Once
            // clear, the lens must return smoothly without bouncing past home.
            Time.captureFramerate = 0;
            rig.SetShowcase(false);
            yield return null;
            var home = body.position.z - lens.position.z;
            var wall = new GameObject("Wall").AddComponent<BoxCollider>();
            wall.transform.position = body.position + new Vector3(0, 3, -5);
            wall.size = new Vector3(20, 12, .5f);
            Physics.SyncTransforms();
            yield return null;
            var distance = body.position.z - lens.position.z;
            if (distance <= 0 || distance > 4.75f) throw new InvalidOperationException("Lens behind wall");
            for (int i = 0; i < 6; ++i)
            {
                wall.enabled = i % 2 != 0;
                yield return null;
                if (Mathf.Abs(body.position.z - lens.position.z - distance) > .01f)
                    throw new InvalidOperationException("Lens pumped along the wall edge");
            }
            wall.enabled = false;
            var start = Time.unscaledTime;
            while (Time.unscaledTime - start < 1.5f)
            {
                // The upcoming LateUpdate uses this frame's delta.
                var maxStep = (home - distance) * (1f - Mathf.Exp(-rig.followSharpness * Time.unscaledDeltaTime));
                yield return null;
                var next = body.position.z - lens.position.z;
                if (next < distance - .001f || next > home + .001f || next - distance > maxStep + .005f)
                    throw new InvalidOperationException($"Wall release moved {distance} to {next}, allowed step {maxStep}");
                distance = next;
            }
            if (Mathf.Abs(distance - home) > .05f) throw new InvalidOperationException("Chase distance did not recover");
            Debug.Log("[Camera QA] wall clearance and release passed");
        }
    }
}
