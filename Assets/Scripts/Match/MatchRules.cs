public enum MatchGameMode { FreeForAll, TeamFight }

public static class MatchRules
{
    public const int Human = 0;
    public const int RandomBot = -1;
    public const int NoTeam = 0;
    public const int MaxSlots = 8;

    public static int TeamForSlot(MatchGameMode mode, int teamSize, int slot) =>
        mode == MatchGameMode.TeamFight ? slot / teamSize + 1 : NoTeam;

    public static bool CharacterAllowed(int character, int team, bool bot = false)
    {
        var fighter = (PlayerVisual.Character)character;
        bool counterpart = PlayerVisual.OriginalCharacter(fighter) != fighter;
        return (team == 2 ? counterpart : !counterpart) && MatchContent.Current.IsCharacterEnabled(character, bot);
    }

    internal static int NextCharacter(int current, int team, bool bot = false)
    {
        for (int i = current + 1; i <= (int)PlayerVisual.Character.Mamba; i++)
            if (CharacterAllowed(i, team, bot)) return i;
        return Human;
    }

    internal static int ReplacementCharacter(int current, int team, bool bot = false)
    {
        if (CharacterAllowed(current, team, bot)) return current;
        var original = PlayerVisual.OriginalCharacter((PlayerVisual.Character)current);
        var candidate = team == 2 ? original switch
        {
            PlayerVisual.Character.Eagle => PlayerVisual.Character.Hawk,
            PlayerVisual.Character.Bear => PlayerVisual.Character.BlackBear,
            PlayerVisual.Character.Cougar => PlayerVisual.Character.Panther,
            PlayerVisual.Character.Snake => PlayerVisual.Character.Mamba,
            _ => PlayerVisual.Character.None
        } : original;
        return CharacterAllowed((int)candidate, team, bot) ? (int)candidate : NextCharacter(Human, team, bot);
    }

    internal static int RandomBotCharacter(int team)
    {
        var candidates = new System.Collections.Generic.List<int>();
        for (int i = NextCharacter(Human, team, bot: true); i != Human; i = NextCharacter(i, team, bot: true))
            candidates.Add(i);
        return candidates.Count == 0 ? Human : candidates[UnityEngine.Random.Range(0, candidates.Count)];
    }

    public static bool ValidRoster(MatchGameMode mode, int teamSize, int[] slots, bool simulation)
    {
        if (slots == null || !MatchContent.Current.IsModeEnabled(mode))
            return false;
        if (mode == MatchGameMode.TeamFight)
        {
            if (teamSize < 2 || teamSize > 4 || slots.Length != teamSize * 2) return false;
        }
        else if (slots.Length < 2 || slots.Length > 4) return false;

        int humans = 0;
        for (int i = 0; i < slots.Length; i++)
        {
            int slot = slots[i];
            int team = TeamForSlot(mode, teamSize, i);
            if (slot == Human)
            {
                if (NextCharacter(Human, team) == Human) return false;
                humans++;
            }
            else if (slot == RandomBot)
            {
                if (NextCharacter(Human, team, bot: true) == Human) return false;
            }
            else if (!CharacterAllowed(slot, team, bot: true)) return false;
        }
        return !simulation || humans == 0;
    }

    // Reserved bots count toward team balance even before their fighters spawn.
    public static int FindHumanSlot(MatchGameMode mode, int teamSize, int[] slots, int occupiedMask, int requiredTeam = 0)
    {
        int first = -1;
        int second = -1;
        int firstCount = 0;
        int secondCount = 0;
        for (int i = 0; i < slots.Length; i++)
        {
            int team = TeamForSlot(mode, teamSize, i);
            bool occupied = slots[i] != Human || (occupiedMask & (1 << i)) != 0;
            if (team == 2)
            {
                if (occupied) secondCount++;
                else if (second < 0) second = i;
            }
            else
            {
                if (occupied) firstCount++;
                else if (first < 0) first = i;
            }
        }
        if (requiredTeam == 1) return first;
        if (requiredTeam == 2) return second;
        return first >= 0 && (second < 0 || firstCount <= secondCount) ? first : second;
    }

    public static bool AreOpposingTeams(int first, int second) => first == NoTeam || first != second;

    public static int WinningTeam(int survivingTeams) =>
        survivingTeams == 1 ? 1 : survivingTeams == 2 ? 2 : NoTeam;

    public static string ModeLabel(MatchGameMode mode, int teamSize) =>
        mode == MatchGameMode.TeamFight ? $"Team Fight · {teamSize}v{teamSize}" : "Free For All";
}
