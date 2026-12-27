using UnityEngine;

namespace CarCrash
{
    [DefaultExecutionOrder(50)]
    public sealed class CityLeashedDog : MonoBehaviour
    {
        public Rigidbody owner;
        public Transform[] legs;
        public Transform tail;
        public LineRenderer leash;
        private Transform _hand, _knuckle;
        private Transform _left, _leftKnuckle;
        private float _leftGrip;
        private Transform[] _joints;
        private Vector3[] _rest;
        private CityPedestrian _walker;
        private readonly Collider[] _fixtures = new Collider[12];
        private float _nextLook;
        private bool _narrow;
        private Vector3 _offset, _position, _velocity;
        private Quaternion _rotation;
        private float _step, _stride, _trot;

        private void Awake()
        {
            if (owner == null) return;
            _offset = owner.transform.InverseTransformPoint(transform.position);
            _position = transform.position;
            _rotation = transform.rotation;
            _walker = owner.GetComponent<CityPedestrian>();
            if (leash != null)
            {
                leash.positionCount = 9;
                leash.numCornerVertices = 2;
                leash.widthMultiplier = .009f;
                int coat = Mathf.Abs(Mathf.RoundToInt(owner.position.x * 13 + owner.position.z * 7)) % 3;
                _joints = CompanionSkin.Create(transform, coat);
                if (_joints != null)
                {
                    foreach (Transform child in transform)
                        if (child != leash.transform && System.Array.IndexOf(_joints, child) < 0)
                            child.gameObject.SetActive(false);
                    _rest = new Vector3[_joints.Length];
                    for (int i = 0; i < _rest.Length; i++) _rest[i] = _joints[i].localPosition;
                }
            }
            var model = owner.GetComponentInChildren<Animation>();
            if (model == null) return;
            model.cullingType = AnimationCullingType.AlwaysAnimate;
            foreach (var bone in model.GetComponentsInChildren<Transform>())
            {
                if (bone.name == "hand_r") _hand = bone;
                if (bone.name == "middle_01_r") _knuckle = bone;
                if (bone.name == "hand_l") _left = bone;
                if (bone.name == "middle_01_l") _leftKnuckle = bone;
            }
        }

