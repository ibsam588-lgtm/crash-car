using System.Collections.Generic;
using UnityEngine;

namespace CarCrash
{
    // One shared skin per coat replaces the separate sphere renderers in the baked city.
    // Rest coordinates are metres, with +Z from rump to muzzle and +Y up from the pavement.
    internal static class CompanionSkin
    {
        private static readonly Mesh[] Coats = new Mesh[3];
        private static Material _material;
        internal const int Head = 1, Tail = 2, FirstLeg = 3;
        private const int BoneCount = FirstLeg + 4 * 3;

        public static Transform[] Create(Transform dog, int coat)
        {
            if (_material == null)
            {
                var shader = Resources.Load<Shader>("ShopfrontFinish");
                if (shader == null || !shader.isSupported) return null;
                _material = new Material(shader) { name = "Sidewalk companions" };
            }
            var bones = new Transform[BoneCount];
            Transform Joint(string name, Vector3 rest, int index)
            {
                var t = new GameObject(name).transform;
                t.SetParent(dog, false);
                t.localPosition = rest;
                bones[index] = t;
                return t;
            }
            Joint("Spine", new Vector3(0,.419f,0), 0);
            Joint("Skull", new Vector3(0,.534f,.289f), Head);
            Joint("Tail", new Vector3(0,.456f,-.291f), Tail);
            for (int i = 0; i < 4; i++)
            {
                var n = FirstLeg + i * 3;
                float x = i % 2 == 0 ? -.086f : .086f;
                bool front = i < 2;
                Joint(front ? "Shoulder" : "Hip", new Vector3(x,.413f,front ? .173f : -.212f), n);
                Joint(front ? "Elbow" : "Stifle", new Vector3(x,.222f,front ? .121f : -.154f), n+1);
                Joint("Paw", new Vector3(x,.045f,front ? .17f : -.23f), n+2);
            }
            if (Coats[coat] == null) Coats[coat] = new Builder().Build(coat, bones);
            var skin = dog.gameObject.AddComponent<SkinnedMeshRenderer>();
            skin.rootBone = dog;
            skin.bones = bones;
            skin.sharedMesh = Coats[coat];
            skin.sharedMaterial = _material;
            skin.quality = SkinQuality.Bone2;
            skin.localBounds = new Bounds(new Vector3(0,.39f,0), new Vector3(.98f,.95f,1.73f));
            return bones;
        }

        private sealed class Builder
        {
            private readonly List<Vector3> _vertices = new();
            private readonly List<int> _triangles = new();
            private readonly List<Color32> _colors = new();
            private readonly List<BoneWeight> _weights = new();
            private readonly List<int> _tips = new();
            private const int Sides = 12;
            private Color _fur, _light, _shade;
            private readonly Color _dark = new(.097f,.082f,.075f);
            private readonly Color _white = new(.85f,.81f,.73f);

            // A cross-section is a lateral radius, a depth radius and a centreline.
            private readonly struct Ring
            {
                public readonly Vector3 Center;
                public readonly float X, Y;
                public readonly Color Color;
                public readonly int Joint;
                public readonly float Blend;
                public Ring(float y, float z, float rx, float ry, Color color, int joint=0, float blend=0, float x=0)
                {
                    Center = new Vector3(x,y,z);
                    X = rx; Y = ry; Color = color; Joint = joint; Blend = blend;
                }
            }

            private void Loft(bool down, params Ring[] sections)
            {
                int first = _vertices.Count;
                foreach (var s in sections)
                {
                    bool tip = Mathf.Abs(s.X) + Mathf.Abs(s.Y) < .00001f;
                    if (tip) _tips.Add(_vertices.Count);
                    var skin = new BoneWeight { boneIndex0 = s.Joint, weight0 = 1f - s.Blend,
                        boneIndex1 = s.Blend > 0 ? s.Joint + 1 : 0, weight1 = s.Blend };
                    for (int i = 0; i < Sides; i++)
                    {
                        float a = i * 2f * Mathf.PI / Sides;
                        float h = Mathf.Sin(a);
                        var v = s.Center + Vector3.right * (Mathf.Cos(a) * s.X) + (down ? Vector3.forward : Vector3.up) * (s.Y*h);
                        int index = _vertices.Count;
                        _vertices.Add(v);
                        _weights.Add(skin);
                        var tint = s.Color;
                        if (tip) h = 0;
                        if (!down) tint *= Mathf.Lerp(.78f,1.06f,(h + 1f) * .5f);
                        if (!down && s.Joint == 0)
                        {
                            // Wrap the lighter belly up the lower rib cage and
                            // feather the saddle into the flanks of the coat.
                            float bib = Mathf.InverseLerp(.075f,.245f,v.z);
                            tint = Color.Lerp(tint, _light, Mathf.InverseLerp(-.46f + .33f*bib,-1f,h) * .78f);
                            tint = Color.Lerp(tint, _fur, Mathf.InverseLerp(.38f,-.33f,h) *
                                Mathf.InverseLerp(-.89f,-.49f,h) * .71f);
                        }
                        if (s.X > .045f && s.Y > .045f)
                        {
                            // Stable guard-hair bands in bind space. Keep the
                            // eyes, nose, small hardware and paws unmodulated.
                            float stripe = Mathf.Sin(v.y * 73f + Mathf.Abs(v.x) * 46f + v.z * 17f);
                            tint *= .96f + .065f * stripe;
                        }
                        if (QualitySettings.activeColorSpace == ColorSpace.Linear) tint = tint.linear;
                        tint.a = 0;
                        _colors.Add(tint);
                        if (index < first + Sides) continue;
                        int next = i == Sides - 1 ? index + 1 - Sides : index + 1;
                        _triangles.Add(index-Sides); _triangles.Add(next-Sides); _triangles.Add(index);
                        _triangles.Add(index); _triangles.Add(next-Sides); _triangles.Add(next);
                    }
                }
            }

