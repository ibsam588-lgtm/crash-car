using System;
using CarCrash;
using UnityEngine;

namespace CarCrashEditor
{
    // Run with -batchmode -quit -executeMethod CarCrashEditor.SteeringValidation.Validate.
    public static class SteeringValidation
    {
        public static void Validate()
        {
            var checks = 0;
            void Require(bool ok, string description)
            {
                if (!ok) throw new InvalidOperationException("[Steering] " + description);
                checks++;
            }

            foreach (var fps in new[] { 30, 60, 120 })
            foreach (var feel in new[] { SteeringFeel.Soft, SteeringFeel.Normal, SteeringFeel.Sport })
            {
                var response = new SteeringResponse();
                var dt = 1f / fps;
                void Feed(float degrees, int frames)
                {
                    var radians = degrees * Mathf.Deg2Rad;
                    var sample = new Vector3(Mathf.Sin(radians), -Mathf.Cos(radians), 0f);
                    for (int i = 0; i < frames; i++) response.Sample(sample, dt, feel);
                }

                // The sensor is already rotated to screen space by Unity.
                Feed(12f, fps / 2);
                Require(!response.Calibrating && response.Tilt == 0f, "Offset grip must calibrate");
                Feed(15f, fps / 2);
                Require(response.Tilt == 0f, "Minor hand movement must stay centred");
                Feed(12f, fps / 2);
                Feed(-40f, 1);
                Feed(12f, 2);
                Require(response.Tilt == 0f, "Isolated sensor spike should not steer");
                Feed(30f, fps);
                float right = response.Tilt;
                Feed(-6f, fps);
                Require(right > .1f && Mathf.Abs(response.Tilt + right) < .001f, "Unbalanced steering around offset grip");
                Feed(-32f, fps);
                Require(response.Tilt < -.99f, "Full lock must stay reachable");
                for (var i = 0; i < fps / 4; i++) response.Sample(Vector3.zero, dt, feel);
                Require(response.Tilt == 0f, "Sensor dropout cannot hold a turn");
                response.Center();
                Require(response.Calibrating && response.Tilt == 0f, "Rotation must discard the old neutral");
                Feed(-15f, fps / 2);
                Require(!response.Calibrating && response.Tilt == 0f, "New orientation must re-centre");
            }

            foreach (var speed in new[] { 0f, 30f, 90f, 160f })
            {
                float left = 0f, right = 0f;
                for (int frame = 0; frame < 90; frame++)
                {
                    var target = frame < 30 ? 1f : frame < 68 ? -1f : 0f;
                    var previous = right;
                    left = SteeringResponse.Step(left, -target, speed, .02f, SteeringFeel.Normal);
                    right = SteeringResponse.Step(right, target, speed, .02f, SteeringFeel.Normal);
                    Require(Mathf.Abs(left + right) < .0001f && Mathf.Abs(right - previous) < .161f,
                        "Unequal left/right rate or abrupt sign change");
                    if (frame == 29 || frame == 67) Require(right == target, "Held arrows must reach full input");
                    if (frame == 75) Require(right == 0f, "Releasing a button must unwind promptly");
                }
            }

            float Tap(float speed, SteeringFeel feel)
            {
                var command = SteeringResponse.Step(0f, 1f, speed, .08f, feel);
                return SteeringResponse.WheelFraction(command, speed);
            }
            var standard = Tap(25f, SteeringFeel.Normal);
            Require(standard < .5f && Tap(130f, SteeringFeel.Normal) < standard * .3f, "High-speed correction too strong");
            Require(Tap(25f, SteeringFeel.Soft) < standard && Tap(25f, SteeringFeel.Sport) > standard,
                "The selected steering feel should alter touch response");
            Require(SteeringResponse.WheelFraction(1f, 10f) > 1f, "Retain parking and reverse steering travel");
            Debug.Log($"STEERING_QA_PASS checks={checks} 30/60/120 Hz and all steering profiles");
        }
    }
}
