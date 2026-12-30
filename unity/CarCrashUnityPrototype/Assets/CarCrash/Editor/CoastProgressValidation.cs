using System;
using System.Collections.Generic;
using CarCrash;
using UnityEngine;

namespace CarCrashEditor
{
    // Run in a fresh process with -batchmode -quit -executeMethod
    // CarCrashEditor.CoastProgressValidation.Validate. The wallet uses only
    // its in-memory sandbox here. No player preferences or saved scenes change.
    public static class CoastProgressValidation
    {
        public static void Validate()
        {
            Require(Application.isBatchMode && !Application.isPlaying, "Use a batch editor outside Play mode");
            ValidateCareer();
            ValidateRoadProgress();
            ValidateDaily();
            ValidateWallet();
            Require(CarCrashHudInput.FreeDriveReward(0, 100000, 0, 0, 0, 200) == 1200,
                "Five-star escape is still paid after hitting the base cap");
            Require(CarCrashHudInput.FreeDriveReward(1, 100, 0, 0, 1, 0) == 0,
                "A bust cannot turn the base reward negative");
            Require(TimeTrialCareer.Format(45.005f) == "00:45.01" &&
                TimeTrialCareer.Medal(TimeTrialCareer.Levels[0],45.005f) == "Silver", "Race clock agrees with medal cutoff");
            Debug.Log("[Coast progress] PASS 60 missions, chapter unlocks, masks, daily rewards, wallet and garage");
        }

        private static void Require(bool pass, string description)
        {
            if (!pass) throw new InvalidOperationException("[Coast progress] " + description);
        }

        private static void ValidateCareer()
        {
            Require(CoastCareer.Count == 60 && CoastCareer.PerChapter == 10 && CoastCareer.Chapters.Length == 6,
                "Unexpected career size");
            Require(!CoastCareer.Available(-1) && !CoastCareer.Available(60) && CoastCareer.Complete(60) == 0,
                "Out-of-range missions must stay locked");
            var titles = new HashSet<string>();
            var goals = new HashSet<CoastGoal>();
            var total = 0;
            for (var i = 0; i < CoastCareer.Count; i++)
            {
                var entry = CoastCareer.Event(i);
                var chapter = i / CoastCareer.PerChapter;
                var offset = i % CoastCareer.PerChapter;
                var next = (chapter + 1) * CoastCareer.PerChapter;
                Require(entry.Index == i && !string.IsNullOrWhiteSpace(entry.Title) && titles.Add(entry.Title),
                    "Missing or duplicate mission " + i);
                goals.Add(entry.Goal);
                ValidateTarget(entry);
                Require(CoastCareer.Available(i) && !CoastCareer.Done(i) && CoastCareer.Recommended == i,
                    "Wrong recommendation or availability for " + entry.Title);
                if (next < CoastCareer.Count)
                {
                    Require(CoastCareer.Available(next) == (offset >= 6), "Chapter unlock threshold " + chapter);
                    if (offset < 6) Require(CoastCareer.Complete(next) == 0 && !CoastCareer.Done(next),
                        "Locked mission awarded stars");
                }
                var reward = CoastCareer.Complete(i);
                Require(reward == 300 + 100 * chapter + (offset == 9 ? 200 : 0) && reward == entry.Reward,
                    "Incorrect payout for " + entry.Title);
                total += reward;
                Require(CoastCareer.Done(i) && CoastCareer.Stars(chapter) == offset + 1 && CoastCareer.Complete(i) == 0,
                    "Completion or duplicate payout for " + entry.Title);
                // Check every bit around the signed low word and high word transition.
                for (var bit = 0; bit < CoastCareer.Count; bit++)
                    Require(CoastCareer.Done(bit) == (bit <= i), $"Mission {i} corrupted bit {bit}");
            }

            Require(total == 34200 && goals.Count == Enum.GetValues(typeof(CoastGoal)).Length,
                "Incorrect payout total or unrepresented goal");
            Require(CoastWallet.GetInt("Coast.Missions") == -1 && CoastWallet.GetInt("Coast.Missions2") == 0x0fffffff,
                "Completed save must contain exactly 60 bits");
            Require(CoastCareer.Recommended == 59 && CoastCareer.Available(59), "Final event unavailable for replay");
            for (var i = 0; i < CoastCareer.Chapters.Length; i++)
                Require(CoastCareer.Stars(i) == 10, "Chapter lost a star " + i);
        }

