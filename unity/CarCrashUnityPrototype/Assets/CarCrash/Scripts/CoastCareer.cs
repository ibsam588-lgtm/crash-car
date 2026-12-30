using UnityEngine;

namespace CarCrash
{
    // Careers are indexed permanently so content and rewards can be tuned without losing saves.
    public enum CoastGoal { Visit, Speed, Hits, Points, Combo, Launch, Trick, Heat, Escape, Score, Targets, Sprint, Podium, Distance }
    public readonly struct CoastEvent
    {
        public readonly int Index, Target, Route, PaceKmh, DriveTarget;
        public readonly CoastGoal Goal;
        public readonly string Title;
        public bool Trial => Goal is CoastGoal.Sprint or CoastGoal.Podium;
        public bool Course => Trial || Goal is CoastGoal.Targets or CoastGoal.Score;
        public int JumpSpeed => Mathf.Max(35, 5 * Mathf.CeilToInt(Target * .5f));
        public int Reward => 300 + 100 * (Index / 10) + (Index % 10 == 9 ? 200 : 0);
        public string Mode => Trial ? "Street race" : Course ? "Impact Run" : "Free Drive";
        public string Objective => DriveTarget > 0 ? $"{PrimaryObjective} and drive {DriveTarget} m" : PrimaryObjective;
        private string PrimaryObjective => Goal switch
        {
            CoastGoal.Visit => "Follow the route to " + CityRoadNetwork.Places[Route].name,
            CoastGoal.Speed when PaceKmh > 0 => $"Drive {Target} m at {PaceKmh}+ km/h",
            CoastGoal.Speed => $"Reach {Target} km/h",
            CoastGoal.Hits => $"Smash {Target} cars or props",
            CoastGoal.Points => $"Earn {Target:N0} points",
            CoastGoal.Combo => $"Chain {Target} hits",
            CoastGoal.Launch => $"Land a {Target} m jump",
            CoastGoal.Trick when DriveTarget > 0 => "Land a trick",
            CoastGoal.Trick => $"Land {Target} trick" + (Target > 1 ? "s" : "") + "  /  Tap Trick in the air",
            CoastGoal.Heat => Target == 1 ? "Earn a wanted star" : $"Stay in pursuit until you reach {Target} stars",
            CoastGoal.Escape => $"Escape the police {Target} time" + (Target > 1 ? "s" : ""),
            CoastGoal.Score => $"Score {Target} and finish",
            CoastGoal.Targets => $"Hit {Target} targets and finish",
            CoastGoal.Sprint => $"Finish within {Target} seconds",
            CoastGoal.Podium => Target == 1 ? "Beat all three rivals" : $"Finish in the top {Target}",
            _ => $"Drive {Target:N0} m"
        };
        public CoastEvent(int index, string title, CoastGoal goal, int target, int route = 0,
            int paceKmh = 0, int driveTarget = 0)
        {
            Index = index; Title = title; Goal = goal; Target = target; Route = route;
            PaceKmh = paceKmh; DriveTarget = driveTarget;
        }
        public int Progress(CarCrashHudInput game)
        {
            var score = game.scoring;
            return Goal switch
            {
                CoastGoal.Visit => CityRoadNetwork.Arrived(game.vehicle.transform.position, Route) ? 1 : 0,
                CoastGoal.Speed => PaceKmh > 0 ? (int)game.PaceMeters : (int)game.PeakSpeed,
                CoastGoal.Hits => score.Hits,
                CoastGoal.Points => score.Score,
                CoastGoal.Combo => score.Streak.Longest,
                CoastGoal.Launch => (int)game.Coast.LongestJump,
                CoastGoal.Trick => game.Coast.Tricks,
                CoastGoal.Heat => game.Competition.PeakWanted,
                CoastGoal.Escape => game.Competition.Escapes,
                CoastGoal.Score => game.Mission.Score,
                CoastGoal.Targets => game.Mission.Hits,
                CoastGoal.Sprint => Mathf.CeilToInt(game.ElapsedSeconds),
                CoastGoal.Podium => game.Competition.Position,
                _ => (int)game.DriveMeters
            };
        }
        public bool Passed(CarCrashHudInput game)
        {
            if (Course && !game.Mission.Completed) return false;
            if (!Course && (!game.HasDriven || game.Coast.Airborne || game.DriveMeters < DriveTarget)) return false;
            var value = Progress(game);
            return Trial ? value > 0 && value <= Target : value >= Target;
        }
    }

    public static class CoastCareer
    {
        public const int Count = 60;
        public const int PerChapter = 10;
        public static readonly string[] Chapters =
            { "First gear", "Docklands", "Beach circuit", "After hours", "Full throttle", "Apex final" };
        private static readonly CoastEvent[] Events = Build();

