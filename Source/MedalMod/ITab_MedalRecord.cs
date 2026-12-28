using RimWorld;
using UnityEngine;
using Verse;

namespace MedalMod;

public class ITab_MedalRecord : ITab
{
    private static readonly Color GoldColor = new(0.9f, 0.85f, 0.4f);
    private static readonly Color GreenColor = new(0.4f, 0.9f, 0.4f);
    private static readonly Color MutedColor = new(0.7f, 0.7f, 0.7f);

    public ITab_MedalRecord()
    {
        this.size = new Vector2(400f, 520f);
        this.labelKey = "ROCKET_Record";
    }

    public override bool IsVisible => SelThing is RocketMedal;

    protected override void FillTab()
    {
        if (SelThing is not RocketMedal medal) return;

        var strings = medal.Strings;
        var defText = MedalDefText.For(medal.def);
        var rect = new Rect(0f, 0f, size.x, size.y).ContractedBy(16f);
        var curY = rect.y;

        var iconSize = 128f;
        var iconRect = new Rect(rect.x + (rect.width - iconSize) / 2f, curY, iconSize, iconSize);
        Widgets.ThingIcon(iconRect, medal);
        curY += iconSize + 10f;

        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleCenter;
        var medalLabel = strings.Label;
        var nameHeight = Text.CalcHeight(medalLabel, rect.width);
        Widgets.Label(new Rect(rect.x, curY, rect.width, nameHeight), medalLabel);
        curY += nameHeight + 6f;

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleCenter;

        if (medal.BiocodeComp is { Biocoded: true, CodedPawn: not null })
        {
            ref readonly var awardLine = ref strings.AwardedToLine(medal.BiocodeComp.CodedPawn);
            var awardHeight = Text.CalcHeight(awardLine.Plain, rect.width);
            Widgets.Label(new Rect(rect.x, curY, rect.width, awardHeight), awardLine.Tagged);
            curY += awardHeight + 4f;
        }

        if (medal.awardedBy != null)
        {
            Text.Font = GameFont.Tiny;
            GUI.color = MutedColor;
            ref readonly var presenterLine = ref strings.PresentedByLine(medal.awardedBy);
            var presenterHeight = Text.CalcHeight(presenterLine.Plain, rect.width);
            Widgets.Label(new Rect(rect.x, curY, rect.width, presenterHeight), presenterLine.Tagged);
            curY += presenterHeight + 4f;
            Text.Font = GameFont.Small;
        }

        if (medal.awardedTick >= 0)
        {
            Text.Font = GameFont.Tiny;
            var dateLine = strings.DateLine;

            GUI.color = MutedColor;
            var dateHeight = Text.CalcHeight(dateLine, rect.width);
            Widgets.Label(new Rect(rect.x, curY, rect.width, dateHeight), dateLine);
            GUI.color = Color.white;
            curY += dateHeight + 4f;
            Text.Font = GameFont.Small;
        }

        if (medal.awardedTick >= 0)
        {
            Text.Font = GameFont.Tiny;
            var days = (Find.TickManager.TicksGame - medal.awardedTick) / GenDate.TicksPerDay;
            GUI.color = MutedColor;
            ref readonly var daysText = ref strings.WornForLine(days);
            var daysHeight = Text.CalcHeight(daysText.Plain, rect.width);
            Widgets.Label(new Rect(rect.x, curY, rect.width, daysHeight), daysText.Tagged);
            GUI.color = Color.white;
            curY += daysHeight + 4f;
            Text.Font = GameFont.Small;
        }

        curY += 6f;

        if (!medal.citation.NullOrEmpty())
        {
            GUI.color = GoldColor;
            Text.Anchor = TextAnchor.MiddleCenter;
            var citationText = strings.QuotedCitation;
            var citationHeight = Text.CalcHeight(citationText, rect.width - 40f);
            Widgets.Label(new Rect(rect.x + 20f, curY, rect.width - 40f, citationHeight), citationText);
            GUI.color = Color.white;
            curY += citationHeight + 12f;
        }

        var ext = medal.def.GetModExtension<MedalExtension>();
        var honor = ext?.honorAwarded ?? 0;
        if (ModsConfig.RoyaltyActive && honor > 0)
        {
            Text.Font = GameFont.Tiny;
            GUI.color = GoldColor;
            Text.Anchor = TextAnchor.MiddleCenter;
            var crownSize = 14f;
            var honorLabel = HonorText.Label(honor);
            var totalWidth = crownSize + 4f + Text.CalcSize(honorLabel).x;
            var startX = rect.x + (rect.width - totalWidth) / 2f;
            if (MedalTextures.HonorIcon != null)
                GUI.DrawTexture(new Rect(startX, curY + 5f, crownSize, crownSize), MedalTextures.HonorIcon);
            Widgets.Label(new Rect(startX + crownSize + 4f, curY, totalWidth - crownSize - 4f, 24f), honorLabel);
            curY += 8f + 24f;
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        var statLines = defText.ColonStatLines;
        if (statLines.Length > 0)
        {
            Text.Font = GameFont.Tiny;
            GUI.color = GreenColor;
            Text.Anchor = TextAnchor.MiddleCenter;
            for (var i = 0; i < statLines.Length; i++)
            {
                Widgets.Label(new Rect(rect.x, curY, rect.width, 24f), statLines[i]);
                curY += 24f;
            }
            GUI.color = Color.white;
            curY += 8f;
            Text.Font = GameFont.Small;
        }

        if (MedalMod.Settings.MedalDynamicTraits && medal.BiocodeComp is not { Biocoded: true })
        {
            Text.Font = GameFont.Tiny;
            var removeLines = defText.TraitRemoveLines;
            var addLines = defText.TraitAddLines;
            if (removeLines.Length > 0 || addLines.Length > 0)
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                for (var i = 0; i < removeLines.Length; i++)
                {
                    GUI.color = Color.grey;
                    Widgets.Label(new Rect(rect.x, curY, rect.width, 24f), removeLines[i]);
                    curY += 24f;
                }
                for (var i = 0; i < addLines.Length; i++)
                {
                    GUI.color = Color.grey;
                    Widgets.Label(new Rect(rect.x, curY, rect.width, 24f), addLines[i]);
                    curY += 24f;
                }
                GUI.color = Color.white;
                Text.Font = GameFont.Small;
            }
        }

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
    }
}
