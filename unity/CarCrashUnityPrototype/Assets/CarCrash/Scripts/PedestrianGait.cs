using System;
using System.Collections.Generic;
using UnityEngine;

namespace CarCrash
{
    internal sealed class PedestrianGait
    {
        private static readonly Dictionary<string, MotionClips> Clips = new(StringComparer.OrdinalIgnoreCase);

        private readonly Animation _animation;
        private readonly PedestrianAppearance _appearance;
        private readonly AnimationState _idle;
        private readonly AnimationState _walk;
        private readonly AnimationState _jog;
        private readonly AnimationState _run;
        private readonly float _walkMetersPerSecond, _jogMetersPerSecond, _runMetersPerSecond;
        private readonly float _stride, _phase;
        private AnimationState _playing;

        private readonly struct MotionClips
        {
            public readonly AnimationClip Idle, Jog, Run;

            public MotionClips(string character)
            {
                Idle = Load(character + "-idle_standing");
                Jog = Load(character + "-jog");
                Run = Load(character + "-run");
            }

            private static AnimationClip Load(string name)
            {
                foreach (var clip in Resources.LoadAll<AnimationClip>("PedestrianMotion/" + name))
                    if (clip.legacy && !clip.name.StartsWith("__preview__", StringComparison.Ordinal)) return clip;
                return null;
            }
        }

        public PedestrianGait(Animation animation, AnimationClip walkClip, float walkMetersPerSecond, PedestrianAppearance appearance)
        {
            _animation = animation;
            _appearance = appearance;
            _phase = appearance.Phase;
            _stride = appearance.Stride;
            _walk = AddState(walkClip, "Walk");
            var character = appearance.Character;
            // Median backward speed of the planted toe in the three imported
            // clips, measured on each scaled prefab. Match it to ground speed.
            (_walkMetersPerSecond, _jogMetersPerSecond, _runMetersPerSecond) = character switch
            {
                "maya" => (1.16f, 2.49f, 4.00f),
                "sam" => (1.20f, 2.58f, 4.14f),
                "harper" => (1.76f, 2.89f, 4.65f),
                _ => (Mathf.Max(.1f, walkMetersPerSecond), 3f, 4.5f)
            };
            if (character != null)
            {
                if (!Clips.TryGetValue(character, out var clips))
                    Clips.Add(character, clips = new MotionClips(character));
                _idle = AddState(clips.Idle, "Idle");
                _jog = AddState(clips.Jog, "Jog");
                _run = AddState(clips.Run, "Run");
            }

            SetSpeed(0f);
        }

        private AnimationState AddState(AnimationClip clip, string alias)
        {
            if (clip == null) return null;
            if (_animation[alias] == null) _animation.AddClip(clip, alias);
            var state = _animation[alias];
            state.wrapMode = WrapMode.Loop;
            return state;
        }

        public void SetSpeed(float speed)
        {
            _appearance.Speed = speed;
            var runThreshold = _playing == _run ? 3.12f : 3.46f;
            var jogThreshold = _playing == _jog ? 1.82f : 2.09f;
            var state = speed < (_playing == _idle ? .4f : .25f) && _idle != null ? _idle :
                speed > runThreshold && _run != null ? _run :
                speed > jogThreshold && _jog != null ? _jog : _walk;
            if (state == null) return;

            var pace = state == _run ? _runMetersPerSecond : state == _jog ? _jogMetersPerSecond : _walkMetersPerSecond;
            state.speed = state == _idle ? .93f + _phase * .14f : Mathf.Clamp(speed / (pace * _stride), .15f, 1.32f);
            if (_playing == state) return;

            var previous = _playing;
            _playing = state;
            if (!_animation.enabled) return;
            if (previous == null || !_animation.IsPlaying(previous.name))
            {
                _animation.Play(state.name);
                state.normalizedTime = _phase;
                return;
            }
            var phase = state != _idle && previous != _idle ? Mathf.Repeat(previous.normalizedTime, 1f) : _phase;
            _animation.CrossFade(state.name, .16f);
            state.normalizedTime = phase;
        }

        public void SetVisible(bool visible)
        {
            if (_animation.enabled == visible) return;
            _animation.enabled = visible;
            if (visible && _playing != null)
            {
                _animation.Play(_playing.name);
                _playing.normalizedTime = _phase;
            }
        }

        public static float FacingSpeed(ref Quaternion heading, Vector3 destination, float pace, float turnRate, float step)
        {
            if (destination.sqrMagnitude < .04f) return 0f;
            var target = Quaternion.LookRotation(destination);
            heading = Quaternion.RotateTowards(heading, target, turnRate * step);
            var alignment = Mathf.Clamp01((Vector3.Dot(heading * Vector3.forward, destination.normalized) - .2f) / .8f);
            return pace * alignment * Mathf.Lerp(.32f, 1f, Mathf.Clamp01(destination.magnitude / 1.1f));
        }
    }
}
