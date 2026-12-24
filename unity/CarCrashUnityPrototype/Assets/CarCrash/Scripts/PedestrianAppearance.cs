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
        private static readonly Color[] Complexions =
        {
            new(.84f,.81f,.79f), new(.81f,.73f,.69f), new(.78f,.69f,.61f),
            new(.72f,.62f,.56f), new(.59f,.49f,.45f), new(.47f,.38f,.35f)
        };
        private static readonly Color[] Suits =
        {
            new(.16f,.23f,.32f), new(.28f,.30f,.31f), new(.39f,.31f,.25f),
            new(.16f,.18f,.19f), new(.18f,.27f,.26f)
        };
        private static readonly Color[] Lenses =
        {
            new(.15f,.27f,.30f), new(.29f,.19f,.13f), new(.17f,.19f,.25f)
        };
        private static Material _tailoring;
        private static readonly int Tint = Shader.PropertyToID("_Color");
        private static readonly int Gloss = Shader.PropertyToID("_Glossiness");
        private readonly Transform _root, _head, _neck;
        private readonly LimbPose _left, _right;
        private readonly float _height;
        private readonly CityPedestrian _dogWalker;
        private float _gaze, _pitch, _leftGrip, _running;
        public float Speed { private get; set; }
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

            var top = Tops[random.Next(Tops.Length)];
            var pants = Bottoms[random.Next(Bottoms.Length)];
            var complexion = Complexions[random.Next(Complexions.Length)];
            if (root.GetComponentInChildren<CityLeashedDog>() != null)
                _dogWalker = root.GetComponent<CityPedestrian>();
            var active = _dogWalker != null || root.name.StartsWith("Jogger");
            var allowProps = !performer && !active && random.Next(3) == 0;
            var suited = Suits[random.Next(Suits.Length)];
            var hair = Color.Lerp(new Color(.28f,.21f,.18f),new Color(.85f,.78f,.70f),(float)random.NextDouble());
            var shop = root.GetComponent<CityStreetActor>()?.shop;
            if (shop != null)
            {
                // Different branches of a business use the same uniform.
                int hash = 0;
                foreach (var c in shop.shop ?? string.Empty) hash = (hash * 31 + c) % Tops.Length;
                top = Tops[hash];
                pants = Bottoms[0];
                suited = Suits[hash % Suits.Length];
            }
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
                        case "Ped_maya_06":
                            if (!active) continue;
                            color = new Color(.58f,.57f,.54f);
                            break;
                        case "Ped_maya_12":
                            if (!active) continue;
                            color = new Color(.245f,.30f,.39f);
                            break;
                        case "Ped_maya_08":
                            color = active ? new Color(1.6f,1.75f,1.85f) : pants * 2.4f;
                            break;
                        case "Ped_harper_09":
                            if (_tailoring == null)
                            {
                                var shader = Resources.Load<Shader>("CoastTailoring");
                                if (shader != null && shader.isSupported)
                                    _tailoring = new Material(shader) { name = "Woven suit", mainTexture = mat.mainTexture };
                            }
                            if (_tailoring == null) continue;
                            slots[i] = _tailoring;
                            renderer.sharedMaterials = slots;
                            color = suited;
                            break;
                        case "Ped_sam_03": case "Ped_maya_01": case "Ped_harper_01":
                            if (mat.name == "Ped_sam_03" && slots.Length == 1 &&
                                renderer is SkinnedMeshRenderer body)
                                FitUnderShirt(body);
                            skin = true;
                            color = complexion;
                            break;
                        default:
                            if (renderer.name == "short01" || renderer.name == "ponytail01")
                                color = renderer.name == "ponytail01" ? hair * 1.55f : hair;
                            else if (renderer.name == "shoes01" || renderer.name == "shoes04")
                                color = Color.Lerp(new Color(.52f,.38f,.24f), Color.white, _phase);
                            else continue;
                            break;
                    }
                    color.a = 1f;
                    renderer.GetPropertyBlock(block, i);
                    block.SetColor(Tint, color);
                    block.SetFloat(Gloss, skin ? .19f : active ? .08f : .22f);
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
            if (!allowProps)
            {
                _left = new LimbPose(bones,"_l");
                _right = new LimbPose(bones,"_r");
            }
            if (shop == null && (performer || random.Next(3) == 0))
                PedestrianEyewear.Fit(root,_head,Character,Lenses[random.Next(Lenses.Length)]);
            // Fit head accessories in the original bind pose. The skinning
            // matrices for non-uniform body scales update at the next pose.
            if (model != root)
            {
                model.localScale = Vector3.Scale(model.localScale, new Vector3(width, _height, width));
                model.localPosition *= _height;
            }
        }

        // Sam's clavicles can poke through his shirt with both elbows up.
        // Pull only the covered skin inward, leaving the animated rig, clothing,
        // head and ragdoll untouched. All instances still share the same mesh.
        private static void FitUnderShirt(SkinnedMeshRenderer body)
        {
            var bones = body.bones;
            for (int i=0;i<bones.Length;i++)
            {
                if (bones[i] == null) continue;
                var name = bones[i].name;
                if (name != "clavicle_l" && name != "clavicle_r" && name != "spine_03") continue;
                var inset = new GameObject("Shirt clearance").transform;
                inset.SetParent(bones[i],false);
                inset.localScale = Vector3.one * .91f;
                bones[i] = inset;
            }
            body.bones = bones;
        }

        // Layer a glance over the sampled motion capture only for close passes.
        // The same cached transform can survive culling, so remove our additive
        // offset before the next pose is sampled.
        private Quaternion _headPose, _neckPose;
        private bool _posed;

        public void Restore()
        {
            _left?.Restore();
            _right?.Restore();
            if (!_posed) return;
            _neck.localRotation = _neckPose;
            _head.localRotation = _headPose;
            _posed = false;
        }

        public void Look(Transform vehicle, bool alerted)
        {
            if (_head == null || _neck == null || Time.deltaTime <= 0f) return;
            var delta = vehicle == null ? Vector3.back * 100f : vehicle.position - _root.position;
            // A visible leash must stay in the hand even when the car is far
            // away (e.g. the cinematic camera is looking up the street).
            if (delta.sqrMagnitude > 25f * 25f && _dogWalker == null)
            {
                _gaze = _pitch = 0f;
                return;
            }
            var dogSide = 0f;
            if (_dogWalker != null)
            {
                // Match CityLeashedDog's handover during a turn at the curb.
                var curb = Vector3.right * Mathf.Sign(_dogWalker.avenueCenterX - _root.position.x);
                dogSide = Vector3.Dot(_root.right,curb) < 0f ? -1f : 1f;
                _leftGrip = Mathf.MoveTowards(_leftGrip, dogSide < 0f ? 1f : 0f, 5f * Time.deltaTime);
            }
            _running = Mathf.MoveTowards(_running, Mathf.InverseLerp(1.7f,2.09f,Speed), 6f * Time.deltaTime);
            var moving = Mathf.InverseLerp(.25f,1.05f,Speed);
            _left?.Swing(_root,-1f,_height,moving,_running,_leftGrip);
            _right?.Swing(_root,1f,_height,moving,_running,_dogWalker != null ? 1f - _leftGrip : 0f);
            var local = _root.InverseTransformDirection(delta);
            var angle = Mathf.Atan2(local.x,local.z) * Mathf.Rad2Deg;
            var watching = Mathf.Abs(angle) < 116f && (alerted ||
                (delta.sqrMagnitude < 14f * 14f && Mathf.Repeat(Time.time + _phase * 5f, 5f) < 1.45f));
            var desired = watching ? Mathf.Clamp(angle,-53f,53f) : 0f;
            bool checkDog = dogSide != 0f && !alerted && !watching &&
                Mathf.Repeat(Time.time + _phase * 5f,5f) > 3.9f;
            AimHead(checkDog ? dogSide * 24f : desired, checkDog ? 26f : 0f, alerted ? 178f : 95f);
        }

        private void AimHead(float yaw, float pitch, float speed)
        {
            if (_head == null || _neck == null) return;
            _gaze = Mathf.MoveTowards(_gaze,yaw,speed * Time.deltaTime);
            _pitch = Mathf.MoveTowards(_pitch,pitch,speed * .75f * Time.deltaTime);
            if (Mathf.Abs(_gaze) + Mathf.Abs(_pitch) < .1f) return;
            _neckPose = _neck.localRotation;
            _headPose = _head.localRotation;
            var turn = Quaternion.AngleAxis(_gaze,Vector3.up) * Quaternion.AngleAxis(_pitch,_root.right);
            _neck.rotation = Quaternion.Slerp(Quaternion.identity,turn,.38f) * _neck.rotation;
            _head.rotation = Quaternion.Slerp(Quaternion.identity,turn,.62f) * _head.rotation;
            _posed = true;
        }

        private sealed class LimbPose
        {
            private readonly Transform _upper, _lower, _hand, _finger, _index, _pinky;
            private readonly Transform _thigh, _knee, _foot;
            private readonly Transform[] _digits = new Transform[8];
            private readonly Quaternion[] _rest = new Quaternion[8];
            private Quaternion _shoulderPose, _elbowPose, _wristPose;
            private Quaternion _hipPose, _kneePose, _anklePose;
            private bool _posing, _legPosed;
            public LimbPose(Transform[] bones, string side)
            {
                var upper = "upperarm" + side;
                var lower = "lowerarm" + side;
                var hand = "hand" + side;
                var finger = "middle_01" + side;
                var index = "index_01" + side;
                var pinky = "pinky_01" + side;
                var ring = "ring_01" + side;
                var thigh = "thigh" + side;
                var knee = "calf" + side;
                var foot = "foot" + side;
                foreach (var bone in bones)
                {
                    var name = bone.name;
                    if (name == upper) _upper = bone;
                    else if (name == lower) _lower = bone;
                    else if (name == hand) _hand = bone;
                    else if (name == finger) _digits[2] = _finger = bone;
                    else if (name == index) _digits[0] = _index = bone;
                    else if (name == pinky) _digits[6] = _pinky = bone;
                    else if (name == ring) _digits[4] = bone;
                    else if (name == thigh) _thigh = bone;
                    else if (name == knee) _knee = bone;
                    else if (name == foot) _foot = bone;
                }
                for (int i = 0; i < _digits.Length; i += 2)
                    if (_digits[i] != null && _digits[i].childCount > 0)
                        _digits[i+1] = _digits[i].GetChild(0);
            }

            public void Restore()
            {
                if (_legPosed)
                {
                    _thigh.localRotation = _hipPose;
                    _knee.localRotation = _kneePose;
                    _foot.localRotation = _anklePose;
                    _legPosed = false;
                }
                if (!_posing) return;
                _upper.localRotation = _shoulderPose;
                _lower.localRotation = _elbowPose;
                _hand.localRotation = _wristPose;
                for (int i=0;i<_digits.Length;i++)
                    if (_digits[i] != null) _digits[i].localRotation = _rest[i];
                _posing = false;
            }

            public void Swing(Transform root, float side, float height, float moving, float run, float grip)
            {
                if (_hand == null || _upper == null || _lower == null || _thigh == null ||
                    _knee == null || moving + grip < .01f) return;
                // Counter-swing from the sampled thigh, retaining the motion clip's
                // timing through turns, acceleration and jog/run cross-fades.
                float pump = Mathf.Clamp(Vector3.Dot(_thigh.position - _knee.position,root.forward)
                    / (.22f * height) + .28f,-1f,1f);
                if (run > .01f && _foot != null)
                {
                    // The retargeted jog sometimes throws the ankle far outside
                    // the hip. Keep its height, forward travel and shoe pitch.
                    var outward = root.right * side;
                    // Jogging places each foot just inside the line of its hip.
                    var flare = Vector3.Dot(_foot.position - _thigh.position,outward) + .018f * height;
                    if (flare > 0f)
                    {
                        _hipPose = _thigh.localRotation;
                        _kneePose = _knee.localRotation;
                        _anklePose = _foot.localRotation;
                        var shoe = _foot.rotation;
                        var goal = _foot.position - outward * (flare * .91f * run);
                        var pole = Vector3.ProjectOnPlane(_knee.position - _thigh.position,
                            _foot.position - _thigh.position).normalized;
                        // Preserve the sampled bend direction at the threshold,
                        // then ease the knee toward the line of travel.
                        var aim = Vector3.Lerp(pole,root.forward + outward * .05f,
                            Mathf.InverseLerp(0f,.085f,flare) * run);
                        _legPosed = Bend(_thigh,_knee,_foot,goal,aim);
                        if (_legPosed) _foot.rotation = shoe;
                    }
                }
                var free = new Vector3(side * (.24f - pump * .04f),1.045f + .08f*pump,.215f + .135f*pump);
                var lead = new Vector3(side * .25f,.975f + .055f*run + .024f*pump,.265f + .035f*pump);
                var armLength = Vector3.Distance(_upper.position,_lower.position)
                    + Vector3.Distance(_lower.position,_hand.position);
                var drop = root.right * (side * .102f) - root.up + root.forward * (.04f + .40f*pump);
                var walk = _upper.position + drop.normalized * (.98f * armLength);
                var handsFree = Vector3.Lerp(walk,root.TransformPoint(free * height),run);
                Reach(root,Vector3.Lerp(handsFree,root.TransformPoint(lead * height),grip),side,
                    Mathf.Max(moving,grip),grip,run);
            }

            // Solve either limb with the sampled lengths and a preferred elbow
            // or knee direction. No stretching or assumed FBX bone axes.
            private static bool Bend(Transform start, Transform joint, Transform end, Vector3 goal, Vector3 bias)
            {
                var origin = start.position;
                var direction = goal - origin;
                var a = Vector3.Distance(origin,joint.position);
                var b = Vector3.Distance(joint.position,end.position);
                if (a < .03f || b < .03f || direction.sqrMagnitude < .001f) return false;
                float d = Mathf.Clamp(direction.magnitude, Mathf.Abs(a-b) + .001f, a+b-.001f);
                direction.Normalize();
                var bend = Vector3.ProjectOnPlane(bias,direction).normalized;
                float along = (a*a - b*b + d*d) / (2f*d);
                var offset = direction * along + bend * Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
                start.rotation = Quaternion.FromToRotation(joint.position - origin,offset) * start.rotation;
                joint.rotation = Quaternion.FromToRotation(end.position - joint.position,
                    origin + direction * d - joint.position) * joint.rotation;
                return true;
            }

            public Vector3 Reach(Transform root, Vector3 goal, float side, float weight = 1f, float grip = -1f, float run = 0f)
            {
                if (_upper == null || _lower == null || _hand == null) return goal;
                _shoulderPose = _upper.localRotation;
                _elbowPose = _lower.localRotation;
                _wristPose = _hand.localRotation;
                // Keep the free elbow clear of the torso on the backswing.
                var bias = grip < 0f ? root.right * (side * .48f) - root.up :
                    root.right * (side * (.28f + .23f * run)) - root.up * (1f - .6f * run) - root.forward;
                if (!Bend(_upper,_lower,_hand,goal,bias)) return goal;
                for (int i=0;i<_digits.Length;i++)
                    if (_digits[i] != null) _rest[i] = _digits[i].localRotation;
                _posing = true;
                if (_finger != null && _index != null && _pinky != null)
                {
                    // Use the knuckles to measure the palm normal on both mirrored rigs.
                    // Turning the forearm with the wrist avoids a twist at the cuff.
                    var forward = _finger.position - _hand.position;
                    var palm = Vector3.Cross(forward, (_index.position - _pinky.position) * side);
                    var desired = root.forward - root.right * side * .22f + root.up * .24f;
                    var forearm = (_hand.position - _lower.position).normalized;
                    var normal = root.up;
                    if (grip >= 0f)
                    {
                        normal = -root.right * side;
                        desired = Vector3.Slerp(forearm,root.forward,.32f * Mathf.Max(grip,run));
                    }
                    float roll = Vector3.SignedAngle(Vector3.ProjectOnPlane(palm,forearm),
                        Vector3.ProjectOnPlane(normal,forearm), forearm);
                    var twist = Quaternion.AngleAxis(.55f * roll, forearm);
                    _lower.rotation = twist * _lower.rotation;
                    var basis = Quaternion.LookRotation(twist * forward, twist * palm);
                    _hand.rotation = Quaternion.LookRotation(desired,normal) * Quaternion.Inverse(basis) * _hand.rotation;
                    var axis = Vector3.Cross(desired,normal);
                    var curl = grip < 0f ? 5f : Mathf.Lerp(Mathf.Lerp(5f,21f,run),42f,grip);
                    for (int i=0;i<_digits.Length;i++)
                    {
                        var digit = _digits[i];
                        if (digit == null) continue;
                        float bend = curl * (.85f + .05f*i) * weight;
                        digit.rotation = Quaternion.AngleAxis(bend,axis) * digit.rotation;
                    }
                }
                if (weight < 1f)
                {
                    _upper.localRotation = Quaternion.Slerp(_shoulderPose,_upper.localRotation,weight);
                    _lower.localRotation = Quaternion.Slerp(_elbowPose,_lower.localRotation,weight);
                    _hand.localRotation = Quaternion.Slerp(_wristPose,_hand.localRotation,weight);
                }
                return _hand.position;
            }
        }

        public void Juggle(Transform[] props)
        {
            // The hands cradle the ball for the first 20% of each beat.
            if (Time.deltaTime <= 0f) return;
            const float beat = 1.01f, hold = .20f, flight = beat * (1f - hold);
            var time = Time.time / beat + _phase;
            var left = Palm(_left,-1f,time);
            var right = Palm(_right,1f,time);
            var focus = Vector3.zero;
            var total = 0f;
            for (var i=0; i<props.Length; i++)
            {
                var t = Mathf.Repeat(time + 2f*i/props.Length,2f);
                var u = Mathf.InverseLerp(hold,1f,Mathf.Repeat(t,1f));
                var arc = u*(1f-u);
                var ball = Vector3.Lerp(left,right,t < 1 ? u : 1f-u);
                props[i].position = ball + arc * (_root.up * (4.905f * flight * flight)
                    + _root.forward * (t < 1 ? .26f : -.26f));
                // Follow the high part of the cascade, smoothly passing attention
                // from the descending ball to the next rising one.
                float weight = arc * arc * arc * arc;
                focus += (props[i].position - _root.position) * weight;
                total += weight;
            }
            if (total > .00001f && _head != null)
            {
                var target = _root.InverseTransformDirection(focus / total + _root.position - _head.position);
                AimHead(Mathf.Clamp(target.x * 95f,-18f,18f),Mathf.Clamp(-target.y * 72f,-21f,6f),90f);
            }
        }

        private Vector3 Palm(LimbPose arm, float side, float time)
        {
            var cycle = ((time - .10f) * 1.5f + (side > 0 ? .5f : 0)) * 2f * Mathf.PI;
            var goal = new Vector3(side * (.245f - .056f * Mathf.Sin(cycle)),
                1.135f - .062f * Mathf.Cos(cycle), .275f - .016f * Mathf.Cos(cycle));
            return arm.Reach(_root,_root.TransformPoint(goal * _height),side)
                + _root.forward * .073f + _root.up * .096f - _root.right * (side * .016f);
        }
    }
}
