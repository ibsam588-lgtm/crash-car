using UnityEngine;

namespace CarCrash
{
    public enum GaragePart { Engine, Handling, Armor }

    public static class GarageEconomy
    {
        public const int MaxLevel = 3;
        private static string OwnedKey(GarageVehicle ride) => "CarCrash.Owned." + ride.id;
        private static string LevelKey(GarageVehicle ride, GaragePart part) => "CarCrash.Tune." + ride.id + "." + part;

        public static bool Owns(GarageVehicle ride) => ride != null &&
            (!ride.premium || CoastWallet.GetInt(OwnedKey(ride)) == 1);

        public static int Price(GarageVehicle ride) => ride?.premium != true ? 0 : ride.id switch
        {
            "switchback" => 1500,
            "monarch" => 2000,
            "solstice" => 2500,
            "bulwark" => 3250,
            "undertow" => 4000,
            "velocity" => 5000,
            _ => 0
        };

        public static int Level(GarageVehicle ride, GaragePart part) => ride == null ? 0 :
            Mathf.Clamp(CoastWallet.GetInt(LevelKey(ride, part)), 0, MaxLevel);

        public static int Cost(GarageVehicle ride, GaragePart part)
        {
            if (!Owns(ride) || (uint)part > (uint)GaragePart.Armor) return 0;
            var level = Level(ride, part);
            return level < MaxLevel ? 250 * (level + 1) : 0;
        }

        internal static bool TryPurchase(GarageVehicle ride)
        {
            if (Owns(ride) || !CoastWallet.TrySpend(Price(ride))) return false;
            CoastWallet.SetInt(OwnedKey(ride), 1);
            if (!Application.isBatchMode) PlayerPrefs.Save();
            return true;
        }

        internal static bool TryTune(GarageVehicle ride, GaragePart part)
        {
            if (!CoastWallet.TrySpend(Cost(ride, part))) return false;
            CoastWallet.SetInt(LevelKey(ride, part), Level(ride, part) + 1);
            if (!Application.isBatchMode) PlayerPrefs.Save();
            Improve(ride, part);
            return true;
        }

        // Called once, after variants are cloned from the untouched factory specifications.
        internal static void Restore(GarageVehicle ride)
        {
            if (!Owns(ride)) return;
            for (var part = GaragePart.Engine; part <= GaragePart.Armor; part++)
            {
                var level = Level(ride, part);
                for (var i = 0; i < level; i++) Improve(ride, part);
            }
        }

        internal static void Improve(GarageVehicle ride, GaragePart part)
        {
            switch (part)
            {
                case GaragePart.Engine:
                    ride.topSpeed += 8f;
                    ride.acceleration += .5f;
                    break;
                case GaragePart.Handling:
                    ride.steering += 2f;
                    break;
                case GaragePart.Armor:
                    // Preserve meaningful gains for heavier vehicles at each paid level.
                    ride.impactResistance += (1f - ride.impactResistance) * .23f;
                    break;
            }
        }
    }
}
