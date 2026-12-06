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
                if (scene.name == "MainMenu" && child.TryGetComponent(out Text header))
                {
                    if (child.name is "ONLINE GAME" or "LAN GAME" or "FIND A LAN GAME") StyleTitle(header);
                    else if (child.name == "Status") CrystalText.Apply(header);
                }
                Image image = child.GetComponent<Image>();
                if (image == null) continue;
                if (scene.name == "MainMenu" && child.name == "Background")
                    StyleBackground(image);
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
                CreateMainMenuPages((RectTransform)root.transform, scene);
        }
    }

    private static void CreateMainMenuPages(RectTransform canvas, Scene scene)
    {
        Transform main = canvas.Find("Main Menu");
        if (main == null || main.TryGetComponent<MainMenuLayout>(out _)) return;
        Button primary = main.Find("Online Game Button")?.GetComponent<Button>();
        RectTransform heading = main.Find("FERAL FIGHTERS") as RectTransform;
        if (primary == null || heading == null) return;

        if (canvas.TryGetComponent(out Canvas menuCanvas)) menuCanvas.pixelPerfect = true;
        Button comics = CreateMenuButton(primary, main, "Comics");
        ComicTimeline.AddPage(primary, canvas, main, comics);

        Button options = CreateMenuButton(primary, main, "Options");
        options.onClick.AddListener(() => Object.FindFirstObjectByType<LocalAudioSettingsUI>()?.OpenFrom(options));
        Button credits = CreateMenuButton(primary, main, "Credits");
        MenuCredits.AddPage(primary, canvas, main, credits);

        RectTransform logo = heading;
        if (title != null)
        {
            Image artwork = CreateImage("Menu title artwork", heading, title);
            artwork.preserveAspect = true;
            var lighting = Resources.Load<Material>("MenuArt/TitleRelief");
            if (lighting != null && lighting.shader.isSupported) artwork.material = lighting;
            logo = artwork.rectTransform;
            heading.GetComponent<Text>().enabled = false;
        }
        var layout = main.gameObject.AddComponent<MainMenuLayout>();
        Button quit = main.Find("Quit Button")?.GetComponent<Button>();
        layout.Configure(heading, logo, new[] { primary, comics, options, credits, quit });
        if (quit != null) QuitConfirmation.Bind(canvas, main.GetComponent<CanvasGroup>(), quit);
        if (!StudioOpening.PlayOnce(scene, layout) && !MenuIntro.PlayOnce(scene, layout)) layout.ShowImmediately();
    }
}
#endif
