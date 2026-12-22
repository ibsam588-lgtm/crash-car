using UnityEngine;

namespace CarCrash
{
    // A free-drive streak is separate from the physics chain reactions a single
    // crash can trigger. Use simulation time so pausing never costs a streak.
    public sealed class SmashStreak
    {
        public const float Window = 5f;
        private float _expires;
        private int _hits;
        public int Longest { get; private set; }
        public int BonusPoints { get; private set; }
        public float Remaining(float now) => Mathf.Clamp01((_expires - now) / Window);
        public int Count(float now) => now < _expires ? _hits : 0;
        public float Multiplier(float now) => 1f + Mathf.Clamp(Count(now) - 1, 0, 8) * .25f;

        public int AddHit(float now, int points)
        {
            _hits = Count(now) + 1;
            _expires = now + Window;
            Longest = Mathf.Max(Longest, _hits);
            var adjusted = Mathf.RoundToInt(points * Multiplier(now));
            BonusPoints += adjusted - points;
            return adjusted;
        }
    }
}
