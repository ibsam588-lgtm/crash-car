using UnityEngine;

namespace CarCrash
{
    // Apply individual looks to the three skinned source characters without
    // cloning any of the crowd's textures, meshes or materials.
    internal sealed class PedestrianAppearance
    {
        private static readonly Color[] Tops =
        {
            new(.15f,.49f,.49f), new(.71f,.30f,.20f), new(.34f,.45f,.65f),
            new(.53f,.21f,.33f), new(.76f,.57f,.27f), new(.31f,.40f,.28f),
            new(.24f,.29f,.37f), new(.64f,.54f,.49f), new(.43f,.34f,.55f)
        };
        private static readonly Color[] Bottoms =
        {
            new(.13f,.16f,.22f), new(.25f,.30f,.36f), new(.34f,.28f,.23f),
            new(.17f,.19f,.18f), new(.37f,.37f,.36f)
        };
        private static readonly int Tint = Shader.PropertyToID("_Color");
        private static readonly int Gloss = Shader.PropertyToID("_Glossiness");
        private readonly Transform _root, _head, _neck;
        private readonly Arm _left, _right;
        private readonly float _height;
        private float _gaze;
        private readonly float _phase;
        public float Phase => _phase;
        public float Stride { get; }
        public float Pace { get; }
        public string Character { get; }

        public PedestrianAppearance(Transform root, Animation animation, bool performer = false)
        {
            _root = root;
            var p = root.position;
            // Stable for a given location and independent of physics and particle randomness.
            var seed = Mathf.RoundToInt(p.x * 41f) ^ (Mathf.RoundToInt(p.z * 89f) * 397);
            var random = new System.Random(seed);
            _phase = (float)random.NextDouble();
            _height = Stride = .955f + .09f * (float)random.NextDouble();
            Pace = .95f + .10f * (float)random.NextDouble();
            var width = .95f + .10f * (float)random.NextDouble();
            var model = animation.transform;
            if (model != root)
            {
                model.localScale = Vector3.Scale(model.localScale, new Vector3(width, _height, width));
                model.localPosition *= _height;
            }

            var top = Tops[random.Next(Tops.Length)];
            var pants = Bottoms[random.Next(Bottoms.Length)];
            var complexion = Color.Lerp(new Color(.72f,.59f,.53f), new Color(.98f,.93f,.89f), (float)random.NextDouble());
            var allowProps = !performer && root.GetComponentInChildren<CityLeashedDog>() == null
                && !root.name.StartsWith("Jogger") && random.Next(3) == 0;
            var block = new MaterialPropertyBlock();
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            {
                if (!allowProps && (renderer.name == "Phone" || renderer.name == "Briefcase"))
                    renderer.forceRenderingOff = true;
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    var mat = slots[i];
                    if (mat == null) continue;
                    // Counter the plum cloth and charcoal suit's baked dye, keeping
                    // their woven patterns and the light shirt collar intact.
                    var skin = false;
                    Color color;
                    switch (mat.name)
                    {
                        case "Ped_sam_12": color = top; break;
                        case "Ped_sam_11": color = pants; break;
                        case "Ped_maya_10": color = top * new Color(1.65f, 3.1f, 1.72f); break;
                        case "Ped_maya_08": color = pants * 2.4f; break;
                        case "Ped_harper_09":
                            color = Color.Lerp(pants,top,.28f) * 4.3f;
                            color /= Mathf.Max(1f, color.maxColorComponent / 1.32f);
                            break;
                        case "Ped_sam_03": case "Ped_maya_01": case "Ped_harper_01":
                            skin = true;
                            color = complexion;
                            break;
                        default: continue;
                    }
                    color.a = 1f;
                    renderer.GetPropertyBlock(block, i);
                    block.SetColor(Tint, color);
                    block.SetFloat(Gloss, skin ? .29f : .22f);
                    renderer.SetPropertyBlock(block, i);
                }
            }
            var bones = model.GetComponentsInChildren<Transform>(true);
            foreach (var bone in bones)
            {
                var name = bone.name;
                if (name == "head") _head = bone;
                else if (name == "neck_01") _neck = bone;
                else if (name.Contains("anatomical body.rig") && name.IndexOf(' ') > 0)
                    Character = name[..name.IndexOf(' ')].ToLowerInvariant();
            }
            if (performer)
            {
                _left = new Arm(bones,"_l");
                _right = new Arm(bones,"_r");
            }
        }

        // Layer a glance over the sampled motion capture only for close passes.
        // The same cached transform can survive culling, so remove our additive
        // offset before the next pose is sampled.
        private Quaternion _headPose, _neckPose;
        private bool _posed;

