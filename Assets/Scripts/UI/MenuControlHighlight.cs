using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Pointer hover and controller focus use the same tile and label color.
internal sealed class MenuControlHighlight : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
    IPointerDownHandler, ISelectHandler, IDeselectHandler
{
    [SerializeField] private Selectable control;
    [SerializeField] private Image background;
    [SerializeField] private Sprite darkTile;
    [SerializeField] private Sprite lightTile;
    [SerializeField] private Text label;
    [SerializeField] private Color normalLabel;
    private bool hovered;
    private bool controllerFocused;

    internal void Configure(Selectable item, Image image, Sprite dark, Sprite light, Text text)
    {
        if (label != text && text != null) normalLabel = text.color;
        control = item;
        background = image;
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
        Refresh();
    }

    public void OnPointerEnter(PointerEventData eventData) => hovered = true;
    public void OnPointerExit(PointerEventData eventData) => hovered = false;
    public void OnPointerDown(PointerEventData eventData) => controllerFocused = false;
    public void OnSelect(BaseEventData eventData) => controllerFocused = eventData is not PointerEventData;
    public void OnDeselect(BaseEventData eventData) => controllerFocused = false;

    internal void RestoreControllerFocus() => controllerFocused = true;

    private void LateUpdate() => Refresh();

    private void Refresh()
    {
        if (control == null || background == null) return;
        bool editing = control is InputField input && input.isFocused;
        bool highlighted = isActiveAndEnabled && control.IsInteractable() &&
            (hovered || controllerFocused || editing);
        Sprite sprite = highlighted ? lightTile : darkTile;
        if (background.sprite != sprite) background.sprite = sprite;
        if (label == null) return;
        Color color = highlighted ? CrystalText.Accent : normalLabel;
        if (label.color != color) label.color = color;
    }
}
