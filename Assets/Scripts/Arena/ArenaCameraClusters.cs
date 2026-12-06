using System.Collections.Generic;
using UnityEngine;

// Groups are local to the client. A group only describes who fits in a view.
internal sealed class ArenaCameraClusters
{
    internal readonly struct Fighter
    {
        internal readonly ulong Id;
        internal readonly Bounds Bounds;

        internal Fighter(ulong id, Bounds bounds)
        {
            Id = id;
            Bounds = bounds;
        }
    }

    internal sealed class Group
    {
        internal readonly List<ulong> Members = new(8);
    }

    private readonly List<Group> groups = new(8);
    private readonly Stack<Group> availableGroups = new(8);
    private HashSet<(ulong, ulong)> previousLinks = new();
    private HashSet<(ulong, ulong)> links = new();
    private readonly List<ulong> spectatorMembers = new(8);
    internal int FighterCount { get; private set; }

    internal void Reset()
    {
        ClearGroups();
        links.Clear();
        previousLinks.Clear();
        spectatorMembers.Clear();
        FighterCount = 0;
    }

    internal void Update(List<Fighter> fighters, float mergeDistance, float splitDistance, HashSet<ulong> localFighters = null)
    {
        FighterCount = fighters.Count;
        ClearGroups();
        foreach (var fighter in fighters)
        {
            var group = availableGroups.Count > 0 ? availableGroups.Pop() : new Group();
            group.Members.Add(fighter.Id);
            groups.Add(group);
        }

        // Build the groups from current positions before filling in lone fighters.
        // Only real proximity links carry over to the wider split distance.
        links.Clear();
        float mergeLimit = mergeDistance * mergeDistance;
        float splitLimit = splitDistance * splitDistance;
        for (int i = 0; i < fighters.Count; i++)
        {
            var fighter = fighters[i];
            for (int j = i + 1; j < fighters.Count; j++)
            {
                var other = fighters[j];
                var pair = (fighter.Id, other.Id);
                float limit = previousLinks.Contains(pair) ? splitLimit : mergeLimit;
                if (PlanarGapSquared(fighter.Bounds, other.Bounds) > limit) continue;

                links.Add(pair);
                var first = FindGroup(fighter.Id);
                var second = FindGroup(other.Id);
                if (first != second) Join(first, second);
            }
        }
        (previousLinks, links) = (links, previousLinks);

        if (localFighters != null && localFighters.Count > 1)
        {
            Group party = null;
            foreach (var fighter in fighters)
            {
                if (!localFighters.Contains(fighter.Id)) continue;
                Group group = FindGroup(fighter.Id);
                if (party == null) party = group;
                else if (party != group) Join(party, group);
            }
        }

        JoinLoneFighters(fighters);
    }

    internal Group FindGroup(ulong id)
    {
        foreach (var group in groups)
            if (group.Members.Contains(id)) return group;
        return null;
    }

    private void JoinLoneFighters(List<Fighter> fighters)
    {
        while (groups.Count > 1)
        {
            Group lone = null;
            Group nearest = null;
            float distance = float.PositiveInfinity;
            for (int i = 0; i < groups.Count; i++)
            {
                var candidate = groups[i];
                if (candidate.Members.Count != 1) continue;
                Bounds bounds = fighters[Find(fighters, candidate.Members[0])].Bounds;
                for (int j = 0; j < groups.Count; j++)
                {
                    if (i == j) continue;
                    foreach (ulong member in groups[j].Members)
                    {
                        float gap = PlanarGapSquared(bounds, fighters[Find(fighters, member)].Bounds);
                        if (gap >= distance) continue;
                        lone = candidate;
                        nearest = groups[j];
                        distance = gap;
                    }
                }
            }

            if (lone == null) return;
            Join(nearest, lone);
        }
    }

    private void Join(Group destination, Group added)
    {
        destination.Members.AddRange(added.Members);
        groups.Remove(added);
        Recycle(added);
    }

    private void ClearGroups()
    {
        foreach (var group in groups) Recycle(group);
        groups.Clear();
    }

    private void Recycle(Group group)
    {
        group.Members.Clear();
        availableGroups.Push(group);
    }

    internal Group SpectatorGroup()
    {
        Group best = null;
        bool foundSurvivors = false;
        foreach (var group in groups)
        {
            bool related = group.Members.Exists(spectatorMembers.Contains);
            if (foundSurvivors && !related) continue;
            if (best == null || (related && !foundSurvivors) || group.Members.Count > best.Members.Count ||
                (group.Members.Count == best.Members.Count && LowestId(group) < LowestId(best)))
            {
                best = group;
                foundSurvivors = related;
            }
        }

        if (best == null) return null;
        spectatorMembers.Clear();
        spectatorMembers.AddRange(best.Members);
        return best;
    }

    private static ulong LowestId(Group group)
    {
        ulong lowest = ulong.MaxValue;
        foreach (ulong id in group.Members)
            if (id < lowest) lowest = id;
        return lowest;
    }

    internal static int Find(List<Fighter> fighters, ulong id)
    {
        for (int i = 0; i < fighters.Count; i++)
            if (fighters[i].Id == id) return i;
        return -1;
    }

    internal static Bounds GetBounds(Group group, List<Fighter> fighters)
    {
        Bounds bounds = fighters[Find(fighters, group.Members[0])].Bounds;
        for (int i = 1; i < group.Members.Count; i++)
            bounds.Encapsulate(fighters[Find(fighters, group.Members[i])].Bounds);
        return bounds;
    }

    internal static float SizeFor(Bounds bounds, float aspect, Vector2 padding) =>
        Mathf.Max((bounds.extents.x + padding.x) / aspect, bounds.extents.y + padding.y);

    private static float PlanarGapSquared(Bounds a, Bounds b)
    {
        Vector3 offset = a.center - b.center;
        Vector3 extent = a.extents + b.extents;
        float x = Mathf.Max(0f, Mathf.Abs(offset.x) - extent.x);
        float y = Mathf.Max(0f, Mathf.Abs(offset.y) - extent.y);
        return x * x + y * y;
    }
}
