using System;
using UnityEngine;

[CreateAssetMenu(fileName = "ComicCatalog", menuName = "Feral Fighter/Comics/Catalog")]
public sealed class ComicCatalog : ScriptableObject
{
    [Tooltip("Arcs appear left to right. Chapters within each arc appear top to bottom.")]
    public ComicArc[] arcs = Array.Empty<ComicArc>();
}
