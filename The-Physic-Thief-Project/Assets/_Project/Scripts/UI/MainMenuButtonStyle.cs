using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

namespace PhysicsThief.UI
{
    /// <summary>
    /// Visual-only style for the main menu buttons (slanted white buttons).
    ///
    ///   NORMAL   — white button at reduced opacity, grey text.
    ///   HOVERED  — 100% opaque white, near-black text (smooth fade).
    ///   SELECTED — (keyboard / gamepad) looks like hovered, but only while
    ///              the mouse is not hovering another menu button.
    ///   PRESSED  — tiny scale-down while held.
    ///
    /// This script never touches onClick, navigation or interactable state:
    /// the Button and MainMenuController keep all behaviour.
    /// Replaces EternalMenuButtonEffect on the main menu buttons (that component
    /// is kept on the objects, just disabled, so it can be switched back).
    /// </summary>
    [RequireComponent(typeof(Button))]
    public class MainMenuButtonStyle : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler,
        ISelectHandler, IDeselectHandler
    {
        [Header("References")]
        [SerializeField] private Graphic background;
        [SerializeField] private TMP_Text label;

        [Header("Button opacity")]
        [SerializeField, Range(0f, 1f)] private float idleAlpha  = 0.6f;
        [SerializeField, Range(0f, 1f)] private float hoverAlpha = 1f;

        [Header("Text colour")]
        [SerializeField] private Color idleTextColor  = new Color(0.12f, 0.12f, 0.15f, 1f);
        [SerializeField] private Color hoverTextColor = new Color(0.03f, 0.03f, 0.05f, 1f);

        [Header("Animation")]
        [SerializeField] private float fadeSpeed    = 10f;   // 1 / seconds
        [SerializeField] private float pressedScale = 0.97f;

        // Number of main-menu buttons the mouse is currently over (shared).
        private static int s_hoverCount;

        private Button  _button;
        private Vector3 _baseScale;
        private bool    _hovered, _selected, _pressed;
        private float   _t;   // 0 = idle look, 1 = hover look

        private void Awake()
        {
            _button    = GetComponent<Button>();
            _baseScale = transform.localScale;
            // This script owns the visuals; no Button colour tint.
            _button.transition = Selectable.Transition.None;
        }

        private void OnEnable()
        {
            _t = Highlighted ? 1f : 0f;
            Apply();
        }

        private void OnDisable()
        {
            if (_hovered) { _hovered = false; s_hoverCount = Mathf.Max(0, s_hoverCount - 1); }
            _pressed = false;
            transform.localScale = _baseScale;
        }

        private bool Highlighted =>
            _button != null && _button.IsInteractable() &&
            (_hovered || (_selected && s_hoverCount == 0));

        private void Update()
        {
            float target = Highlighted ? 1f : 0f;
            _t = Mathf.MoveTowards(_t, target, fadeSpeed * Time.unscaledDeltaTime);
            Apply();
        }

        private void Apply()
        {
            if (background != null)
            {
                Color c = background.color;
                c.r = c.g = c.b = 1f;
                c.a = Mathf.Lerp(idleAlpha, hoverAlpha, _t);
                background.color = c;
            }

            if (label != null)
                label.color = Color.Lerp(idleTextColor, hoverTextColor, _t);

            transform.localScale = _baseScale * (_pressed && Highlighted ? pressedScale : 1f);
        }

        public void OnPointerEnter(PointerEventData _)
        {
            if (!_hovered) { _hovered = true; s_hoverCount++; }
        }

        public void OnPointerExit(PointerEventData _)
        {
            if (_hovered) { _hovered = false; s_hoverCount = Mathf.Max(0, s_hoverCount - 1); }
            _pressed = false;
        }

        public void OnPointerDown(PointerEventData _) { _pressed = true;  }
        public void OnPointerUp  (PointerEventData _) { _pressed = false; }
        public void OnSelect     (BaseEventData    _) { _selected = true;  }
        public void OnDeselect   (BaseEventData    _) { _selected = false; }
    }
}
