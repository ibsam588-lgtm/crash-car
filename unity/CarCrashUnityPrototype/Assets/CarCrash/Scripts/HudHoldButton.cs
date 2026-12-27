using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CarCrash
{
    public sealed class HudHoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IDragHandler
    {
        public bool IsHeld
        {
            get
            {
                if (_direction != 0) return Axis * _direction > 0f;
                foreach (var pointer in _pointers)
                    if (pointer.pedal == this) return true;
                return false;
            }
        }
        internal float? SteeringInput => _pointers.Count > 0 ? Axis : null;
        private float Axis => _pointers.Count == 0 ? 0f : _pointers[_pointers.Count - 1].axis;
        public Color activeColor = new(.13f,.42f,.55f,.98f);
        // The arrows share press order. A second thumb can countersteer immediately,
        // and lifting it restores the first thumb's current position.
        private List<(int id, float axis, HudHoldButton pedal)> _pointers = new(2);
        private HudHoldButton[] _pedals;
        private float _pedalPadding;
        private int _direction;
        private float _centerX, _halfSpan;
        private KeyCode _key, _alternateKey;
        private Graphic _graphic;
        private Color _restColor;

        internal void PairSteering(HudHoldButton right)
        {
            _direction = -1;
            right._direction = 1;
            right._pointers = _pointers;
            var leftRect = (RectTransform)transform;
            var rightRect = (RectTransform)right.transform;
            var leftX = leftRect.anchoredPosition.x + leftRect.rect.center.x;
            var rightX = rightRect.anchoredPosition.x + rightRect.rect.center.x;
            _centerX = right._centerX = (leftX + rightX) * .5f;
            _halfSpan = right._halfSpan = (rightX - leftX) * .5f;
        }

        internal void LinkPedals(HudHoldButton brake, HudHoldButton reverse, float gap)
        {
            // Unity keeps sending drag and up to the first button. Share the
            // current pedal per finger so the original button can release it.
            var row = new[] { brake, reverse, this };
            foreach (var pedal in row)
            {
                pedal._pointers = _pointers;
                pedal._pedals = row;
                pedal._pedalPadding = gap * .5f;
                pedal._graphic.raycastPadding = new Vector4(-gap * .5f, -8f, -gap * .5f, -8f);
            }
        }

        private HudHoldButton PedalAt(PointerEventData data)
        {
            if (_pedals == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    (RectTransform)transform.parent, data.position, data.pressEventCamera, out var point)) return null;
            foreach (var pedal in _pedals)
            {
                // Measure the resting button in the shared row, independent of
                // the press animation. Brake wins ties in the gap.
                var rect = (RectTransform)pedal.transform;
                var delta = point - (Vector2)rect.localPosition - rect.rect.center;
                if (Mathf.Abs(delta.x) <= rect.rect.width * .5f + _pedalPadding &&
                    Mathf.Abs(delta.y) <= rect.rect.height * .5f + 8f) return pedal;
            }
            return null;
        }
        internal void ShowKeyPress(KeyCode key, KeyCode alternate = KeyCode.None)
        {
            _key = key;
            _alternateKey = alternate;
        }

        private void Awake()
        {
            _graphic = GetComponent<Graphic>();
            _restColor = _graphic.color;
        }
        public void OnPointerDown(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left) return;
            OnPointerUp(data);
            _pointers.Add((data.pointerId, _direction, _direction == 0 ? this : null));
            if (_direction != 0) OnDrag(data);
        }
        public void OnPointerUp(PointerEventData data)
        {
            for (var i = _pointers.Count - 1; i >= 0; i--)
                if (_pointers[i].id == data.pointerId) _pointers.RemoveAt(i);
        }
        public void OnDrag(PointerEventData data)
        {
            if (_direction == 0)
            {
                for (var i = _pointers.Count - 1; i >= 0; i--)
                    if (_pointers[i].id == data.pointerId) _pointers[i] = (data.pointerId, 0f, PedalAt(data));
                return;
            }
            var rect = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, data.position,
                    data.pressEventCamera, out var point)) return;
            // Keep the previous command if the thumb drifts out onto the road.
            if (Mathf.Abs(point.y - rect.rect.center.y) > rect.rect.height * .8f) return;
            var x = (point.x + rect.anchoredPosition.x - _centerX) / _halfSpan;
            if (Mathf.Abs(x) > 2.4f) return;
            // A small neutral zone between the keys, full lock across each icon.
            var axis = Mathf.Sign(x) * Mathf.InverseLerp(.10f, .82f, Mathf.Abs(x));
            for (var i = _pointers.Count - 1; i >= 0; i--)
                if (_pointers[i].id == data.pointerId) _pointers[i] = (data.pointerId, axis, null);
        }
        public void OnPointerExit(PointerEventData data)
        {
            if (_direction == 0) OnDrag(data);
        }
        public void Release()
        {
            _pointers.Clear();
            transform.localScale=Vector3.one;
            if (_graphic != null) _graphic.color = _restColor;
        }
        private void OnDisable() => Release();
        private void Update()
        {
            if(_graphic==null)return;
            var blend=1-Mathf.Exp(-20*Time.unscaledDeltaTime);
            var pressed = IsHeld || (_key != KeyCode.None && Input.GetKey(_key)) ||
                (_alternateKey != KeyCode.None && Input.GetKey(_alternateKey));
            _graphic.color=Color.Lerp(_graphic.color,pressed ? activeColor : _restColor,blend);
            // Keep the steering surface fixed under a sliding finger.
            if (_direction == 0)
                transform.localScale=Vector3.Lerp(transform.localScale,Vector3.one*(pressed ? .96f : 1),blend);
        }
    }
}
