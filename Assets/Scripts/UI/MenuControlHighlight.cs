using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Pointer hover and controller focus use the same tile and label color.
internal sealed class MenuControlHighlight : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
    IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler, ISubmitHandler
{
    [SerializeField] private Selectable control;
    [SerializeField] private Image background;
    [SerializeField] private Sprite darkTile;
    [SerializeField] private Sprite lightTile;
    [SerializeField] private Text label;
    [SerializeField] private Color normalLabel;
    private bool hovered;
    private bool controllerFocused;
    private bool pointerPressed;
    private float submitPressedUntil;
    [SerializeField] private Color restingBackground = Color.white;

    internal void Configure(Selectable item, Image image, Sprite dark, Sprite light, Text text)
    {
        if (label != text && text != null) normalLabel = text.color;
        control = item;
        background = image;
        restingBackground = image.color;
        darkTile = dark;
        lightTile = light;
        label = text;
        Refresh();
    }

    private void OnEnable() => Refresh();

    private void OnDisable()
    {
        hovered = false;
        controllerFocused = false;
        pointerPressed = false;
        submitPressedUntil = 0f;
        Refresh();
    }

    public void OnPointerEnter(PointerEventData eventData) => hovered = true;
    public void OnPointerExit(PointerEventData eventData) => hovered = false;
    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        controllerFocused = false;
        pointerPressed = true;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left) pointerPressed = false;
    }

    public void OnSubmit(BaseEventData eventData) => submitPressedUntil = Time.unscaledTime + .12f;

    internal void SetRestingLabelColor(Color color) => normalLabel = color;
    public void OnSelect(BaseEventData eventData) => controllerFocused = eventData is not PointerEventData;
    public void OnDeselect(BaseEventData eventData) => controllerFocused = false;

    internal void RestoreControllerFocus() => controllerFocused = true;

    private void LateUpdate() => Refresh();

    private void Refresh()
    {
        if (control == null || background == null) return;
        bool editing = control is InputField input && input.isFocused;
        bool interactive = isActiveAndEnabled && control.IsInteractable();
        bool pressed = interactive && ((pointerPressed && hovered) || Time.unscaledTime < submitPressedUntil);
        bool highlighted = interactive && (hovered || controllerFocused || editing || pressed);
        Color tint = pressed ? restingBackground * .78f : restingBackground;
        tint.a = restingBackground.a;
        if (background.color != tint) background.color = tint;
        Sprite sprite = highlighted ? lightTile : darkTile;
        if (background.sprite != sprite) background.sprite = sprite;
        if (label == null) return;
        Color color = highlighted ? CrystalText.Accent : normalLabel;
        if (label.color != color) label.color = color;
    }
}
