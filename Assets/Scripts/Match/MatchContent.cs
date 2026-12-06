using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[CreateAssetMenu(menuName = "Feral Fighter/Match Content")]
public sealed class MatchContent : ScriptableObject
{
    // Arena flags use the same stable indices as the network arena mask.
    [Flags]
    private enum Arenas
    {
        Desert = 1 << 0, Mountains = 1 << 1, City = 1 << 2,
        Forest = 1 << 3, EnchantedForest = 1 << 4,
        All = Desert | Mountains | City | Forest | EnchantedForest
    }

    [Flags]
    private enum Modes { FreeForAll = 1, TeamFight = 2, All = FreeForAll | TeamFight }

    [Flags]
    private enum Fighters
    {
        Eagle = 1 << 0, Bear = 1 << 1, Cougar = 1 << 2, Snake = 1 << 3,
        Hawk = 1 << 4, BlackBear = 1 << 5, Panther = 1 << 6, Mamba = 1 << 7,
        All = Eagle | Bear | Cougar | Snake | Hawk | BlackBear | Panther | Mamba
    }

    [Tooltip("An enabled arena must also be included in the active build profile.")]
    [SerializeField] private Arenas availableArenas = Arenas.All;
    [Tooltip("Initially selected in Start Custom Game. Applies only to available arenas.")]
    [SerializeField] private Arenas defaultCustomArenas = Arenas.All & ~Arenas.Forest;
    [Tooltip("Rotation for public matchmaking and the legacy LAN flow.")]
    [SerializeField] private Arenas standardArenaRotation = Arenas.All & ~Arenas.Forest;
    [Tooltip("Modes offered in Start Custom Game. Public matchmaking uses Free For All.")]
    [SerializeField] private Modes customGameModes = Modes.All;
    [Tooltip("Fighters enabled for this build. Team 2 only uses Hawk, Black Bear, Panther and Mamba.")]
    [SerializeField] private Fighters availableCharacters = Fighters.All;
    [Tooltip("Subset of enabled fighters that can also be used as bots.")]
    [SerializeField] private Fighters availableBots = Fighters.All;

    private static MatchContent current;

    internal static MatchContent Current
    {
        get
        {
            if (current == null)
            {
                current = Resources.Load<MatchContent>("MatchContent");
                if (current == null)
                {
                    Debug.LogWarning("Resources/MatchContent is missing. Using the default match content.");
                    current = CreateInstance<MatchContent>();
                }
            }
            return current;
        }
    }

    internal static readonly string[] ArenaNames =
    {
        "Desert", "Mountains", "City", "Forest", "Enchanted Forest"
    };

    internal bool IsArenaAvailable(int index) =>
        index >= 0 && index < SceneLoader.CustomArenas.Length &&
        ((int)availableArenas & (1 << index)) != 0 &&
        SceneUtility.GetBuildIndexByScenePath($"Assets/Scenes/{SceneLoader.CustomArenas[index]}.unity") >= 0;

    internal int DefaultArenaMask()
    {
        int mask = 0;
        for (int i = 0; i < SceneLoader.CustomArenas.Length; i++)
            if (IsArenaAvailable(i) && ((int)defaultCustomArenas & (1 << i)) != 0)
                mask |= 1 << i;
        return mask;
    }

    internal List<string> GetStandardRotation()
    {
        var rotation = new List<string>();
        for (int i = 0; i < SceneLoader.CustomArenas.Length; i++)
            if (IsArenaAvailable(i) && ((int)standardArenaRotation & (1 << i)) != 0)
                rotation.Add(SceneLoader.CustomArenas[i]);
        return rotation;
    }

    internal bool IsModeEnabled(MatchGameMode mode) => mode switch
    {
        MatchGameMode.FreeForAll => (customGameModes & Modes.FreeForAll) != 0,
        MatchGameMode.TeamFight => (customGameModes & Modes.TeamFight) != 0,
        _ => false
    };

    internal bool IsCharacterEnabled(int character, bool bot)
    {
        if (character < (int)PlayerVisual.Character.Eagle || character > (int)PlayerVisual.Character.Mamba)
            return false;
        var flag = (Fighters)(1 << (character - 1));
        return (availableCharacters & flag) != 0 && (!bot || (availableBots & flag) != 0);
    }
}
