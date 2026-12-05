#if !UNITY_SERVER || UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;
using static MenuTheme;
using static MenuView;

// Applies the menu theme on scene load and connects the main-menu entries.
internal static class MenuPresentation
{
    private static Sprite title, card;
    private static TMP_FontAsset meshFont;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initialize()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneLoaded += SceneLoaded;
        for (int i = 0; i < SceneManager.sceneCount; i++)
            SceneLoaded(SceneManager.GetSceneAt(i), LoadSceneMode.Additive);
    }

    private static void StyleSceneFonts(Scene scene)
    {
        var font = CrystalText.DisplayFont;
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var label in root.GetComponentsInChildren<Text>(true))
                CrystalText.ApplyFont(label);
            if (font == null) continue;
            foreach (var label in root.GetComponentsInChildren<TMP_Text>(true))
            {
                if (meshFont == null)
                {
                    meshFont = TMP_FontAsset.CreateFontAsset(font);
                    if (meshFont == null) break;
                    if (label.font != null)
                        meshFont.fallbackFontAssetTable = new List<TMP_FontAsset> { label.font };
                }
                label.font = meshFont;
            }
        }
    }

    private static void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!scene.isLoaded) return;
        StyleSceneFonts(scene);
        if (scene.name != "MainMenu" && scene.name != "NGO_Setup") return;
        if (title == null && scene.name == "MainMenu") title = LoadArt("Title");
        if (card == null && scene.name == "NGO_Setup") card = LoadArt("CharacterCard");
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (var button in root.GetComponentsInChildren<Button>(true))
            {
                if (button.name is "Back Button" or "Join Back Button") StyleBackButton(button);
                else StyleButton(button);
            }
            foreach (var input in root.GetComponentsInChildren<InputField>(true))
                StyleInput(input);
            if (scene.name == "NGO_Setup" && root.name == "Lobby Canvas" && root.GetComponent<LobbyCardPresentation>() == null)
                root.AddComponent<LobbyCardPresentation>();
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                if (scene.name == "MainMenu" && child.name == "FERAL FIGHTERS" && title != null)
                {
                    Text heading = child.GetComponent<Text>();
                    if (heading != null && child.Find("Menu title artwork") == null)
                    {
                        Image logo = CreateImage("Menu title artwork", child, title);
                        logo.preserveAspect = true;
                        logo.rectTransform.sizeDelta = new Vector2(840, 380);
                        logo.rectTransform.anchoredPosition = new Vector2(0, -90);
                        heading.enabled = false;
                    }
                }
                if (scene.name == "MainMenu" && child.TryGetComponent(out Text header))
                {
                    if (child.name is "ONLINE GAME" or "LAN GAME" or "FIND A LAN GAME") StyleTitle(header);
                    else if (child.name == "Status") CrystalText.Apply(header);
                }
                Image image = child.GetComponent<Image>();
                if (image == null) continue;
                if (scene.name == "MainMenu" && child.name == "Background")
                {
                    StyleBackground(image);
                }
                else if (scene.name == "NGO_Setup" && child.name == "Lobby Panel")
                {
                    StyleBackground(image); // LobbyUI controls visibility and alpha.
                }
                else if (scene.name == "NGO_Setup" && child.name == "Match Results Panel")
                {
                    StyleBackground(image);
                }
                else if (scene.name == "NGO_Setup" && child.name.StartsWith("Player Card ") && card != null)
                {
                    image.sprite = card;
                }
            }
            if (scene.name == "MainMenu" && root.name == "Menu Canvas")
                CreateMainMenuPages(root.transform);
        }
        if (scene.name == "MainMenu") MenuIntro.PlayOnce(scene);
    }

    private static void CreateMainMenuPages(Transform canvas)
    {
        Transform main = canvas.Find("Main Menu");
        if (main == null || main.Find("Comics Button") != null) return;
        Button template = main.Find("Online Game Button")?.GetComponent<Button>();
        if (template == null) return;

        Button comics = CreateMenuButton(template, main, "Comics", y: -184);
        ComicTimeline.AddPage(template, canvas, main, comics);

        Button options = CreateMenuButton(template, main, "Options", y: -258);
        options.onClick.AddListener(() => Object.FindFirstObjectByType<LocalAudioSettingsUI>()?.OpenFrom(options));
        Button credits = CreateMenuButton(template, main, "Credits", y: -332);
        MenuCredits.AddPage(template, canvas, main, credits);

        if (main.Find("Quit Button") is RectTransform quit)
            quit.anchoredPosition = new Vector2(0, -406);
    }

}
#endif
