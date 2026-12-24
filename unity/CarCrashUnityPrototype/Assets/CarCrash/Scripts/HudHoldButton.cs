using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CarCrash
{
    public sealed class HudHoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IDragHandler
    {
        public bool IsHeld => _pointers.Count > 0;
        public Color activeColor = new(.13f,.42f,.55f,.98f);
        private readonly HashSet<int> _pointers = new();
        private HudHoldButton _otherArrow;
        private KeyCode _key, _alternateKey;
        private Graphic _graphic;
        private Color _restColor;

        internal void PairSteering(HudHoldButton other)
        {
            _otherArrow = other;
            other._otherArrow = this;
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
            if (data.button == PointerEventData.InputButton.Left)
                _pointers.Add(data.pointerId);
        }
        public void OnPointerUp(PointerEventData data)
        {
            _pointers.Remove(data.pointerId);
            // EventSystem sends the lift back to the original press target.
            if (_otherArrow != null) _otherArrow._pointers.Remove(data.pointerId);
        }
        public void OnDrag(PointerEventData data)
        {
            if (data.pointerId < 0 || _otherArrow == null) return;
            var from = _pointers.Contains(data.pointerId) ? this : _otherArrow;
            if (!from._pointers.Contains(data.pointerId)) return;
            var to = from._otherArrow;
            var rect = (RectTransform)to.transform;
            // Drifting onto the road or into the gap keeps the current hold.
            // Switch only when the finger enters the other arrow deliberately.
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, data.position,
                    data.pressEventCamera, out var point) || !rect.rect.Contains(point)) return;
            from._pointers.Remove(data.pointerId);
            to._pointers.Add(data.pointerId);
        }
        public void OnPointerExit(PointerEventData data)
        {
            // Touches retain their press target until lift, even if a thumb drifts.
            // The event system sends PointerUp to that target outside its bounds.
            if (data.pointerId < 0) OnPointerUp(data);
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
            transform.localScale=Vector3.Lerp(transform.localScale,Vector3.one*(pressed ? .96f : 1),blend);
        }
    }
}
