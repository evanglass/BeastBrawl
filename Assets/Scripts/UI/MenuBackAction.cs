#if !UNITY_SERVER || UNITY_EDITOR
using UnityEngine;
using UnityEngine.UI;

// Lets keyboard and controller Back use the same action as the visible arrow.
[RequireComponent(typeof(Button))]
internal sealed class MenuBackAction : MonoBehaviour
{
    internal static bool TryGoBack()
    {
        foreach (var action in FindObjectsByType<MenuBackAction>(FindObjectsSortMode.None))
        {
            var button = action.GetComponent<Button>();
            if (!button.isActiveAndEnabled || !button.IsInteractable()) continue;
            button.onClick.Invoke();
            return true;
        }
        return false;
    }
}
#endif