        private void LateUpdate()
        {
            var deltaTime = Time.deltaTime;
            if (owner == null || leash == null || !leash.enabled || deltaTime <= 0f) return;
            // Keep the dog on the open side of the walk in either direction.
            var curb = _walker == null ? owner.transform.right :
                Vector3.right * Mathf.Sign(_walker.avenueCenterX - owner.position.x);
            var lead = Mathf.Min(.62f,owner.linearVelocity.magnitude * .14f);
            var target = owner.transform.position + curb * Mathf.Abs(_offset.x)
                + owner.transform.forward * (_offset.z + lead);
            target.y = owner.transform.position.y;
            if (_walker != null)
            {
                float side = -curb.x;
                float lane = Mathf.Clamp((target.x - _walker.avenueCenterX) * side, 9.98f, 11.32f);
                // Walk single file by raised palm beds. The collision box is
                // wider than the tree trunk, so probe the paving at paw height.
                if (Time.time >= _nextLook)
                {
                    _nextLook = Time.time + .1f;
                    var probe = new Vector3(_walker.avenueCenterX + side * lane, .295f, target.z);
                    int count = Physics.OverlapBoxNonAlloc(probe, new Vector3(.19f,.09f,1.85f), _fixtures,
                        Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                    _narrow = false;
                    for (int i = 0; i < count; i++)
                    {
                        if (_fixtures[i].attachedRigidbody == owner || _fixtures[i].bounds.max.y < .21f) continue;
                        _narrow = true;
                        break;
                    }
                }
                if (_narrow)
                {
                    target += owner.transform.forward * .41f;
                    lane = Mathf.Clamp((owner.transform.position.x - _walker.avenueCenterX) * side, 10.05f, 11.75f);
                }
                target.x = _walker.avenueCenterX + side * lane;
            }
            var previous = _position;
            // Reserve snapping for owner relocation. During normal turns, slow
            // the paws until the chest has turned towards the return path.
            if ((_position - target).sqrMagnitude > 9f)
            {
                _position = target;
                _rotation = owner.transform.rotation;
                _velocity = Vector3.zero;
                previous = target;
            }
            var next = Vector3.SmoothDamp(_position, target, ref _velocity, .16f, 7f, deltaTime);
            var movement = Vector3.ProjectOnPlane(next - previous, Vector3.up) / deltaTime;
            var facing = movement.sqrMagnitude > .0324f ? movement : Vector3.ProjectOnPlane(owner.transform.forward, Vector3.up);
            if (facing.sqrMagnitude > .01f)
                _rotation = Quaternion.RotateTowards(_rotation, Quaternion.LookRotation(facing), 495f * deltaTime);
            var alignment = Vector3.Dot(_rotation * Vector3.forward, movement.normalized);
            _position = Vector3.Lerp(previous, next, Mathf.InverseLerp(-.1f, .85f, alignment));
            _position.y = target.y;
            var pace = Vector3.ProjectOnPlane(_position - previous, Vector3.up).magnitude / deltaTime;
            transform.SetPositionAndRotation(_position, _rotation);
            _trot = Mathf.MoveTowards(_trot, Mathf.InverseLerp(1.05f,2.45f,pace), 2.7f * deltaTime);
            var strideLength = Mathf.Lerp(.51f,.93f,Mathf.InverseLerp(.75f,4.3f,pace));
            _step = Mathf.Repeat(_step + deltaTime * Mathf.Min(pace / strideLength,4.65f), 1f);
            _stride = Mathf.MoveTowards(_stride, Mathf.InverseLerp(.04f,.55f,pace), 6f*deltaTime);
            var wag = Mathf.Sin(Time.time*8.1f) * Mathf.Lerp(26f,12f,_stride);
            if (_joints != null) Pose(strideLength, wag);
            else
            {
                for (var i=0;i<legs.Length;i++)
                {
                    var phase=_step*2f*Mathf.PI+((i==0||i==3)?0f:Mathf.PI);
                    legs[i].localRotation=Quaternion.Euler(Mathf.Sin(phase)*_stride*25f,0f,0f);
                }
                tail.localRotation=Quaternion.Euler(0f,wag,0f);
            }
            var hand = _hand == null ? owner.transform.TransformPoint(new Vector3(.30f,.92f,.03f)) : _hand.position;
            if (_knuckle != null) hand = Vector3.Lerp(hand,_knuckle.position,.78f);
            if (_left != null)
            {
                float grip = Vector3.Dot(owner.transform.right,curb) < 0f ? 1f : 0f;
                _leftGrip = Mathf.MoveTowards(_leftGrip,grip,deltaTime * 5f);
                var other = _leftKnuckle != null ? Vector3.Lerp(_left.position,_leftKnuckle.position,.78f) : _left.position;
                hand = Vector3.Lerp(hand,other,_leftGrip);
            }
            var tie = new Vector3(Mathf.Lerp(-.065f,.065f,_leftGrip),.537f,.175f);
            var collar = transform.TransformPoint(tie);
            if (_joints != null)
            {
                // Use the same two bones as the collar so the leash follows
                // the neck when the dog turns to look towards a passing car.
                collar = Vector3.Lerp(_joints[0].TransformPoint(tie-_rest[0]),
                    _joints[CompanionSkin.Head].TransformPoint(tie-_rest[CompanionSkin.Head]), .46f);
            }
            var slack = Mathf.Clamp((1.12f - Vector3.Distance(hand,collar)) * .51f, .012f,.185f);
            for (int i=0;i<9;i++)
            {
                float f = i / 8f;
                leash.SetPosition(i,Vector3.Lerp(hand,collar,f) - Vector3.up * (slack*4f*f*(1f-f)));
            }
        }

        private void Pose(float strideLength, float wag)
        {
            var wave = Mathf.Sin(_step * Mathf.PI * 4f);
            var sway = Mathf.Sin(_step * Mathf.PI * 2f) * _stride * (1f - _trot);
            var bounce = Vector3.up * ((.004f + .006f * _trot) * wave * _stride + .003f * Mathf.Sin(Time.time*3.8f));
            _joints[0].localPosition = _rest[0] + bounce;
            _joints[0].localRotation = Quaternion.Euler(0, sway * 2.3f, sway * 1.5f);
            var look = Mathf.Sin(Time.time*1.8f)*6f;
            if (_walker != null && _walker.player != null)
            {
                var vehicle = transform.InverseTransformPoint(_walker.player.position);
                var blend = Mathf.InverseLerp(11f,4f,vehicle.magnitude);
                if (vehicle.z > -1f)
                    look = Mathf.Lerp(look, Mathf.Clamp(Mathf.Atan2(vehicle.x,vehicle.z)*Mathf.Rad2Deg,-38f,38f), blend);
            }
            var head = _joints[CompanionSkin.Head];
            head.localPosition = _rest[CompanionSkin.Head] + bounce*.7f;
            head.localRotation = Quaternion.Slerp(head.localRotation, Quaternion.Euler(wave*_stride*4f,look,0),
                1f - Mathf.Exp(-10f*Time.deltaTime));
            var brush = _joints[CompanionSkin.Tail];
            brush.localPosition = _rest[CompanionSkin.Tail] + bounce;
            brush.localRotation = Quaternion.Euler(5f*wave*_stride,wag,0f);
            for (int i = 0; i < 4; i++)
            {
                // Four distinct paw falls at a walk. The back paws gradually
                // synchronise with the opposite front paw as the dog trots.
                var phase = (i is 0 or 3 ? 0f : .5f) - (i < 2 ? 0 : .25f * (1f - _trot));
                var t = Mathf.Repeat(_step + phase,1f);
                var contact = Mathf.Lerp(.62f,.39f,Mathf.InverseLerp(.51f,.81f,strideLength));
                var swing = Mathf.InverseLerp(contact,1,t);
                var reach = t < contact ? .5f - t/contact : -.5f * Mathf.Cos(Mathf.PI*swing);
                var lift = Mathf.Sin(swing*Mathf.PI) * (.045f + .037f * _trot);
                var j = CompanionSkin.FirstLeg + i*3;
                var hip = _rest[j] + bounce;
                var paw = _rest[j+2] + new Vector3(0,lift,reach*contact*strideLength)*_stride;
                var axis = paw - hip;
                var bend = new Vector3(0,-axis.z,axis.y).normalized * (i<2 ? 1 : -1);
                var knee = Vector3.Lerp(hip,paw,.515f) + bend * Mathf.Sqrt(Mathf.Max(.00025f,.038f - axis.sqrMagnitude*.25f));
                PlaceSegment(j,hip,knee);
                PlaceSegment(j+1,knee,paw);
                _joints[j+2].localPosition = paw;
                _joints[j+2].localRotation = Quaternion.Euler(lift*145f*_stride,0,0);
            }
        }

        private void PlaceSegment(int i, Vector3 start, Vector3 end)
        {
            _joints[i].SetLocalPositionAndRotation(start, Quaternion.FromToRotation(_rest[i+1]-_rest[i],end-start));
        }
    }
}
