using UnityEngine;

namespace CarCrash
{
    internal sealed class MotionSteering
    {
        private const string PreferenceKey = "CarCrash.MotionSteering";
        private ScreenOrientation _orientation;
        private readonly SteeringResponse _response = new();

        public bool Available { get; } = Application.isMobilePlatform && SystemInfo.supportsAccelerometer;
        public bool Enabled { get; private set; }
        public bool Calibrating => Enabled && _response.Calibrating;
        public bool SignalLost => Enabled && _response.SignalLost;
        public float Value => Enabled ? _response.Tilt : 0f;
        public float Resolve(bool left, bool right, float dt) => _response.Resolve(left, right, dt);

        public MotionSteering()
        {
            Enabled = Available && PlayerPrefs.GetInt(PreferenceKey, 0) == 1;
            if (Enabled) ConfigureSensor();
        }

        public void SetEnabled(bool enabled)
        {
            if (!Available || Enabled == enabled) return;
            Enabled = enabled;
            PlayerPrefs.SetInt(PreferenceKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
            if (enabled) ConfigureSensor();
            else _response.Center();
        }

        private void ConfigureSensor()
        {
            // Unity's legacy input already rotates acceleration into screen coordinates.
            Input.compensateSensors = true;
            _orientation = ResolveOrientation();
            Center();
        }

        public void Center()
        {
            if (!Enabled) return;
            _response.Center();
        }

        public void Step(float deltaTime, SteeringFeel feel)
        {
            if (!Enabled) return;
            var orientation = ResolveOrientation();
            if (orientation != _orientation)
            {
                _orientation = orientation;
                Center();
            }

            _response.Sample(Input.acceleration, deltaTime, feel);
        }

        private ScreenOrientation ResolveOrientation()
        {
            var screen = Screen.orientation;
            if (screen is ScreenOrientation.Portrait or ScreenOrientation.PortraitUpsideDown
                or ScreenOrientation.LandscapeLeft or ScreenOrientation.LandscapeRight) return screen;

            // With auto-rotation enabled, keep the last resolved direction when the device is face-up.
            if (Screen.width > Screen.height)
            {
                return Input.deviceOrientation switch
                {
                    DeviceOrientation.LandscapeLeft => ScreenOrientation.LandscapeLeft,
                    DeviceOrientation.LandscapeRight => ScreenOrientation.LandscapeRight,
                    _ => _orientation == ScreenOrientation.LandscapeRight
                        ? ScreenOrientation.LandscapeRight : ScreenOrientation.LandscapeLeft
                };
            }
            return Input.deviceOrientation switch
            {
                DeviceOrientation.Portrait => ScreenOrientation.Portrait,
                DeviceOrientation.PortraitUpsideDown => ScreenOrientation.PortraitUpsideDown,
                _ => _orientation == ScreenOrientation.PortraitUpsideDown
                    ? ScreenOrientation.PortraitUpsideDown : ScreenOrientation.Portrait
            };
        }
    }
}