        private static CoastEvent[] Build()
        {
            var results = new CoastEvent[Count];
            int n = 0;
            void Add(string title, CoastGoal goal, int target, int route = 0, int pace = 0, int drive = 0)
            {
                results[n] = new CoastEvent(n, title, goal, target, route, pace, drive);
                n++;
            }
            Add("First flight", CoastGoal.Launch, 15, drive: 400);
            Add("Open it up", CoastGoal.Speed, 500, pace: 65);
            Add("Street sweep", CoastGoal.Hits, 5, drive: 450);
            Add("Dock delivery", CoastGoal.Targets, 5, 0);
            Add("Market morning", CoastGoal.Visit, 1, 0);
            Add("First pursuit", CoastGoal.Heat, 1, drive: 450);
            Add("Block party", CoastGoal.Points, 1500, drive: 500);
            Add("Warm tires", CoastGoal.Distance, 600);
            Add("Downtown dash", CoastGoal.Sprint, 98, 1);
            Add("Haul of fame", CoastGoal.Score, 180, 0);

            Add("Night shift", CoastGoal.Visit, 1, 4);
            Add("Rolling start", CoastGoal.Speed, 650, pace: 85);
            Add("Double trouble", CoastGoal.Combo, 2, drive: 500);
            Add("Hot cargo", CoastGoal.Targets, 9, 0);
            Add("Flying freight", CoastGoal.Trick, 1, drive: 450);
            Add("Clear the docks", CoastGoal.Hits, 6, drive: 500);
            Add("Harbor hustle", CoastGoal.Sprint, 92, 0);
            Add("Break away", CoastGoal.Escape, 1);
            Add("Cross town", CoastGoal.Score, 200, 1);
            Add("Port authority", CoastGoal.Podium, 3, 0);

            Add("Boardwalk", CoastGoal.Visit, 1, 2);
            Add("Salt spray", CoastGoal.Distance, 1200);
            Add("Wave rider", CoastGoal.Launch, 26, drive: 500);
            Add("Shore leave", CoastGoal.Targets, 8, 2);
            Add("Wind tunnel", CoastGoal.Speed, 800, pace: 100);
            Add("Summer rush", CoastGoal.Heat, 2);
            Add("Long weekend", CoastGoal.Points, 2500, drive: 550);
            Add("Seafront", CoastGoal.Score, 260, 2);
            Add("Last ferry", CoastGoal.Sprint, 70, 2);
            Add("Head winds", CoastGoal.Podium, 3, 2);

            Add("Park entrance", CoastGoal.Visit, 1, 3);
            Add("Glass houses", CoastGoal.Hits, 10, drive: 600);
            Add("Third strike", CoastGoal.Combo, 3, drive: 600);
            Add("Lights out", CoastGoal.Targets, 12, 1);
            Add("Back streets", CoastGoal.Sprint, 67, 1);
            Add("On the run", CoastGoal.Heat, 3);
            Add("High stakes", CoastGoal.Points, 5000, drive: 700);
            Add("Side hustle", CoastGoal.Trick, 2);
            Add("Crowd pleaser", CoastGoal.Score, 340, 1);
            Add("Closing time", CoastGoal.Podium, 2, 1);

            Add("Berth six", CoastGoal.Visit, 1, 1);
            Add("Ocean drive", CoastGoal.Speed, 1000, pace: 110);
            Add("Round trip", CoastGoal.Distance, 2200);
            Add("Jet stream", CoastGoal.Launch, 38, drive: 750);
            Add("Out of sight", CoastGoal.Escape, 2);
            Add("Palm slalom", CoastGoal.Targets, 14, 2);
            Add("Express lane", CoastGoal.Sprint, 65, 0);
            Add("Stack attack", CoastGoal.Score, 420, 0);
            Add("Pier pressure", CoastGoal.Podium, 2, 2);
            Add("Champion cargo", CoastGoal.Podium, 1, 0);

            Add("Paddock pass", CoastGoal.Visit, 1, 5);
            Add("Circuit breaker", CoastGoal.Targets, 10, 3);
            Add("Four of a kind", CoastGoal.Combo, 4, drive: 800);
            Add("Red alert", CoastGoal.Heat, 4);
            Add("Maximum impact", CoastGoal.Points, 10000, drive: 900);
            Add("Air show", CoastGoal.Trick, 3);
            Add("Down to the wire", CoastGoal.Sprint, 49, 3);
            Add("Marina master", CoastGoal.Score, 450, 2);
            Add("Finish strong", CoastGoal.Score, 400, 3);
            Add("King of the coast", CoastGoal.Podium, 1, 3);
            return results;
        }

        public static CoastEvent Event(int i) => Events[i];
        public static bool Done(int index) => (uint)index < Count && (Mask & (1L << index)) != 0;
        private static long Mask => (uint)CoastWallet.GetInt("Coast.Missions") |
            ((long)CoastWallet.GetInt("Coast.Missions2") << 32);
        public static int Stars(int chapter)
        {
            var bits = (Mask >> (chapter * PerChapter)) & 1023;
            int count = 0;
            for (; bits > 0; bits &= bits - 1) count++;
            return count;
        }
        public static bool Available(int index) => index >= 0 && index < Count &&
            (index < PerChapter || Stars(index / PerChapter - 1) >= 6);
        public static int Recommended
        {
            get
            {
                for (int i = 0; i < Count; i++) if (Available(i) && !Done(i)) return i;
                return Count - 1;
            }
        }
        public static int Complete(int index)
        {
            if (!Available(index) || Done(index)) return 0;
            long earned = Mask | (1L << index);
            CoastWallet.SetInt("Coast.Missions", (int)earned);
            CoastWallet.SetInt("Coast.Missions2", (int)(earned >> 32));
            return Events[index].Reward;
        }
    }
}
