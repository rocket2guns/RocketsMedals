using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MedalMod;

public class Dialog_MedalCatalog : Window
{
    private static readonly Color HeaderLineColor = new(1f, 1f, 1f, 0.15f);
    private static readonly Color LockedIconColor = new(0.5f, 0.5f, 0.5f, 1f);
    private static readonly Color StatColor = new(0.5f, 0.8f, 0.5f);
    private static readonly Color SeparatorColor = new(1f, 1f, 1f, 0.08f);

    private Vector2 _scrollPosition;
    private readonly List<ThingDef> _medals = new();
    /// <summary>Locked defs and their tooltip, snapshotted when the dialog opens.</summary>
    private readonly Dictionary<ThingDef, TaggedString> _lockedTips = new();

    // Def icons are stable between def builds, so this outlives the dialog; startup drops it.
    private static readonly Dictionary<Texture, Texture2D> _grayscaleCache = new();

    private const float ICON_SIZE = 64f;
    private const float ROW_PADDING = 10f;
    private const float MIN_ROW_HEIGHT = 80f;
    private const float WINDOW_WIDTH = 500f;
    private const float WINDOW_HEIGHT = 600f;

    public Dialog_MedalCatalog()
    {
        doCloseX = true;
        doCloseButton = false;
        absorbInputAroundWindow = false;
        forcePause = false;

        var allDefs = DefDatabase<ThingDef>.AllDefsListForReading;
        for (var i = 0; i < allDefs.Count; i++)
        {
            var def = allDefs[i];
            if (def.thingClass == null || !typeof(RocketMedal).IsAssignableFrom(def.thingClass)) continue;
            InsertSorted(def);
        }

        for (var i = 0; i < _medals.Count; i++)
        {
            var tip = LockedTip(_medals[i]);
            if (tip != null) _lockedTips[_medals[i]] = tip.Value;
        }
    }

    /// <summary>Stable insertion, so defs with equal order and label keep their database order.</summary>
    private void InsertSorted(ThingDef def)
    {
        var index = _medals.Count;
        while (index > 0 && Compare(_medals[index - 1], def) > 0)
            index--;
        _medals.Insert(index, def);
    }

    private static int Compare(ThingDef a, ThingDef b)
    {
        var byOrder = a.uiOrder.CompareTo(b.uiOrder);
        return byOrder != 0 ? byOrder : string.Compare(a.label, b.label, StringComparison.CurrentCulture);
    }

    private static TaggedString? LockedTip(ThingDef def)
    {
        var recipes = DefDatabase<RecipeDef>.AllDefsListForReading;
        for (var i = 0; i < recipes.Count; i++)
        {
            var recipe = recipes[i];
            if (recipe.ProducedThingDef != def) continue;
            if (recipe.researchPrerequisites == null) return null;

            var length = 0;
            foreach (var research in recipe.researchPrerequisites)
                if (!research.IsFinished)
                    length += (research.LabelCap.RawText?.Length ?? 0) + 2;
            if (length == 0) return null;

            var sb = new SpanBuilder(length < CharBuffer._2048 ? stackalloc char[CharBuffer._2048] : new char[length + 1]);
            foreach (var research in recipe.researchPrerequisites)
            {
                if (research.IsFinished) continue;
                if (!sb.IsEmpty) sb.Append(", ");
                sb.Append((string)research.LabelCap);
            }
            return "ROCKET_MedalLockedResearch".Translate(sb.ToString());
        }
        return null;
    }

    /// <summary>The cache is keyed on def icons, and a language change destroys and reloads every mod texture.</summary>
    internal static void DropGrayscaleCache()
    {
        foreach (var gray in _grayscaleCache.Values)
            if (gray != null) UnityEngine.Object.Destroy(gray);
        _grayscaleCache.Clear();
    }

    private static Texture2D GetGrayscale(Texture src)
    {
        if (src == null) return null;
        if (_grayscaleCache.TryGetValue(src, out var cached) && cached != null) return cached;

        var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32);
        Graphics.Blit(src, rt);
        var prev = RenderTexture.active;
        RenderTexture.active = rt;

