using System;
using UnityEngine;

[CreateAssetMenu(fileName = "ComicArc", menuName = "Feral Fighter/Comics/Arc")]
public sealed class ComicArc : ScriptableObject
{
    [Tooltip("Optional heading above this arc's column.")]
    public string title;
    public ComicChapter[] chapters = Array.Empty<ComicChapter>();
}

[Serializable]
public sealed class ComicChapter
{
    public string title;
    [Tooltip("Optional shorter title for the timeline card.")]
    public string cardTitle;
    [Tooltip("Show this chapter as a coming-soon card and message while its pages are unavailable.")]
    public bool comingSoon;
    public Texture2D[] pages = Array.Empty<Texture2D>();

    [Tooltip("Optional cover. If empty, the first page supplies the cover.")]
    public Texture2D thumbnail;

    [Tooltip("Optional cover rectangle in source pixels, measured from the bottom left. Leave at zero for the full image.")]
    public Rect thumbnailCrop;

    public Color captionColor = new Color32(167, 128, 220, 255);
}