            private void Oval(float x,float y,float z,float rx,float ry,float rz,Color c,int joint,float blend=0f)
            {
                var sections = new Ring[7];
                for (int i=0;i<=6;i++)
                {
                    float a = Mathf.PI*i/6;
                    sections[i] = new Ring(y,z-Mathf.Cos(a)*rz,rx*Mathf.Sin(a),ry*Mathf.Sin(a),c,joint,blend,x);
                }
                Loft(false, sections);
            }

            public Mesh Build(int coat, Transform[] joints)
            {
                _fur = coat switch { 0 => new Color(.525f,.335f,.207f), 1 => new Color(.68f,.51f,.335f),
                    _ => new Color(.26f,.24f,.225f) };
                _light = Color.Lerp(_fur,_white, coat == 2 ? .36f : .77f);
                _shade = Color.Lerp(_fur,_dark,.45f);
                var back = coat == 0 ? new Color(.23f,.185f,.14f) : _fur*.9f;
                Loft(false,
                    new(.409f,-.36f,0,0,_shade), new(.413f,-.322f,.103f,.104f,_fur),
                    new(.421f,-.239f,.132f,.142f,back), new(.432f,-.124f,.107f,.115f,back),
                    new(.424f,-.065f,.113f,.124f,back), new(.412f,.01f,.127f,.146f,back),
                    new(.403f,.09f,.136f,.162f,back), new(.407f,.178f,.13f,.17f,_fur),
                    new(.414f,.246f,.106f,.141f,_light),
                    new(.428f,.297f,.062f,.092f,_light), new(.447f,.316f,0,0,_light));
                Loft(true, new(.617f,.322f,.056f,.06f,_fur,Head), new(.551f,.29f,.097f,.103f,_fur,0,.65f),
                    new(.47f,.223f,.116f,.125f,_fur),new(.389f,.181f,.08f,.04f,_light));
                var band = coat == 1 ? new Color(.045f,.35f,.39f) : new Color(.53f,.105f,.073f);
                Loft(true, new(.542f,.274f,.097f,.11f,_shade,0,.48f),new(.537f,.27f,.108f,.119f,band,0,.46f),
                    new(.506f,.246f,.119f,.126f,band,0,.28f),new(.501f,.243f,.113f,.117f,_shade,0,.27f));
                // Brass hardware below the throat, part of the same skinned draw.
                var brass = new Color(.79f,.63f,.32f);
                Oval(0,.505f,.372f,.006f,.018f,.005f,brass,0,.28f);
                Oval(0,.48f,.368f,.019f,.022f,.004f,brass,0,.28f);
                Loft(false, new(.586f,.208f,0,0,_fur,Head),new(.596f,.253f,.077f,.085f,_fur,Head),
                    new(.602f,.315f,.104f,.10f,_fur,Head),new(.597f,.366f,.098f,.095f,_fur,Head),
                    new(.594f,.403f,.084f,.076f,_fur,Head),new(.586f,.422f,.071f,.061f,_shade,Head),
                    new(.578f,.44f,.058f,.049f,Color.Lerp(_light,_fur,.45f),Head),
                    new(.568f,.496f,.053f,.042f,_light,Head),new(.565f,.525f,.046f,.037f,_light,Head),
                    new(.563f,.549f,0,0,_light,Head));
                Oval(0,.53f,.451f,.049f,.009f,.078f,_dark,Head);
                Oval(0,.517f,.438f,.048f,.014f,.08f,_light,Head);
                Oval(0,.585f,.531f,.032f,.02f,.019f,_dark,Head);
                foreach (float side in new[]{-1f,1f})
                {
                    float x = .058f*side;
                    Oval(x,.618f,.412f,.021f,.014f,.012f,_shade,Head);
                    Oval(x,.636f,.403f,.019f,.009f,.01f,Color.Lerp(_fur,_light,.33f),Head);
                    Oval(x,.618f,.42f,.011f,.009f,.009f,_dark,Head);
                    Oval(x+.002f,.621f,.428f,.0023f,.0023f,.002f,_white,Head);
                    Oval(.014f*side,.586f,.547f,.007f,.004f,.003f,Color.black,Head);
                    if (coat == 2)
                        Loft(true,new(.79f,.274f,0,0,_dark,Head,0,.096f*side),
                            new(.717f,.301f,.024f,.022f,_shade,Head,0,.081f*side),
                            new(.643f,.321f,.044f,.047f,_fur,Head,0,.071f*side));
                    else
                        Loft(true,new(.687f,.306f,0,0,_fur,Head,0,.072f*side),
                            new(.656f,.309f,.042f,.047f,_shade,Head,0,.087f*side),
                            new(.615f,.306f,.03f,.05f,_shade,Head,0,.109f*side),
                            new(.545f,.314f,.019f,.038f,_shade,Head,0,.112f*side),
                            new(.511f,.322f,0,0,_shade,Head,0,.111f*side));
                }
                Loft(false,new(.615f,-.648f,0,0,_light,Tail),new(.548f,-.61f,.015f,.024f,_light,Tail),
                    new(.487f,-.537f,.027f,.033f,_fur,Tail),new(.47f,-.454f,.03f,.039f,_fur,Tail),
                    new(.467f,-.371f,.035f,.041f,_fur,Tail),new(.449f,-.277f,.044f,.046f,back,Tail));
                for (int i = 0; i < 4; i++)
                {
                    int j = FirstLeg + 3*i;
                    Vector3 hip = joints[j].localPosition, knee = joints[j+1].localPosition, foot = joints[j+2].localPosition;
                    float x=hip.x;
                    float ankle = foot.z + (i < 2 ? -.018f : -.037f);
                    Loft(true, new(.537f,hip.z,0,0,_fur,j,0,x),
                        new(.447f,hip.z,.072f,.089f,_fur,j,0,x), new(.36f,hip.z,.067f,.093f,_fur,j,0,x),
                        new(.26f,Mathf.Lerp(hip.z,knee.z,.78f),.047f,.059f,_fur,j,.15f,x),
                        new(.222f,knee.z,.041f,.043f,_fur,j,.48f,x),
                        new(.176f,Mathf.Lerp(knee.z,ankle,.44f),.032f,.036f,_fur,j+1,0,x),
                        new(.105f,ankle,.024f,.029f,_light,j+1,0,x),
                        new(.052f,foot.z,.026f,.027f,_light,j+1,.5f,x),
                        new(.023f,foot.z,0,0,_light,j+2,0,x));
                    // Flatten the sole and taper the heel so the stance paws
                    // make broad contact instead of balancing on a sphere.
                    Loft(false,new(.036f,foot.z-.027f,0,0,_shade,j+2,0,x),
                        new(.034f,foot.z-.016f,.024f,.03f,_light,j+2,0,x),
                        new(.029f,foot.z+.012f,.033f,.028f,_light,j+2,0,x),
                        new(.022f,foot.z+.046f,.03f,.021f,_light,j+2,0,x),
                        new(.019f,foot.z+.063f,.018f,.014f,Color.Lerp(_light,_fur,.4f),j+2,0,x),
                        new(.017f,foot.z+.069f,0,0,_shade,j+2,0,x));
                }
                var bind = new Matrix4x4[joints.Length];
                for(int i=0;i<bind.Length;i++) bind[i] = Matrix4x4.Translate(-joints[i].localPosition);
                var mesh = new Mesh { name = "Sidewalk companion " + coat };
                mesh.SetVertices(_vertices);
                mesh.SetColors(_colors);
                mesh.SetTriangles(_triangles,0);
                mesh.boneWeights = _weights.ToArray();
                mesh.bindposes = bind;
                mesh.RecalculateNormals();
                // Coincident vertices on each end cap otherwise produce dark
                // spokes, especially across the chest and the dog's muzzle.
                var normals = mesh.normals;
                foreach (int first in _tips)
                {
                    var sum = Vector3.zero;
                    for (int i=0;i<Sides;i++) sum += normals[first+i];
                    if (sum.sqrMagnitude < .0001f) continue;
                    sum.Normalize();
                    for (int i=0;i<Sides;i++) normals[first+i] = sum;
                }
                mesh.normals = normals;
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);
                return mesh;
            }
        }
    }
}
