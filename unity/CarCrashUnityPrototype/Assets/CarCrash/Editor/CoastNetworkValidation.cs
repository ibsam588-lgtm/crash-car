using System;
using System.Diagnostics;
using System.Net;
using System.Threading;
using CarCrash;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace CarCrashEditor
{
    // Run with -executeMethod CarCrashEditor.CoastNetworkValidation.Validate.
    // ValidateHost and ValidateGuest can also run in two processes on the same machine.
    public static class CoastNetworkValidation
    {
        public static void Validate() => Run(true, true);
        public static void ValidateHost() => Run(true, false);
        public static void ValidateGuest() => Run(false, true);

        private static void Run(bool host, bool guest)
        {
            // CoastDuel.Dispose sends a final packet using Unity's clock. Keep
            // the test in that clock domain even in an already-running editor.
            var origin = Time.realtimeSinceStartup;
            using var server = host ? new Peer(true, origin) : null;
            using var client = guest ? new Peer(false, origin) : null;
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < 16)
            {
                var now = origin + (float)clock.Elapsed.TotalSeconds;
                var serverDone = server == null || server.Tick(now);
                var clientDone = client == null || client.Tick(now);
                if (serverDone && clientDone)
                {
                    Debug.Log($"Coast UDP validation passed (host={host}, guest={guest})");
                    return;
                }
                Thread.Sleep(5);
            }
            throw new TimeoutException("Coast UDP loopback did not complete both sessions.");
        }

        private sealed class Peer : IDisposable
        {
            private const int Code = 6182;
            private readonly bool _host;
            private readonly float _wrongCodeUntil;
            private CoastDuel _duel;
            private float _restartAt, _joinedAt, _doneAt;
            private bool _wrongCode, _second, _sync, _firstUpdate, _moving, _finished, _done;

            public Peer(bool host, float now)
            {
                _host = host;
                _wrongCode = !host;
                _wrongCodeUntil = now + .6f;
                Open(now);
            }

            private void Open(float now)
            {
                _duel = new CoastDuel(_host ? null : IPAddress.Loopback, _wrongCode ? Code + 1 : Code,
                    _wrongCode ? 9 : _host ? 1 : 2, _host ? 2 : 0, now);
            }

            public bool Tick(float now)
            {
                if (_done) return true;
                if (_duel == null && now < _restartAt) return false;
                if (_duel == null) Open(now);
                var remaining = _duel.Remaining(now);
                var rolling = _duel.Started && remaining <= 0f;
                // Independent processes have distinct local clocks. During countdown
                // exchange the predicted green-light time on one monotonic clock.
                var wall = (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;
                var green = (float)((wall + remaining) % 300);
                var position = rolling ? new Vector3(_host ? 12f : -12f, 0f, 30f - remaining * 10f)
                    : new Vector3(_duel.Started ? green : 0f, 0f, _duel.Started ? -200f : -100f);
                _duel.Tick(now, position, _host ? 31 : 157, _host ? 88 : 69, !rolling ? 0 : remaining < -.4f ? 2 : 1);
                if (_wrongCode)
                {
                    Require(!_duel.Started && _duel.Rival == 0, "Wrong PIN accepted");
                    if (now > _wrongCodeUntil)
                    {
                        _duel.Dispose();
                        _wrongCode = false;
                        Open(now);
                    }
                    return false;
                }

                Require(_duel.Rival != 9, "Host paired with wrong PIN");
                if (!_second)
                {
                    // Leave an active session, then reuse the host port immediately.
                    if (_duel.Started && _joinedAt == 0) _joinedAt = now;
                    if (_host && _joinedAt > 0) Require(now - _joinedAt < 2f, "Leave packet missed");
                    if (_host ? !_duel.Disconnected : !_duel.Started) return false;
                    Require(_joinedAt > 0, "Disconnected before joining");
                    _duel.Dispose();
                    _duel = null;
                    _second = true;
                    _restartAt = now + (_host ? 0f : .5f);
                    return false;
                }

                Require(!_duel.Disconnected, "Disconnected during race");
                if (!_duel.Started) return false;
                Require(_duel.Course == 2 && _duel.Rival == (_host ? 2 : 1), "Course or car mismatch");
                if (_duel.Position.z == -200f)
                {
                    var difference = Math.Abs((wall + _duel.Remaining(now)) % 300 - _duel.Position.x);
                    Require(Math.Min(difference, 300 - difference) < .15, "Countdown drift exceeded 150 ms");
                    _sync = true;
                }
                if (_duel.Gates == 1) _firstUpdate = _duel.Position.z >= 30f && _duel.Position.z < 35f;
                if (_duel.Gates == 2 && _duel.Position.z > 35f)
                {
                    Require(_duel.Position.x == (_host ? -12f : 12f) && _duel.Speed == (_host ? 69 : 88)
                        && _duel.Yaw == (_host ? 157 : 31), "Rival telemetry incorrect");
                    _moving = true;
                }
                if (!_finished && _duel.Remaining(now) < -1f)
                {
                    Require(_sync && _firstUpdate && _moving, "Missing countdown or live movement");
                    _duel.Finish(_host ? 30.25f : 32.75f);
                    _finished = true;
                }
                if (!_finished || _duel.RivalTime < 0) return false;
                Require(_duel.RivalTime == (_host ? 32.75f : 30.25f), "Incorrect finish time");
                if (_doneAt == 0) _doneAt = now + .25f;
                return _done = now >= _doneAt;
            }

            private static void Require(bool value, string failure)
            {
                if (!value) throw new InvalidOperationException(failure);
            }

            public void Dispose() => _duel?.Dispose();
        }
    }
}
