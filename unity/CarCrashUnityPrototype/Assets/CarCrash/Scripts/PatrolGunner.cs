using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarCrash
{
    // One pooled passenger and emitter per attacking car. This is visual only.
    internal sealed class PatrolGunner : MonoBehaviour
    {
        private readonly List<Material> _materials = new();
        private Transform _officer, _weapon;
        private MeshRenderer _body;
        private ParticleSystem _flash, _streak;
        private MaterialPropertyBlock _bend;
        private Vector3 _target;
        private float _side, _lean, _kick;
        private bool _aiming;

        internal Vector3 Muzzle => _weapon.TransformPoint(0, 0, .135f);

        private void Awake()
        {
            _officer = new GameObject("Patrol passenger").transform;
            _officer.SetParent(transform, false);
            var model = Instantiate(Resources.Load<GameObject>("CabinDrivers/Sam"), _officer, false);
            _body = model.GetComponentInChildren<MeshRenderer>();
            _body.shadowCastingMode = ShadowCastingMode.Off;
            _bend = new MaterialPropertyBlock();
            var uniform = Resources.Load<Shader>("PatrolUniform");
            var slots = _body.sharedMaterials;
            // Sam's head is the origin. Convert the FBX axes to its seat frame once.
            var toSeat = _officer.worldToLocalMatrix * _body.localToWorldMatrix;
            for (var i = 0; i < slots.Length; ++i)
            {
                var source = slots[i];
                if (source == null || source.name is not ("Ped_sam_03" or "Ped_sam_11" or "Ped_sam_12")) continue;
                var cloth = new Material(uniform) {
                    name = "Patrol " + source.name, mainTexture = source.mainTexture,
                    color = source.name == "Ped_sam_03" ? source.color : new Color32(29,53,88,255)
                };
                cloth.SetMatrix("_ToSeat", toSeat);
                cloth.SetMatrix("_FromSeat", toSeat.inverse);
                slots[i] = cloth;
                _materials.Add(cloth);
            }
            _body.sharedMaterials = slots;

            var navy = Finish("Duty cap", new Color32(24,44,76,255), .08f);
            var brass = Finish("Shield", new Color32(251,188,73,255), .42f);
            var steel = Finish("Gunmetal", new Color32(55,65,76,255), .55f);
            var rubber = Finish("Grip", new Color32(21,26,34,255), .04f);
            Part(_officer, PrimitiveType.Sphere, navy, new(0,.062f,0), new(.19f,.123f,.225f));
            Part(_officer, PrimitiveType.Sphere, navy, new(0,.028f,.10f), new(.176f,.017f,.135f));
            Part(_officer, PrimitiveType.Sphere, brass, new(0,.061f,.112f), new(.034f,.041f,.006f));
            _weapon = new GameObject("Service pistol").transform;
            _weapon.SetParent(_officer, false);
            Part(_weapon, PrimitiveType.Cube, rubber, new(0,-.053f,-.056f), new(.043f,.119f,.063f))
                .localRotation = Quaternion.Euler(14,0,0);
            Part(_weapon, PrimitiveType.Cube, steel, Vector3.zero, new(.05f,.053f,.237f));
            Part(_weapon, PrimitiveType.Cube, rubber, new(0,.031f,.092f), new(.013f,.016f,.015f));
            Part(_weapon, PrimitiveType.Cube, rubber, new(0,0,.123f), new(.032f,.03f,.014f));
            _officer.gameObject.SetActive(false);

            var impacts = FindFirstObjectByType<VehicleImpactEffects>();
            if (impacts != null)
            {
                _flash = Emitter("Muzzle flare", impacts.particleMaterial, false);
                _streak = Emitter("Tracer and ricochets", impacts.particleMaterial, true);
            }
        }

        internal void Aim(Vector3 worldTarget, float side)
        {
            _side = Mathf.Sign(side);
            _target = worldTarget;
            _aiming = true;
            _officer.gameObject.SetActive(true);
            // Physics asks for the muzzle immediately, including the first frame.
            Pose();
        }

        internal void Stow() => _aiming = false;

        private void OnDisable()
        {
            _aiming = false;
            _lean = _kick = 0;
            if (_officer != null) _officer.gameObject.SetActive(false);
            if (_flash != null) _flash.Clear();
            if (_streak != null) _streak.Clear();
        }

        private void LateUpdate()
        {
            if (!_aiming && _lean > 0) Pose();
        }

        private void Pose()
        {
            var dt = Time.deltaTime;
            if (dt <= 0f) return;
            _lean = Mathf.MoveTowards(_lean, _aiming ? 1 : 0, dt * 2.8f);
            _kick = Mathf.MoveTowards(_kick, 0, dt * 9f);
            if (_lean <= 0)
            {
                _officer.gameObject.SetActive(false);
                return;
            }
            // The right window is beside the front passenger. On the driver's
            // side use the back seat to leave the steering wheel clear.
            var z = _side > 0 ? .1f : -.63f;
            var t = Mathf.SmoothStep(0,1,_lean);
            var x = Mathf.Lerp(.39f,.977f,t);
            var y = Mathf.Lerp(1.03f,1.136f,t) - .09f * Mathf.Sin(t * Mathf.PI);
            _officer.localPosition = new Vector3(_side*x,y,z);
            var local = transform.InverseTransformPoint(_target) - _officer.localPosition;
            var aim = Quaternion.LookRotation(local.sqrMagnitude < .01f ? Vector3.right * _side : local);
            _officer.localRotation = Quaternion.Slerp(Quaternion.Euler(28,_side*85,0),aim,t)
                * Quaternion.Euler(-2*_kick,0,0);
            var inward = Quaternion.Inverse(_officer.localRotation) * (Vector3.left * (_side*(x-.34f)));
            _bend.SetVector("_Inward", inward);
            _body.SetPropertyBlock(_bend);
            _weapon.SetLocalPositionAndRotation(new Vector3(0,-.096f,.508f-.024f*_kick),
                Quaternion.Euler(-10*_kick,0,0));
        }

        internal void Fire(Vector3 worldImpact, bool hitCar)
        {
            _kick = 1f;
            if (_flash == null) return;
            var origin = Muzzle;
            var path = worldImpact-origin;
            var glow = new Color32(255,170,48,210);
            var hot = new Color32(255,247,180,255);
            Emit(_flash, origin, Vector3.zero, glow, .56f, .081f);
            Emit(_flash, origin, Vector3.zero, hot, .25f, .07f);
            // The vehicles match pace during the burst. Keep the tracer in
            // their moving frame so it doesn't lag behind the muzzle.
            Emit(_streak, origin, path/.085f, hot, .076f, .085f);
            if (!hitCar) return;
            Emit(_flash, worldImpact, Vector3.zero, glow, .42f, .091f);
            for (int i=0; i<12; ++i)
            {
                float a = i*2.4f + Time.time;
                var ricochet = new Vector3(Mathf.Cos(a)*3f, 1f+i%6, Mathf.Sin(a)*3f) - path.normalized*3f;
                Emit(_streak,worldImpact,ricochet,i%3 == 0 ? hot : glow,.048f,.14f+i*.011f);
            }
        }

        private void Emit(ParticleSystem system, Vector3 point, Vector3 velocity, Color32 color, float size, float seconds)
        {
            if (!system.isPlaying) system.Play();
            system.Emit(new ParticleSystem.EmitParams {
                position=transform.InverseTransformPoint(point), velocity=transform.InverseTransformDirection(velocity),
                startColor=color, startSize=size, startLifetime=seconds
            },1);
        }

        private ParticleSystem Emitter(string title, Material particle, bool stretch)
        {
            var root = new GameObject(title);
            root.SetActive(false);
            root.transform.SetParent(transform,false);
            var system = root.AddComponent<ParticleSystem>();
            var main = system.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 1f;
            main.maxParticles = 48;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.gravityModifier = stretch ? .9f : 0f;
            var shape = system.shape;
            shape.enabled = false;
            var emission = system.emission;
            emission.enabled = false;
            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1,AnimationCurve.Linear(0,1,1,.13f));
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = particle;
            if (stretch)
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.lengthScale = 1.7f;
                renderer.velocityScale = .021f;
            }
            root.SetActive(true);
            return system;
        }

        private Material Finish(string title, Color color, float metal)
        {
            var mat = new Material(Shader.Find("Standard")) { name=title, color=color };
            mat.SetFloat("_Metallic",metal);
            mat.SetFloat("_Glossiness",.43f);
            _materials.Add(mat);
            return mat;
        }

        private static Transform Part(Transform parent, PrimitiveType shape, Material finish, Vector3 offset, Vector3 scale)
        {
            var part = GameObject.CreatePrimitive(shape);
            part.name = finish.name;
            var hull = part.GetComponent<Collider>();
            hull.enabled = false;
            Destroy(hull);
            part.transform.SetParent(parent,false);
            part.transform.localPosition = offset;
            part.transform.localScale = scale;
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.sharedMaterial = finish;
            return part.transform;
        }

        private void OnDestroy()
        {
            foreach (var material in _materials) Destroy(material);
        }
    }
}
