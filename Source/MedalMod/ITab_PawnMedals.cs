using RimWorld;
using UnityEngine;
using Verse;

namespace MedalMod
{
    /// <summary>The medals a pawn wears. Alone it is the Medals tab, put on pawns by MedalStartup. Under the shared Service tab it is the Medals section: it reads only the selector and draws from (0,0) within its own size, so a host can show it by calling IsVisible and FillTab inside its own window.</summary>
    public class ITab_PawnMedals : ITab
    {
        private static readonly Color CitationColor = new(0.9f, 0.85f, 0.4f);
        private static readonly Color StatColor = new(0.5f, 0.8f, 0.5f);

        private Vector2 _scrollPosition;
        private int _scrolledPawnId = -1;
        private const float MEDAL_ROW_HEIGHT = 90f;
        private const float ICON_SIZE = 80f;
        private const float PADDING = 10f;
        private const float TAB_WIDTH = 400f;
        private const float TAB_HEIGHT = 480f;
        private const float LOCK_BTN_SIZE = 24f;
        private const float HEADING_HEIGHT = 30f;

        public ITab_PawnMedals()
        {
            labelKey = "ROCKET_MedalsTab";
            size = new(TAB_WIDTH, TAB_HEIGHT);
        }

        public override bool IsVisible => HasMedals(SelPawnForGear);

        private Pawn SelPawnForGear
        {
            get
            {
                return SelThing switch
                {
                    Pawn p => p,
                    Corpse corpse => corpse.InnerPawn,
                    _ => null
                };
            }
        }

        private bool HasAwardInfo(RocketMedal medal) => medal.HasPresenter || medal.awardedTick >= 0;

        private bool HasMedals(Pawn pawn)
        {
            if (pawn?.apparel == null) return false;
            foreach (var apparel in pawn.apparel.WornApparel)
            {
                if (apparel is RocketMedal)
                    return true;
            }
            return false;
        }

        protected override void FillTab()
        {
            var pawn = SelPawnForGear;
            if (pawn == null) return;

            var font = Text.Font;
            var anchor = Text.Anchor;
            var color = GUI.color;
            try
            {
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                DrawMedals(pawn);
            }
            finally
            {
                Text.Font = font;
                Text.Anchor = anchor;
                GUI.color = color;
            }
        }

        private void DrawMedals(Pawn pawn)
        {
            if (_scrolledPawnId != pawn.thingIDNumber)
            {
                _scrolledPawnId = pawn.thingIDNumber;
                _scrollPosition = Vector2.zero;
            }

            var outerRect = new Rect(0f, 0f, size.x, size.y).ContractedBy(PADDING);
            var listTop = outerRect.y;

            // under the shared Service tab the host's sub-tab already says Medals, so the list takes the heading's place
            if (ServiceTab.Mode is ServiceTabMode.Off)
            {
                var headerRect = new Rect(outerRect.x, outerRect.y, outerRect.width, HEADING_HEIGHT);
                Text.Font = GameFont.Medium;
                Widgets.Label(headerRect, "ROCKET_MedalsTab".Translate());
                listTop = headerRect.yMax + PADDING;
            }
            Text.Font = GameFont.Small;

            if (!HasMedals(pawn))
            {
                var emptyRect = new Rect(outerRect.x, listTop, outerRect.width, 40f);
                GUI.color = Color.gray;
                Widgets.Label(emptyRect, "ROCKET_NoMedals".Translate());
                GUI.color = Color.white;
                return;
            }

            var listRect = new Rect(outerRect.x, listTop, outerRect.width, outerRect.yMax - listTop);
            var scrollbarWidth = 16f;
            var viewWidth = listRect.width - scrollbarWidth;

            var totalHeight = 0f;
            foreach (var apparel in pawn.apparel.WornApparel)
                if (apparel is RocketMedal medal)
                    totalHeight += GetRowHeight(medal, viewWidth) + PADDING;
            var viewRect = new Rect(0f, 0f, viewWidth, totalHeight);

            Widgets.BeginScrollView(listRect, ref _scrollPosition, viewRect);
            try
            {
                var curY = 0f;
                foreach (var apparel in pawn.apparel.WornApparel)
                    if (apparel is RocketMedal medal)
                        DrawMedalRow(viewWidth, ref curY, medal);
            }
            finally
            {
                Widgets.EndScrollView();
            }
        }

        private float GetRowHeight(RocketMedal medal, float width)
        {
            var strings = medal.Strings;
            var textWidth = GetTextWidth(width);
            var height = 4f;

            Text.Font = GameFont.Small;
            height += Text.CalcHeight(strings.Label, textWidth) + 2f;

            Text.Font = GameFont.Tiny;
            if (!medal.citation.NullOrEmpty())
            {
                height += Text.CalcHeight(strings.QuotedCitation, textWidth) + 2f;
            }
            else
            {
                height += 20f + 2f;
            }

            var statText = MedalDefText.For(medal.def).StatSummary;
            if (!statText.NullOrEmpty())
            {
                height += Text.CalcHeight(statText, textWidth);
            }

            if (HasAwardInfo(medal))
            {
                height += Text.CalcHeight(strings.AwardInfo, textWidth) + 2f;
            }

            var ext = medal.def.GetModExtension<MedalExtension>();
            var honor = ext?.honorAwarded ?? 0;
            if (honor > 0)
                height += Text.CalcHeight("0", textWidth) + 2f;

            Text.Font = GameFont.Small;
            height += 8f;
            return Mathf.Max(MEDAL_ROW_HEIGHT, height);
        }

