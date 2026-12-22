using System;
using UnityEngine;

namespace CarCrash
{
    // Keep one UTC day of progress. Old saves cannot pay for the same date twice.
    public static class CoastDaily
    {
        public static int Today => (int)(DateTime.UtcNow.Date.Ticks / TimeSpan.TicksPerDay);
        public static int Streak(int day)
        {
            var last = CoastWallet.GetInt("Coast.Login");
            var streak = CoastWallet.GetInt("Coast.Streak");
            return day <= last ? streak : day == last + 1 ? streak % 7 + 1 : 1;
        }
        public static int Prize(int day) => 150 + 50 * Streak(day);
        public static bool CanClaim(int day) => day > CoastWallet.GetInt("Coast.Login");
        public static int Claim(int day)
        {
            if (!CanClaim(day)) return 0;
            int prize = Prize(day);
            CoastWallet.SetInt("Coast.Streak", Streak(day));
            CoastWallet.SetInt("Coast.Login", day);
            CoastWallet.Credit(prize);
            return prize;
        }
        public static CoastEvent Task(int day, int slot)
        {
            if (slot == 0) return new CoastEvent(-1, "Daily race", CoastGoal.Sprint, 1);
            if (slot == 1) return new CoastEvent(-1, "Wrecking crew", CoastGoal.Hits, 4 + day % 5);
            return (day % 4) switch
            {
                0 => new CoastEvent(-1, "Getaway", CoastGoal.Escape, 1),
                1 => new CoastEvent(-1, "High roller", CoastGoal.Trick, 1),
                2 => new CoastEvent(-1, "Open road", CoastGoal.Speed, 90),
                _ => new CoastEvent(-1, "City tour", CoastGoal.Distance, 800)
            };
        }
        public static int Progress(int day, int slot) => (uint)slot < 3 && CoastWallet.GetInt("Coast.Day") == day
            ? CoastWallet.GetInt("Coast.Challenge" + slot) : 0;

        public static int Record(int day, int slot, int value)
        {
            var last = CoastWallet.GetInt("Coast.Day");
            if ((uint)slot >= 3 || last > day || value <= 0) return 0;
            if (day > last)
            {
                for (var i = 0; i < 3; i++) CoastWallet.SetInt("Coast.Challenge" + i, 0);
                CoastWallet.SetInt("Coast.Day", day);
            }
            var best = Progress(day, slot);
            var target = Task(day, slot).Target;
            if (best >= target || value <= best) return 0;
            CoastWallet.SetInt("Coast.Challenge" + slot, Mathf.Min(value, target));
            return value >= target ? 200 : 0;
        }
    }
}