        private static void ValidateTarget(CoastEvent entry)
        {
            var target = entry.Target;
            Require(target > 0 && entry.Route >= 0, "Invalid target for " + entry.Title);
            if (entry.Goal == CoastGoal.Visit)
                Require(entry.Route < CityRoadNetwork.Places.Length && target == 1 &&
                    CityRoadNetwork.InsideWorld(CityRoadNetwork.Places[entry.Route].position), "Bad destination");
            if (entry.Trial)
            {
                Require(entry.Route < TimeTrialCareer.Levels.Length, "Missing trial for " + entry.Title);
                var route = TimeTrialCareer.Levels[entry.Route];
                Require(entry.Goal == CoastGoal.Sprint ? target >= route.Gold && target < route.TimeLimit : target <= 4,
                    "Impossible race target for " + entry.Title);
            }
            else if (entry.Course)
            {
                Require(entry.Route < ImpactCourse.Catalog.Length, "Missing impact course");
                var course = ImpactCourse.Catalog[entry.Route];
                var points = 0;
                foreach (var item in course.Targets) points += ImpactTargetSpec.Points[(int)item.Kind];
                Require(target <= (entry.Goal == CoastGoal.Score ? points : course.Targets.Length),
                    "More points or hits than available on " + entry.Title);
            }
            // Free Drive has no time limit. Repeatable jumps, escapes and smashes
            // can accumulate. Check the bounded objectives against their limits.
            if (entry.Goal == CoastGoal.Speed)
                Require(entry.PaceKmh > 0 && entry.PaceKmh <= 118 && target >= 500,
                    "Speed mission needs sustained distance within the stock Atlas speed limit");
            else Require(entry.PaceKmh == 0, "Only speed missions should measure pace");
            if (entry.Goal is CoastGoal.Hits or CoastGoal.Points or CoastGoal.Combo or CoastGoal.Launch)
                Require(entry.DriveTarget >= 400, "One crash or ramp could clear " + entry.Title);
            if (entry.Course || entry.Goal == CoastGoal.Visit)
                Require(entry.DriveTarget == 0, "Route finish must not depend on additional travel");
            if (entry.Goal == CoastGoal.Heat) Require(target <= 5, "Too many wanted levels");
            if (entry.Goal == CoastGoal.Launch)
            {
                // 35 km/h engages the ramp. Longer jumps require a faster run-up.
                // Stock Free Drive reaches 90 km/h on the straight approach.
                const float stockApproach = 90f / 3.6f;
                float lift = Mathf.Lerp(7.1f,8.4f,(90f-35f)/90f);
                Require(target <= stockApproach * (2f * lift / 9.81f), "Jump exceeds stock approach range");
            }
            Require(!string.IsNullOrWhiteSpace(entry.Objective), "Missing instructions for " + entry.Title);
        }

