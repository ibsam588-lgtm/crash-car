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

            foreach (var elapsed in new[] { -.107f, -.06954f, 0f, float.NaN, float.PositiveInfinity })
            {
                Require(SteeringResponse.Step(0f,0f,83f,elapsed,SteeringFeel.Normal) == 0f,
                    "An invalid step during slow motion must leave the wheel centred");
                Require(SteeringResponse.Step(.25f,-1f,83f,elapsed,SteeringFeel.Sport) == .25f,
                    "Ignore invalid elapsed time before a reversal");
            }

            foreach (var fps in new[] { 30, 60, 120 })
            foreach (var feel in new[] { SteeringFeel.Soft, SteeringFeel.Normal, SteeringFeel.Sport })
            {
                var response = new SteeringResponse();
                var dt = 1f / fps;
                void Feed(float degrees, int frames, float recline = 0f)
                {
                    var radians = degrees * Mathf.Deg2Rad;
                    var plane = Mathf.Cos(recline * Mathf.Deg2Rad);
                    var sample = new Vector3(Mathf.Sin(radians) * plane, -Mathf.Cos(radians) * plane,
                        -Mathf.Sin(recline * Mathf.Deg2Rad));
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

                response.Center();
                Feed(12f, fps / 2, 38f);
                Feed(30f, fps, 38f);
                Require(Mathf.Abs(response.Tilt - right) < .001f, "Reclining the phone must preserve steering travel");
                Require(response.Resolve(true, false, dt) == -1f, "Arrows must override opposite tilt");
                Require(response.Resolve(false, false, dt) == 0f, "Release must not snap into an opposite turn");
                float last = 0f;
                for (int i = 0; i < fps / 3; i++)
                {
                    float value = response.Resolve(false, false, dt);
                    Require(value >= last && value <= response.Tilt && value - last < .17f,
                        "Arrow release must restore tilt progressively");
                    last = value;
                }
                Require(last == response.Tilt, "Tilt must regain full authority after the handoff");
                Require(response.Resolve(false, true, dt) == 1f && response.Resolve(false, false, dt) == response.Tilt,
                    "Matching touch and tilt must preserve the turn");
                Require(response.Resolve(true, true, dt) == 0f, "Opposing arrows must cancel");
                Feed(12f, Mathf.CeilToInt(.13f * fps), 38f);
                Require(response.Tilt == 0f, "Returning to neutral must settle quickly");

                response.Center();
                Feed(0f, fps / 4);
                for (var i = 0; i < fps / 4; i++) response.Sample(Vector3.zero, dt, feel);
                Require(response.SignalLost, "A sensor outage must be visible to the player");
                Feed(0f, fps / 5);
                Require(!response.SignalLost && response.Calibrating, "Calibration needs uninterrupted valid samples");
                Feed(0f, fps / 2);
                response.Sample(new Vector3(float.NaN, 0f, 0f), dt, feel);
                response.Sample(Vector3.up, float.NaN, feel);
                Require(!response.Calibrating && !response.SignalLost && response.Tilt == 0f,
                    "One bad frame must neither disable nor corrupt motion steering");
                response.Center();
                Feed(0f, fps / 2, 90f);
                Feed(50f, fps / 3, 89f);
                Require(response.Tilt == 0f, "Face-up grip must not amplify sensor noise");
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
            foreach (var speed in new[] { 12f, 54f, 90f, 160f, 235f })
            {
                var forward = speed / 3.6f;
                float Yaw(float command, float input, float spin = 0f, bool reverse = false) =>
                    SteeringResponse.YawAcceleration(command, input, 32f * SteeringResponse.WheelFraction(command, speed),
                        reverse ? -forward : forward, 2.8f, spin);

                var rightYaw = Yaw(.6f, 1f);
                Require(rightYaw > .6f && Mathf.Abs(Yaw(-.6f, -1f) + rightYaw) < .0001f,
                    "Both directions need matching turn assistance across the speed range");
                Require(Mathf.Abs(Yaw(.6f, 1f, reverse: true) + rightYaw) < .0001f,
                    "Backing up must invert steering assistance");
                Require(Yaw(.6f, 0f, .25f) < -1f && Yaw(.6f, -1f, .25f) < -1f && Yaw(0f, 0f) == 0f,
                    "Release or reversal should settle the old turn without pulling a straight car");
                Require(Yaw(1f, 1f, 24f / forward + .01f) <= 0f,
                    "Assistance should stop adding yaw beyond the cornering limit");

                foreach (var hz in new[] { 30, 50, 60, 120 })
                {
                    float command = 1f;
                    var steps = Mathf.CeilToInt(.25f * hz);
                    for (var i = 0; i < steps; i++)
                        command = SteeringResponse.Step(command, -1f, speed, 1f / hz, SteeringFeel.Normal);
                    var singleStep = SteeringResponse.Step(1f, -1f, speed, steps / (float)hz, SteeringFeel.Normal);
                    Require(command < -.5f && Mathf.Abs(command - singleStep) < .0001f,
                        "Countersteering should pass half opposite lock in a quarter second at every timestep");
                }
            }
            Debug.Log($"STEERING_QA_PASS checks={checks} 30/60/120 Hz and all steering profiles");
        }
    }
}
