using UnityEngine;
using UnityEngine.Rendering;

namespace CarCrash
{
    public static class VehicleCabinOccupant
    {
        private const string DriverName = "Cabin driver";
        private const float CabinShade = .79f;
        private const string CharacterKey = "CarCrash.Driver.Character";
        private const string OutfitKey = "CarCrash.Driver.Outfit";
        private const string HelmetKey = "CarCrash.Driver.Helmet";
        internal static readonly string[] Characters = { "Sam", "Harper", "Maya" };
        internal static readonly string[] Outfits = { "Original", "Lagoon", "Sunset", "Cobalt", "Ivory" };
        internal static readonly Color[] Fabrics =
        {
            Color.white, new Color32(49, 215, 176, 255), new Color32(254, 90, 62, 255),
            new Color32(74, 128, 246, 255), new Color32(251, 237, 207, 255)
        };
        private static readonly GameObject[] Models = new GameObject[Characters.Length];
        public static int Character => Mathf.Clamp(CoastWallet.GetInt(CharacterKey), 0, Characters.Length - 1);
        public static int Outfit => Mathf.Clamp(CoastWallet.GetInt(OutfitKey), 0, Outfits.Length - 1);
        public static bool Helmet => CoastWallet.GetInt(HelmetKey, 1) != 0;

        internal static void ToggleHelmet()
        {
            CoastWallet.SetInt(HelmetKey, Helmet ? 0 : 1);
            if (!Application.isBatchMode) PlayerPrefs.Save();
        }

        internal static bool SaveLook(int outfit, int character)
        {
            if ((uint)character >= Characters.Length || (uint)outfit >= Outfits.Length) return false;
            CoastWallet.SetInt(CharacterKey, character);
            CoastWallet.SetInt(OutfitKey, outfit);
            if (!Application.isBatchMode) PlayerPrefs.Save();
            return true;
        }

        public static void InstallPlayer(Transform chassis, string vehicleId, bool refresh = false)
        {
            var driver = chassis.Find(DriverName);
            if (refresh && driver != null)
            {
                driver.gameObject.SetActive(false);
                driver.SetParent(null);
                Object.Destroy(driver.gameObject);
                driver = null;
            }
            if (driver == null) driver = Create(chassis, false);
            if (driver != null)
                driver.SetLocalPositionAndRotation(HeadPosition(vehicleId), Quaternion.identity);
        }

        public static void InstallTraffic(Transform chassis, Vector3 velocity, float chassisMass)
        {
            if (chassis.Find(DriverName) != null) return;
            var driver = Create(chassis, true);
            if (driver == null) return;

            // The traffic builder uses each road car's stock mass for all of its liveries.
            var vehicleId = chassisMass >= 2200f ? "pickup" : chassisMass >= 1750f ? "suv" : chassisMass >= 1440f ? "apex" : "roadbreaker";
            var heading = Vector3.ProjectOnPlane(velocity, Vector3.up);
            var localHeading = heading.sqrMagnitude > .01f ? chassis.InverseTransformDirection(heading.normalized) : Vector3.forward;
            var rotation = Quaternion.LookRotation(localHeading);
            driver.SetLocalPositionAndRotation(rotation * HeadPosition(vehicleId), rotation);
        }

        // Each model uses a head-centered origin. Keep the face within the glass and the
        // shoulders behind the dashboard. The monster shares the pickup cab 1.2 m higher.
        private static Vector3 HeadPosition(string vehicleId) => vehicleId switch
        {
            "apex" or "velocity" => new(-.33f, .99f, .03f),
            "suv" => new(-.413f, 1.47f, .29f),
            "pickup" or "bulwark" => new(-.436f, 1.59f, .59f),
            "hauler" => new(-.494f, 2.06f, 2.54f),
            "monster" => new(-.436f, 2.79f, .59f),
            _ => new(-.35f, 1.095f, .09f)
        };

        internal static Transform Create(Transform chassis, bool traffic)
        {
            // Vary commuters consistently across sessions without advancing the
            // simulation's random number sequence or changing the player's profile.
            uint identity = 0;
            if (traffic)
                foreach (var letter in chassis.name) identity = unchecked(identity * 31u + letter);
            var character = traffic ? (int)(identity % (uint)Characters.Length) : Character;
            var outfit = traffic ? (int)((identity / 7u) % (uint)Outfits.Length) : Outfit;
            if (Models[character] == null)
                Models[character] = Resources.Load<GameObject>("CabinDrivers/" + Characters[character]);
            if (Models[character] == null) return null;

            var seat = new GameObject(DriverName).transform;
            seat.SetParent(chassis, false);
            // Keep the model import's orientation under the seat anchor.
            var driver = Object.Instantiate(Models[character], seat, false);
            driver.name = Characters[character];
            var baseColor = Shader.PropertyToID("_Color");
            var block = new MaterialPropertyBlock();
            var renderers = driver.GetComponentsInChildren<MeshRenderer>();
            foreach (var renderer in renderers)
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                var materials = renderer.sharedMaterials;
                for (var index = 0; index < materials.Length; index++)
                {
                    var material = materials[index];
                    if (material == null || !material.HasProperty(baseColor)) continue;
                    var color = material.GetColor(baseColor);
                    block.Clear();
                    if (material.name is "Ped_sam_03" or "Ped_maya_01" or "Ped_harper_01")
                    {
                        block.SetFloat("_Glossiness", .21f);
                        color *= new Color(1.09f, 1.015f, .97f, 1f);
                    }
                    // Neutralize each garment's baked tint while retaining the original folds and seams.
                    if (outfit != 0) color = material.name switch
                    {
                        "Ped_sam_12" => Fabrics[outfit] * new Color(1.6f, 1.6f, .8f),
                        "Ped_harper_09" => Fabrics[outfit] * new Color(3f, 3f, 3f),
                        "Ped_maya_10" => Fabrics[outfit] * new Color(1.3f, 3f, 1.5f),
                        _ => color
                    };
                    block.SetColor(baseColor, new Color(color.r * CabinShade, color.g * CabinShade, color.b * CabinShade, color.a));
                    renderer.SetPropertyBlock(block, index);
                }
            }
            if (!traffic && Helmet) DriverHelmet.Fit(seat,character,outfit);
            if (chassis != null) seat.gameObject.AddComponent<DriverPosture>().Bind(chassis, traffic);
            if (traffic)
            {
                // A distant occupant is sub-pixel through the glass. Save the extra material passes.
                var detail = seat.gameObject.AddComponent<LODGroup>();
                detail.SetLODs(new[] { new LOD(.027f, renderers) });
                detail.RecalculateBounds();
            }
            return seat;
        }
    }
}
