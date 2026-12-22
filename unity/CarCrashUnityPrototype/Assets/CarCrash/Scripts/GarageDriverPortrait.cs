using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace CarCrash
{
    // Take a single picture per selection, with no second camera running while driving.
    internal sealed class GarageDriverPortrait : MonoBehaviour
    {
        private RenderTexture _frame;
        private Material _resolve;

        internal void Capture()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            if (_frame == null)
            {
                _frame = new RenderTexture(384, 384, 0, RenderTextureFormat.ARGB32)
                {
                    useMipMap = true, filterMode = FilterMode.Trilinear
                };
                var shader = Resources.Load<Shader>("DriverPortraitResolve");
                if (shader != null && shader.isSupported) _resolve = new Material(shader);
                GetComponent<RawImage>().texture = _frame;
            }
            var source = RenderTexture.GetTemporary(768, 768, 24, RenderTextureFormat.ARGB32);
            source.filterMode = FilterMode.Bilinear;
            source.wrapMode = TextureWrapMode.Clamp;
            var previous = RenderTexture.active;
            var stage = new GameObject("Driver portrait studio");
            var camera = stage.AddComponent<Camera>();
            camera.enabled = false;
            try
            {
                const int layer = 30;
                var seat = VehicleCabinOccupant.Create(null, false);
                if (seat == null) return;
                stage.transform.position = new Vector3(0, 500, 0);
                seat.SetParent(stage.transform, false);
                seat.localPosition = new Vector3(0, .024f, .86f);
                seat.localRotation = Quaternion.Euler(3f, 149f, 0);
                foreach (var renderer in seat.GetComponentsInChildren<MeshRenderer>())
                    renderer.gameObject.layer = layer;
                camera.cullingMask = 1 << layer;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.nearClipPlane = .1f;
                camera.farClipPlane = 2f;
                camera.orthographic = true;
                camera.orthographicSize = .193f;
                camera.aspect = 1f;
                camera.allowHDR = false;
                camera.targetTexture = source;
                var key = stage.AddComponent<Light>();
                key.type = LightType.Point;
                key.cullingMask = camera.cullingMask;
                key.range = 2f;
                key.intensity = 2.6f;
                camera.Render();
                if (_resolve != null) Graphics.Blit(source, _frame, _resolve);
                else Graphics.Blit(source, _frame);
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(source);
                stage.SetActive(false);
                Destroy(stage);
            }
        }

        private void OnDisable()
        {
            if (_frame == null) return;
            GetComponent<RawImage>().texture = null;
            _frame.Release();
            Destroy(_frame);
            if (_resolve != null) Destroy(_resolve);
            _resolve = null;
            _frame = null;
        }
    }
}