        var tex = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);

        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);

        var px = tex.GetPixels();
        for (var i = 0; i < px.Length; i++)
        {
            var c = px[i];
            var l = 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
            px[i] = new Color(l, l, l, c.a);
        }
        tex.SetPixels(px);
        tex.Apply();

        _grayscaleCache[src] = tex;
        return tex;
    }

    public override Vector2 InitialSize => new(WINDOW_WIDTH, WINDOW_HEIGHT);

    public override void DoWindowContents(Rect inRect)
    {
        Text.Font = GameFont.Medium;
        var headerRect = new Rect(inRect.x, inRect.y, inRect.width, 35f);
        Widgets.Label(headerRect, "ROCKET_MedalCatalog".Translate());
        Text.Font = GameFont.Small;

        GUI.color = HeaderLineColor;
        Widgets.DrawLineHorizontal(inRect.x, headerRect.yMax + 2f, inRect.width);
        GUI.color = Color.white;

        var listRect = new Rect(inRect.x, headerRect.yMax + 10f, inRect.width, inRect.height - headerRect.height - 10f);
        var viewWidth = listRect.width - 16f;

        var totalHeight = 0f;
        for (var i = 0; i < _medals.Count; i++)
            totalHeight += GetRowHeight(_medals[i], viewWidth) + ROW_PADDING;
        var viewRect = new Rect(0f, 0f, viewWidth, totalHeight);

        Widgets.BeginScrollView(listRect, ref _scrollPosition, viewRect);

        var curY = 0f;
        for (var i = 0; i < _medals.Count; i++)
            DrawMedalRow(_medals[i], viewWidth, ref curY);

        Widgets.EndScrollView();
    }

    private float GetRowHeight(ThingDef def, float width)
    {
        var textWidth = width - ICON_SIZE - (ROW_PADDING * 3);
        var height = ROW_PADDING;

        Text.Font = GameFont.Small;
        height += Text.CalcHeight(def.LabelCap, textWidth) + 2f;

        Text.Font = GameFont.Tiny;
        height += Text.CalcHeight(def.description ?? "", textWidth) + 2f;

        var statText = MedalDefText.For(def).StatSummary;
        if (!statText.NullOrEmpty())
            height += Text.CalcHeight(statText, textWidth) + 2f;

        var ext = def.GetModExtension<MedalExtension>();
        if (ModsConfig.RoyaltyActive && (ext?.honorAwarded ?? 0) > 0)
            height += 18f + 2f;

        height += ROW_PADDING;
        Text.Font = GameFont.Small;
        return Mathf.Max(MIN_ROW_HEIGHT, height);
    }

    private void DrawMedalRow(ThingDef def, float width, ref float curY)
    {
        var defText = MedalDefText.For(def);
        var rowHeight = GetRowHeight(def, width);
        var rowRect = new Rect(0f, curY, width, rowHeight);

        if (Mouse.IsOver(rowRect))
            Widgets.DrawHighlight(rowRect);

        var iconRect = new Rect(ROW_PADDING, curY + (rowHeight - ICON_SIZE) / 2f, ICON_SIZE, ICON_SIZE);
        if (_lockedTips.TryGetValue(def, out var lockedTip))
        {
            var gray = GetGrayscale(def.uiIcon);
            if (gray != null)
            {
                GUI.color = LockedIconColor;
                GUI.DrawTexture(iconRect, gray);
                GUI.color = Color.white;
            }
            else
            {
                Widgets.DefIcon(iconRect, def);
            }

            var lockSize = ICON_SIZE * 0.4f;
            GUI.color = Dialog_MedalAwarded.GoldColor;
            GUI.DrawTexture(
                new Rect(iconRect.xMax - lockSize, iconRect.yMax - lockSize, lockSize, lockSize),
                MedalTextures.LockedIcon);
            GUI.color = Color.white;

            TooltipHandler.TipRegion(iconRect, lockedTip);
        }
        else
        {
            Widgets.DefIcon(iconRect, def);
        }

        var textX = iconRect.xMax + ROW_PADDING;
        var textWidth = width - ICON_SIZE - (ROW_PADDING * 3);
        var textY = curY + ROW_PADDING;

        var nameValue = defText.Title;
        Text.Font = GameFont.Small;
        var nameHeight = Text.CalcHeight(nameValue, textWidth);
        Widgets.Label(new Rect(textX, textY, textWidth, nameHeight), nameValue);
        textY += nameHeight + 2f;

        Text.Font = GameFont.Tiny;
        GUI.color = Color.gray;
        var desc = def.description ?? "";
        var descHeight = Text.CalcHeight(desc, textWidth);
        Widgets.Label(new Rect(textX, textY, textWidth, descHeight), desc);
        GUI.color = Color.white;
        textY += descHeight + 2f;

        var ext = def.GetModExtension<MedalExtension>();
        var honor = ext?.honorAwarded ?? 0;
        if (ModsConfig.RoyaltyActive && honor > 0)
        {
            GUI.color = Dialog_MedalAwarded.GoldColor;
            var iconSize = 14f;
            var gap = 4f;
            if (MedalTextures.HonorIcon != null)
                GUI.DrawTexture(new Rect(textX, textY + 2f, iconSize, iconSize), MedalTextures.HonorIcon);
            Widgets.Label(new Rect(textX + iconSize + gap, textY, textWidth - iconSize - gap, 18f), HonorText.Label(honor));
            GUI.color = Color.white;
            textY += 18f + 2f;
        }

        var statText = defText.StatSummary;
        if (!statText.NullOrEmpty())
        {
            Text.Font = GameFont.Tiny;
            GUI.color = StatColor;
            var statHeight = Text.CalcHeight(statText, textWidth);
            Widgets.Label(new Rect(textX, textY, textWidth, statHeight), statText);
            GUI.color = Color.white;
        }

        Text.Font = GameFont.Small;

        GUI.color = SeparatorColor;
        Widgets.DrawLineHorizontal(0f, curY + rowHeight, width);
        GUI.color = Color.white;

        curY += rowHeight + ROW_PADDING;
    }
}