        private float GetTextWidth(float availableWidth)
        {
            return availableWidth - ICON_SIZE - (PADDING * 3) - LOCK_BTN_SIZE - PADDING;
        }

        private void DrawMedalRow(float width, ref float curY, RocketMedal medal)
        {
            var strings = medal.Strings;
            var defText = MedalDefText.For(medal.def);
            var rowHeight = GetRowHeight(medal, width);
            var rowRect = new Rect(0f, curY, width, rowHeight);

            if (Mouse.IsOver(rowRect))
                Widgets.DrawHighlight(rowRect);

            var lockRect = new Rect(
                rowRect.xMax - LOCK_BTN_SIZE - PADDING,
                rowRect.y + 4f,
                LOCK_BTN_SIZE,
                LOCK_BTN_SIZE
            );
            var lockIcon = medal.isLocked ? MedalTextures.LockedIcon : MedalTextures.UnlockedIcon;
            var lockTip = medal.isLocked
                ? "ROCKET_MedalLocked".Translate()
                : "ROCKET_MedalUnlocked".Translate();

            GUI.color = Color.gray;
            if (Widgets.ButtonImage(lockRect, lockIcon, GUI.color))
                medal.isLocked = !medal.isLocked;
            GUI.color = Color.white;
            TooltipHandler.TipRegion(lockRect, lockTip);

            var iconRect = new Rect(rowRect.x + PADDING, rowRect.y + (rowHeight - ICON_SIZE) / 2f, ICON_SIZE, ICON_SIZE);
            Widgets.ThingIcon(iconRect, medal);

            var textX = iconRect.xMax + PADDING;
            var textWidth = GetTextWidth(width);

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            var medalLabel = strings.Label;
            var nameHeight = Text.CalcHeight(medalLabel, textWidth);
            var nameRect = new Rect(textX, rowRect.y + 4f, textWidth, nameHeight);
            Widgets.Label(nameRect, medalLabel);

            Text.Font = GameFont.Tiny;
            float descBottom;
            if (!medal.citation.NullOrEmpty())
            {
                var citationText = strings.QuotedCitation;
                var citationHeight = Text.CalcHeight(citationText, textWidth);
                var citationRect = new Rect(textX, nameRect.yMax + 2f, textWidth, citationHeight);
                GUI.color = CitationColor;
                Widgets.Label(citationRect, citationText);
                GUI.color = Color.white;
                descBottom = citationRect.yMax;
            }
            else
            {
                var descRect = new Rect(textX, nameRect.yMax + 2f, textWidth, 20f);
                GUI.color = Color.gray;
                Widgets.Label(descRect, defText.TruncatedDescription(descRect.width));
                GUI.color = Color.white;
                descBottom = descRect.yMax;
            }

            var statsBottom = descBottom;
            var ext = medal.def.GetModExtension<MedalExtension>();
            var honor = ext?.honorAwarded ?? 0;
            if (ModsConfig.RoyaltyActive && honor > 0)
            {
                Text.Font = GameFont.Tiny;
                var iconSize = 14f;
                var crownRect = new Rect(textX, descBottom + 4f, iconSize, iconSize);
                var labelRect = new Rect(crownRect.xMax + 4f, descBottom + 2f, textWidth - iconSize - 4f, Text.CalcHeight(HonorText.Delta(honor), textWidth));
                GUI.color = Dialog_MedalAwarded.GoldColor;
                if (MedalTextures.HonorIcon != null)
                    GUI.DrawTexture(crownRect, MedalTextures.HonorIcon);
                Widgets.Label(labelRect, HonorText.Label(honor));
                GUI.color = Color.white;
                statsBottom = labelRect.yMax;
            }

            var statText = defText.StatSummary;
            if (!statText.NullOrEmpty())
            {
                Text.Font = GameFont.Tiny;
                var statHeight = Text.CalcHeight(statText, textWidth);
                var statsRect = new Rect(textX, statsBottom + 2f, textWidth, statHeight);
                GUI.color = StatColor;
                Widgets.Label(statsRect, statText);
                GUI.color = Color.white;
                statsBottom = statsRect.yMax;
            }

            if (HasAwardInfo(medal))
            {
                Text.Font = GameFont.Tiny;
                var awardText = strings.AwardInfo;
                var awardHeight = Text.CalcHeight(awardText, textWidth);
                var awardRect = new Rect(textX, statsBottom + 2f, textWidth, awardHeight);
                GUI.color = Color.gray;
                Widgets.Label(awardRect, awardText);
                GUI.color = Color.white;
            }

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;

            curY += rowHeight + PADDING;
        }
    }
}
