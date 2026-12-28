using UnityEngine;
using Verse;

namespace MedalMod;

public class Dialog_WriteCitation : Window
{
    private static readonly Color SeparatorColor = new(1f, 1f, 1f, 0.15f);
    private static readonly Color StatColor = new(0.5f, 0.8f, 0.5f);

    private readonly RocketMedal medal;
    private string draft;
    private string _labelSource;
    private string _labelCap;
    private int _countLength = -1;
    private string _countText;
    private const int MAX_LENGTH = 300;
    private const float MEDAL_COLUMN_WIDTH = 160f;
    private const float ICON_SIZE = 160f;
    private const float BUTTON_HEIGHT = 35f;
    private const float BUTTON_AREA_HEIGHT = BUTTON_HEIGHT + 10f;

    public Dialog_WriteCitation(RocketMedal medal)
    {
        this.medal = medal;
        this.draft = medal.citation ?? "";

        forcePause = true;
        doCloseX = true;
        absorbInputAroundWindow = true;
        closeOnClickedOutside = false;
    }

    public override Vector2 InitialSize => new(600f, 400f);

    public override void DoWindowContents(Rect inRect)
    {
        var medalCol = new Rect(inRect.x, inRect.y, MEDAL_COLUMN_WIDTH, inRect.height - 45f);
        DrawMedalColumn(medalCol);

        var separatorX = medalCol.xMax + 10f;
        GUI.color = SeparatorColor;
        Widgets.DrawLineVertical(separatorX, inRect.y, inRect.height - 45f);
        GUI.color = Color.white;

        var writeCol = new Rect(separatorX + 10f, inRect.y, inRect.width - MEDAL_COLUMN_WIDTH - 30f, inRect.height);
        DrawWritingColumn(writeCol);
    }

    /// <summary>LabelCap is a pure function of Label and the def, so Label's value is the cache key.</summary>
    private string MedalLabelCap
    {
        get
        {
            var label = medal.Label;
            if (_labelCap != null && _labelSource == label) return _labelCap;
            _labelSource = label;
            _labelCap = medal.LabelCap;
            return _labelCap;
        }
    }

    private string CountText
    {
        get
        {
            if (_countLength == draft.Length) return _countText;
            _countLength = draft.Length;
            var sb = new SpanBuilder(stackalloc char[CharBuffer._128]);
            sb.Append(draft.Length);
            sb.Append(" / ");
            sb.Append(MAX_LENGTH);
            _countText = sb.ToString();
            return _countText;
        }
    }

    private void DrawMedalColumn(Rect rect)
    {
        var iconX = rect.x + (rect.width - ICON_SIZE) / 2f;
        var iconRect = new Rect(iconX, rect.y + 10f, ICON_SIZE, ICON_SIZE);
        Widgets.ThingIcon(iconRect, medal);

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperCenter;
        var labelCap = MedalLabelCap;
        var nameHeight = Text.CalcHeight(labelCap, rect.width);
        var nameRect = new Rect(rect.x, iconRect.yMax + 10f, rect.width, nameHeight);
        Widgets.Label(nameRect, labelCap);

        Text.Font = GameFont.Tiny;
        var desc = medal.def.description ?? "";
        var descHeight = Text.CalcHeight(desc, rect.width - 10f);
        var descRect = new Rect(rect.x + 5f, nameRect.yMax + 6f, rect.width - 10f, descHeight);
        GUI.color = Color.gray;
        Widgets.Label(descRect, desc);
        GUI.color = Color.white;
        var statsY = descRect.yMax + 10f;

        var ext = medal.def.GetModExtension<MedalExtension>();
        var honor = ext?.honorAwarded ?? 0;
        if (ModsConfig.RoyaltyActive && honor > 0)
        {
            GUI.color = Dialog_MedalAwarded.GoldColor;
            var iconSize = 14f;
            var gap = 4f;
            var lineRect = new Rect(rect.x + 5f, statsY, rect.width - 10f, 18f);
            var labelText = HonorText.Label(honor);
            var textWidth = Text.CalcSize(labelText).x;
            var totalWidth = iconSize + gap + textWidth;
            var startX = lineRect.x + (lineRect.width - totalWidth) / 2f;
            var centerY = lineRect.y + (lineRect.height - iconSize) / 2f;
            if (MedalTextures.HonorIcon != null)
                GUI.DrawTexture(new Rect(startX, centerY, iconSize, iconSize), MedalTextures.HonorIcon);
            Widgets.Label(new Rect(startX + iconSize + gap, lineRect.y, textWidth, lineRect.height), labelText);
            statsY += 18f + 6f;
            GUI.color = Color.white;
        }

        var statLines = MedalDefText.For(medal.def).PrefixedStatLines;
        if (statLines.Length > 0)
        {
            GUI.color = StatColor;
            for (var i = 0; i < statLines.Length; i++)
            {
                var lineRect = new Rect(rect.x + 5f, statsY, rect.width - 10f, 18f);
                Widgets.Label(lineRect, statLines[i]);
                statsY += 18f;
            }
            GUI.color = Color.white;
        }

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
    }

    private void DrawWritingColumn(Rect rect)
    {
        Text.Font = GameFont.Medium;
        var headerRect = new Rect(rect.x, rect.y + 10f, rect.width, 30f);
        Widgets.Label(headerRect, "ROCKET_WriteCitation".Translate());
        Text.Font = GameFont.Small;

        var instrRect = new Rect(rect.x, headerRect.yMax + 4f, rect.width, 36f);
        GUI.color = Color.gray;
        Text.Font = GameFont.Tiny;
        Widgets.Label(instrRect, "ROCKET_WriteCitationDesc".Translate());
        GUI.color = Color.white;

        Text.Font = GameFont.Small;
        var btnY = rect.yMax - BUTTON_AREA_HEIGHT;
        var textRect = new Rect(rect.x, instrRect.yMax + 8f, rect.width, btnY - instrRect.yMax - 8f - 28f);
        draft = Widgets.TextArea(textRect, draft);
        if (draft.Length > MAX_LENGTH)
            draft = draft.Substring(0, MAX_LENGTH);

        var countColor = draft.Length > MAX_LENGTH - 30 ? Color.yellow : Color.gray;
        GUI.color = countColor;
        Text.Font = GameFont.Tiny;
        var countRect = new Rect(rect.x, textRect.yMax + 4f, rect.width, 20f);
        Text.Anchor = TextAnchor.UpperRight;
        Widgets.Label(countRect, CountText);
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;

        Text.Font = GameFont.Small;
        var btnWidth = (rect.width - 10f) / 2f;

        if (Widgets.ButtonText(new Rect(rect.x, btnY, btnWidth, BUTTON_HEIGHT), "ROCKET_ConfirmButton".Translate()))
        {
            medal.citation = draft.NullOrEmpty() ? null : draft.Trim();
            Close();
        }

        if (Widgets.ButtonText(new Rect(rect.x + btnWidth + 10f, btnY, btnWidth, BUTTON_HEIGHT), "ROCKET_ClearButton".Translate()))
        {
            draft = "";
        }
    }
}
