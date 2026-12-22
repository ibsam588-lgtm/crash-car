using UnityEngine;

namespace CarCrash
{
    internal sealed partial class VehicleDetailKit
    {
        // Match the nose and intake stations of the six authored shells in create_premium_garage.
        private void FitFrontAirDam(string id, Material graphite, Material alloy)
        {
            var (z, y, halfWidth) = id switch
            {
                "velocity" => (2.29f, .48f, .80f),
                "bulwark" => (2.72f, .91f, .87f),
                "solstice" => (2.40f, .55f, .76f),
                "switchback" => (2.06f, .68f, .74f),
                "undertow" => (2.48f, .58f, .78f),
                "monarch" => (2.495f, .63f, .79f),
                _ => default
            };
            if (z <= 0) return;
            var front = new AtlasMesh();
            var lower = y - .31f;
            var electric = id == "undertow";
            var pickup = id == "bulwark";
            // Carry the splitter back into the body instead of leaving daylight between it
            // and the bumper. The EV gets a closed chin with an edge in brushed alloy.
            front.Loft(graphite,
                AtlasMesh.Section(halfWidth, lower, y - .126f, .04f, z - .138f),
                AtlasMesh.Section(halfWidth * .98f, lower, y - .14f, .033f, z - .01f),
                AtlasMesh.Section(halfWidth * .89f, lower, y - .20f, .017f, z + .048f));
            if (!electric && !pickup)
            {
                for (var row = 0; row < 3; row++)
                    front.Box(0, y - .199f + row * .046f, z + .061f, .87f, .009f, .012f, .002f, alloy);
            }
            else if (electric)
                front.Box(0, y - .26f, z + .05f, 1.31f, .018f, .025f, .006f, alloy);
            foreach (var sign in new[] {-1f, 1f})
            {
                var x = sign * halfWidth * .78f;
                if (id != "switchback" && !pickup)
                {
                    front.Box(x, y - .205f, z + .029f, .227f, .173f, .066f, .021f, graphite);
                    for (int slat = 0; slat < 3; slat++)
                        front.Box(x, y - .244f + slat * .04f, z + .066f, .168f, .009f, .011f, .003f, alloy);
                }
                if (!pickup)
                    front.Box(sign * halfWidth * .588f, lower + .071f, z + .036f, .032f, .14f, .085f, .01f, graphite);
            }
            BuildAtlasMesh("Front air dam and louvers", front);
        }
    }
}