        private static void ValidateRoadProgress()
        {
            var progress = new RoadProgress();
            var position = Vector3.zero;
            void Move(Vector3 velocity, float gas = 1f, bool grounded = true, bool brake = false)
            {
                position += velocity * .02f;
                progress.Sample(position, Vector3.forward, velocity, grounded, gas, brake, .02f, 65);
            }
            var fast = Vector3.forward * 25f;
            for (int i = 0; i < 100; i++) Move(fast, 0);
            Move(fast);
            Move(Vector3.right * 30f);
            Move(Vector3.up * 30f);
            Move(-fast);
            position += Vector3.forward * 125;
            Move(fast);
            Move(fast, grounded: false);
            Move(fast, brake: true);
            Require(progress.Meters == 0 && progress.PaceMeters == 0 && progress.PeakKmh == 0,
                "Idle, slide, flight, reverse, recovery or braking counted as driving");
            Move(fast);
            for (int i = 0; i < 100; i++) Move(fast);
            Require(progress.AtPace && Mathf.Abs(progress.PaceMeters - 50f) < .01f,
                "A sustained 90 km/h should advance the pace counter by 50 m in two seconds");
            Move(Vector3.forward * 10f);
            Require(!progress.AtPace && Mathf.Abs(progress.PaceMeters - 50f) < .01f && progress.Meters > 50f,
                "Driving below the target must preserve qualifying metres");
            progress.Interrupt();
            Move(fast);
            Move(fast);
            Require(Mathf.Abs(progress.PaceMeters - 50.5f) < .01f, "Pace did not resume after recovery");
            for (int i = 0; i < 100; i++) Move(fast, 0);
            var stopped = progress.Meters;
            Move(fast, 0);
            Require(!progress.AtPace && progress.Meters == stopped, "Passive movement continued after lifting");
            var daily = CoastDaily.Task(2, 2);
            Require(daily.Goal == CoastGoal.Speed && daily.PaceKmh == 0 && daily.Target == 90,
                "Daily speed goal must still use a validated peak, not career metres");
        }

        private static void ValidateDaily()
        {
            var utc = DateTime.UtcNow;
            var day = CoastDaily.Today;
            Require(day >= utc.Date.Ticks / TimeSpan.TicksPerDay && day <= DateTime.UtcNow.Date.Ticks / TimeSpan.TicksPerDay,
                "Daily boundary must use UTC");
            for (var i = 0; i < 8; i++)
            {
                var date = day + i;
                var expected = 200 + i % 7 * 50;
                var before = CoastWallet.Balance;
                Require(CoastDaily.CanClaim(date) && CoastDaily.Streak(date) == i % 7 + 1 &&
                    CoastDaily.Prize(date) == expected && CoastDaily.Claim(date) == expected, "Streak day " + i);
                Require(!CoastDaily.CanClaim(date) && CoastDaily.Claim(date) == 0 && CoastDaily.Claim(date - 1) == 0 &&
                    CoastWallet.Balance == before + expected, "Duplicate claim or clock rollback " + i);
            }
            Require(CoastDaily.Claim(day + 9) == 200 && CoastDaily.Streak(day + 9) == 1, "Missed day did not reset");
            var rotation = new HashSet<CoastGoal>();
            for (var date = day; date < day + 5; date++)
            {
                rotation.Add(CoastDaily.Task(date, 2).Goal);
                Require(CoastDaily.Record(date, -1, int.MaxValue) == 0 && CoastDaily.Record(date, 3, int.MaxValue) == 0,
                    "Invalid challenge slot paid out");
                for (var slot = 0; slot < 3; slot++)
                {
                    var target = CoastDaily.Task(date, slot).Target;
                    var before = CoastWallet.Balance;
                    Require(CoastDaily.Progress(date, slot) == 0 && CoastDaily.Record(date, slot, -1) == 0,
                        "New day inherited progress");
                    Require(CoastDaily.Record(date, slot, target - 1) == 0 && CoastDaily.Record(date, slot, 0) == 0 &&
                        CoastDaily.Progress(date, slot) == target - 1, "Partial challenge paid out or regressed");
                    Require(CoastDaily.Record(date, slot, target + 1) == 200 && CoastDaily.Record(date, slot, target + 2) == 0 &&
                        CoastDaily.Progress(date, slot) == target && CoastDaily.Record(date - 1, slot, target + 1) == 0,
                        "Incorrect or duplicate challenge reward");
                    Require(CoastWallet.Balance == before, "Challenge should pay only when run rewards are banked");
                }
            }
            Require(rotation.Count == 4, "Daily challenge rotation is incomplete");
        }

