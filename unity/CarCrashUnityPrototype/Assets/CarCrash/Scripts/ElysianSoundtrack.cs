using UnityEngine;

namespace CarCrash
{
    public sealed class ElysianSoundtrack : MonoBehaviour
    {
        public const string PreferenceKey = "CarCrash.MusicEnabled";
        public const string EffectsPreferenceKey = "CarCrash.EffectsEnabled";
        public const string AdaptivePreferenceKey = "CarCrash.AdaptiveMusic";

        private static ElysianSoundtrack _instance;
        private AudioSource _coast, _chase;
        private bool _started;
        private bool _appPaused;
        private float _blend, _level = .32f;
        private double _startTime;

        public bool MusicEnabled { get; private set; }
        public bool EffectsEnabled { get; private set; }
        public bool AdaptiveMusic { get; private set; }
        internal bool GameplayEffectsAllowed => EffectsEnabled && !_appPaused && Time.timeScale > 0f;

        public static ElysianSoundtrack GetOrCreate()
        {
            if (_instance == null)
                _instance = new GameObject("Elysian soundtrack").AddComponent<ElysianSoundtrack>();
            return _instance;
        }

        private void Awake()
        {
            DontDestroyOnLoad(gameObject);
            EffectsEnabled = PlayerPrefs.GetInt(EffectsPreferenceKey, 1) == 1;
            // Start the local Windows player with music muted. Respect an explicit
            // choice on later launches and keep effects independent.
            int musicDefault = Application.platform == RuntimePlatform.WindowsPlayer ? 0 : 1;
            MusicEnabled = PlayerPrefs.GetInt(PreferenceKey, musicDefault) == 1;
            AdaptiveMusic = PlayerPrefs.GetInt(AdaptivePreferenceKey, 0) == 1;
            // Set the initial mix before scheduling the first audio buffer.
            _blend = AdaptiveMusic ? 0f : 1f;
            _coast = CreateTrack("CoastlineOverdrive");
            _chase = CreateTrack("ChaseVelocity");
            RefreshPlayback();
        }

        private AudioSource CreateTrack(string track)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = Resources.Load<AudioClip>("Audio/" + track);
            source.spatialBlend = 0f;
            source.loop = true;
            source.volume = 0f;
            return source;
        }

        internal void UpdateMix(CarCrashHudInput game)
        {
            if (_appPaused) return;
            var paused = game.Phase == CarCrashHudInput.RunPhase.Paused;
            var driving = game.Phase is CarCrashHudInput.RunPhase.Driving or CarCrashHudInput.RunPhase.Countdown;
            var playChase = !AdaptiveMusic || ((driving || paused) && (game.IsMission || game.Competition.WantedLevel > 0));
            // Two beats into a pursuit and one bar back to cruising at 128 BPM.
            // The music clock stays independent of impact slow motion.
            var dt = Time.unscaledDeltaTime;
            var volume = paused ? .13f : driving ? .25f : .32f;
            var targetBlend = playChase ? 1f : 0f;
            if (_level == volume && _blend == targetBlend) return;
            _blend = Mathf.MoveTowards(_blend, targetBlend, dt * (128f / 60f) / (playChase ? 2f : 4f));
            _level = Mathf.MoveTowards(_level, volume, dt * .6f);
            ApplyMix();
        }

        private void ApplyMix()
        {
            var angle = _blend * Mathf.PI * .5f;
            _coast.volume = _blend >= 1f ? 0f : _level * Mathf.Cos(angle);
            _chase.volume = _level * Mathf.Sin(angle);
        }

        public void SetAdaptiveMusic(bool enabled)
        {
            if (AdaptiveMusic == enabled) return;
            AdaptiveMusic = enabled;
            PlayerPrefs.SetInt(AdaptivePreferenceKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
        }

        public void SetMusicEnabled(bool enabled)
        {
            if (MusicEnabled == enabled) return;
            MusicEnabled = enabled;
            PlayerPrefs.SetInt(PreferenceKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
            RefreshPlayback();
        }

        public void SetEffectsEnabled(bool enabled)
        {
            if (EffectsEnabled == enabled) return;
            EffectsEnabled = enabled;
            PlayerPrefs.SetInt(EffectsPreferenceKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
        }

        private void OnApplicationPause(bool paused)
        {
            _appPaused = paused;
            RefreshPlayback();
        }

        private void RefreshPlayback()
        {
            ApplyMix();
            if (!MusicEnabled || _appPaused)
            {
                if (!_started) return;
                // A fast mute can arrive before the first scheduled audio buffer.
                if (AudioSettings.dspTime < _startTime)
                {
                    _coast.Stop();
                    _chase.Stop();
                    _started = false;
                    return;
                }
                _coast.Pause();
                _chase.Pause();
            }
            else if (_started)
            {
                _coast.UnPause();
                _chase.UnPause();
            }
            else
            {
                // Both two-minute loops start on the same downbeat. Only their
                // gains change when a race or chase starts, even across scenes.
                _startTime = AudioSettings.dspTime + .1;
                _coast.PlayScheduled(_startTime);
                _chase.PlayScheduled(_startTime);
                _started = true;
            }
        }
    }
}