        public void Restore()
        {
            if (!_posed) return;
            _neck.localRotation = _neckPose;
            _head.localRotation = _headPose;
            _posed = false;
        }

        public void Look(Transform vehicle, bool alerted)
        {
            if (_head == null || _neck == null || vehicle == null || Time.deltaTime <= 0f) return;
            var delta = vehicle.position - _root.position;
            if (delta.sqrMagnitude > 25f * 25f) { _gaze = 0f; return; }
            var local = _root.InverseTransformDirection(delta);
            var angle = Mathf.Atan2(local.x,local.z) * Mathf.Rad2Deg;
            var watching = Mathf.Abs(angle) < 116f && (alerted ||
                (delta.sqrMagnitude < 14f * 14f && Mathf.Repeat(Time.time + _phase * 5f, 5f) < 1.45f));
            var desired = watching ? Mathf.Clamp(angle,-53f,53f) : 0f;
            _gaze = Mathf.MoveTowards(_gaze, desired, (alerted ? 178f : 95f) * Time.deltaTime);
            if (Mathf.Abs(_gaze) < .1f) return;
            _neckPose = _neck.localRotation;
            _headPose = _head.localRotation;
            _neck.rotation = Quaternion.AngleAxis(_gaze * .38f, Vector3.up) * _neck.rotation;
            _head.rotation = Quaternion.AngleAxis(_gaze * .62f, Vector3.up) * _head.rotation;
            _posed = true;
        }

        private sealed class Arm
        {
            private readonly Transform _upper, _lower, _hand, _finger;
            public Arm(Transform[] bones, string side)
            {
                var upper = "upperarm" + side;
                var lower = "lowerarm" + side;
                var hand = "hand" + side;
                var finger = "middle_01" + side;
                foreach (var bone in bones)
                {
                    if (bone.name == upper) _upper = bone;
                    if (bone.name == lower) _lower = bone;
                    if (bone.name == hand) _hand = bone;
                    if (bone.name == finger) _finger = bone;
                }
            }

            // Solve the elbow with the actual upper arm and forearm lengths.
            // No stretching the skeleton or assuming a particular FBX bone axis.
            public Vector3 Reach(Transform root, Vector3 goal, float side)
            {
                if (_upper == null || _lower == null || _hand == null) return goal;
                var shoulder = _upper.position;
                var direction = goal - shoulder;
                var a = Vector3.Distance(shoulder,_lower.position);
                var b = Vector3.Distance(_lower.position,_hand.position);
                if (a < .03f || b < .03f || direction.sqrMagnitude < .001f) return goal;
                float d = Mathf.Clamp(direction.magnitude, Mathf.Abs(a-b) + .001f, a+b-.001f);
                direction.Normalize();
                var elbowPlane = Vector3.ProjectOnPlane(root.right * (side * .48f) - root.up, direction).normalized;
                float along = (a*a - b*b + d*d) / (2f*d);
                var elbow = shoulder + direction * along + elbowPlane * Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
                _upper.rotation = Quaternion.FromToRotation(_lower.position - shoulder, elbow - shoulder) * _upper.rotation;
                _lower.rotation = Quaternion.FromToRotation(_hand.position - _lower.position,
                    shoulder + direction * d - _lower.position) * _lower.rotation;
                if (_finger != null)
                    _hand.rotation = Quaternion.FromToRotation(_finger.position - _hand.position,
                        root.forward - root.right * side * .3f + root.up * .32f) * _hand.rotation;
                return _hand.position;
            }
        }

        public void Juggle(Transform[] props)
        {
            var time = Time.time * 1.38f + _phase;
            // Three alternating throws. Both hands are in the catch pose when a ball lands.
            var left = Palm(_left,-1f,time);
            var right = Palm(_right,1f,time);
            for (var i=0; i<props.Length; i++)
            {
                var t = Mathf.Repeat(time + 2f*i/props.Length,2f);
                var u = Mathf.Repeat(t,1f);
                var arc = 4f*u*(1f-u);
                var ball = Vector3.Lerp(left,right,t < 1 ? u : 1f-u);
                props[i].position = ball + arc * (_root.up * .68f + _root.forward * (t < 1 ? .065f : -.065f));
            }
        }

        private Vector3 Palm(Arm arm, float side, float time)
        {
            var cycle = (time * 1.5f + (side > 0 ? .5f : 0)) * 2f * Mathf.PI;
            var goal = new Vector3(side * (.285f + .046f * Mathf.Cos(cycle)),
                1.025f + .072f * Mathf.Sin(cycle), .31f + .023f * Mathf.Sin(cycle));
            return arm.Reach(_root,_root.TransformPoint(goal * _height),side)
                + _root.forward * .068f + _root.up * .089f;
        }
    }
}