        private static void ValidateWallet()
        {
            CoastWallet.SetInt("CarCrash.Coins", -20);
            Require(CoastWallet.Balance == 0 && !CoastWallet.TrySpend(1), "Negative wallet");
            CoastWallet.Credit(int.MaxValue);
            CoastWallet.Credit(1);
            CoastWallet.Credit(-1);
            Require(CoastWallet.Balance == int.MaxValue && !CoastWallet.TrySpend(0) && !CoastWallet.TrySpend(-1) &&
                CoastWallet.TrySpend(int.MaxValue) && CoastWallet.Balance == 0, "Wallet overflow or invalid spend");

            var shell = new GameObject("Batch garage QA");
            shell.SetActive(false);
            try
            {
                var garage = shell.AddComponent<VehicleGarage>();
                var ids = new[] { "switchback", "monarch", "solstice", "bulwark", "undertow", "velocity" };
                var prices = new[] { 1500, 2000, 2500, 3250, 4000, 5000 };
                for (var i = 0; i < ids.Length; i++)
                {
                    var ride = new GarageVehicle { id = ids[i], premium = true };
                    garage.vehicles = new[] { ride };
                    CoastWallet.Credit(prices[i] - 1);
                    Require(GarageEconomy.Price(ride) == prices[i] && !garage.TryPurchaseCurrent() &&
                        !garage.TryTune(GaragePart.Engine) && CoastWallet.Balance == prices[i] - 1, "Purchase limit " + ids[i]);
                    CoastWallet.Credit(1);
                    Require(garage.TryPurchaseCurrent() && GarageEconomy.Owns(ride) && CoastWallet.Balance == 0,
                        "Exact-price purchase " + ids[i]);
                    CoastWallet.Credit(prices[i]);
                    Require(!garage.TryPurchaseCurrent() && CoastWallet.TrySpend(prices[i]), "Repeat purchase " + ids[i]);
                }
                var stock = new GarageVehicle { id = "roadbreaker" };
                garage.vehicles = new[] { stock };
                Require(GarageEconomy.Owns(stock) && GarageEconomy.Price(stock) == 0 && !garage.TryPurchaseCurrent(),
                    "Stock car ownership");
                foreach (GaragePart part in Enum.GetValues(typeof(GaragePart)))
                {
                    for (var step = 1; step <= 3; step++)
                    {
                        var cost = 250 * step;
                        CoastWallet.Credit(cost - 1);
                        Require(GarageEconomy.Cost(stock, part) == cost && !garage.TryTune(part), "Upgrade overdraw");
                        CoastWallet.Credit(1);
                        Require(garage.TryTune(part) && GarageEconomy.Level(stock, part) == step &&
                            CoastWallet.Balance == 0, "Upgrade cost or level " + part);
                    }
                    CoastWallet.Credit(1000);
                    Require(GarageEconomy.Cost(stock, part) == 0 && !garage.TryTune(part) && CoastWallet.TrySpend(1000),
                        "Paid past max upgrade " + part);
                }
                Require(stock.topSpeed == 216 && stock.acceleration > 8 && stock.steering == 35 &&
                    stock.impactResistance > .3f, "Performance did not improve");
                var damage = shell.AddComponent<CrashScoring>();
                damage.RegisterSceneryDamage(Vector3.zero, 115f);
                Require(Mathf.Abs(damage.Damage - 9.5f * (1f - stock.DamageReduction)) < .001f,
                    "Damage applied differs from the garage protection gauge");
                for (var hit = 0; hit < 24; hit++) damage.RegisterSceneryDamage(Vector3.zero, 115f);
                Require(damage.PowerLimited && damage.PowerLoss > .5f, "Heavy damage should limit power");
            }
            finally { UnityEngine.Object.DestroyImmediate(shell); }
        }
    }
}
