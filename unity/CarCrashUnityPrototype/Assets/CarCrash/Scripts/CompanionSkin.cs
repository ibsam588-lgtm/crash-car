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
            private const int Sides = 12;
            private Color _fur, _light, _shade;
            private readonly Color _dark = new(.091f,.073f,.068f);
            private readonly Color _white = new(.92f,.87f,.76f);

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
                        if (!down) tint *= Mathf.Lerp(.78f,1.06f,(h + 1f) * .5f);
                        if (!down && s.Joint == 0 && h < -.4f)
                            tint = Color.Lerp(tint, _light, Mathf.InverseLerp(-.42f,-1f,h) * .86f);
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

            private void Oval(float x,float y,float z,float rx,float ry,float rz,Color c,int joint)
            {
                var sections = new Ring[7];
                for (int i=0;i<=6;i++)
                {
                    float a = Mathf.PI*i/6;
                    sections[i] = new Ring(y,z-Mathf.Cos(a)*rz,rx*Mathf.Sin(a),ry*Mathf.Sin(a),c,joint,0,x);
                }
                Loft(false, sections);
            }

            public Mesh Build(int coat, Transform[] joints)
            {
                _fur = coat switch { 0 => new Color(.64f,.34f,.17f), 1 => new Color(.8f,.58f,.32f),
                    _ => new Color(.235f,.21f,.19f) };
                _light = Color.Lerp(_fur,_white,.86f);
                _shade = Color.Lerp(_fur,_dark,.45f);
                var back = coat == 0 ? new Color(.23f,.185f,.14f) : _fur*.9f;
                Loft(false,
                    new(.409f,-.36f,0,0,_shade), new(.413f,-.322f,.103f,.104f,_fur),
                    new(.421f,-.239f,.142f,.144f,back), new(.427f,-.124f,.119f,.122f,back),
                    new(.418f,-.02f,.126f,.138f,back), new(.403f,.09f,.147f,.17f,back),
                    new(.407f,.178f,.138f,.175f,_fur), new(.414f,.246f,.106f,.141f,_light),
                    new(.428f,.297f,.062f,.092f,_light), new(.447f,.316f,0,0,_light));
                Loft(true, new(.617f,.322f,.056f,.06f,_fur,Head), new(.551f,.29f,.097f,.103f,_fur,0,.65f),
                    new(.47f,.223f,.116f,.125f,_fur),new(.389f,.181f,.08f,.04f,_light));
                var band = coat == 1 ? new Color(.04f,.4f,.46f) : new Color(.75f,.12f,.073f);
                Loft(true, new(.542f,.274f,.097f,.11f,_shade,0,.48f),new(.537f,.27f,.108f,.119f,band,0,.46f),
                    new(.506f,.246f,.119f,.126f,band,0,.28f),new(.501f,.243f,.113f,.117f,_shade,0,.27f));
                Loft(false, new(.586f,.208f,0,0,_fur,Head),new(.596f,.253f,.077f,.085f,_fur,Head),
                    new(.602f,.315f,.109f,.106f,_fur,Head),new(.597f,.366f,.103f,.098f,_fur,Head),
                    new(.594f,.412f,.079f,.071f,_fur,Head),new(.578f,.433f,.064f,.047f,_light,Head),
                    new(.567f,.496f,.055f,.041f,_light,Head),new(.565f,.525f,.046f,.037f,_light,Head),
                    new(.563f,.549f,0,0,_shade,Head));
                Oval(0,.53f,.451f,.049f,.009f,.078f,_dark,Head);
                Oval(0,.517f,.438f,.048f,.014f,.08f,_light,Head);
                Oval(0,.585f,.528f,.035f,.024f,.019f,_dark,Head);
                foreach (float side in new[]{-1f,1f})
                {
                    float x = .063f*side;
                    Oval(x,.618f,.414f,.019f,.014f,.012f,_shade,Head);
                    Oval(x,.618f,.421f,.012f,.011f,.01f,_dark,Head);
                    Oval(x+.002f,.621f,.43f,.003f,.003f,.002f,_white,Head);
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
                    Oval(x,.034f,foot.z+.019f,.037f,.031f,.051f,_light,j+2);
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
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);
                return mesh;
            }
        }
    }
}
