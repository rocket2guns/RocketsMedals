using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MedalMod;

/// <summary>Memoised honor labels; the honor value is the whole input, so entries never go stale.</summary>
public static class HonorText
{
    private static readonly Dictionary<int, string> Labels = new();
    private static readonly Dictionary<int, string> Deltas = new();

    public static string Label(int honor)
    {
        if (Labels.TryGetValue(honor, out var text)) return text;
        var sb = new SpanBuilder(stackalloc char[CharBuffer._128]);
        sb.Append("honor +");
        sb.Append(honor);
        text = sb.ToString();
        Labels.Add(honor, text);
        return text;
    }

    public static string Delta(int honor)
    {
        if (Deltas.TryGetValue(honor, out var text)) return text;
        var sb = new SpanBuilder(stackalloc char[CharBuffer._128]);
        sb.Append('+');
        sb.Append(honor);
        text = sb.ToString();
        Deltas.Add(honor, text);
        return text;
    }
}

public struct TaggedLine
{
    public TaggedString Tagged;
    public string Plain;

    public void Set(TaggedString line)
    {
        Tagged = line;
        Plain = line;
    }
}

/// <summary>A translated line built from a pawn's coloured name; stale when the pawn, its Name object, short label or dead state changes.</summary>
public struct PawnLineCache
{
    private Pawn _pawn;
    private Name _name;
    private string _labelShort;
    private bool _dead;
    public TaggedLine Line;

    public bool Stale(Pawn pawn)
    {
        var name = pawn.Name;
        if (name == null) return true;
        var labelShort = pawn.LabelShort;
        var dead = pawn.Dead;
        if (_pawn == pawn && _name == name && _dead == dead && _labelShort == labelShort) return false;
        _pawn = pawn;
        _name = name;
        _dead = dead;
        _labelShort = labelShort;
        return true;
    }
}

public struct DateCache
{
    private int _tick;
    private PlanetTile _tile;
    private string _text;

    public string Get(int tick, PlanetTile tile)
    {
        if (_text != null && _tick == tick && _tile == tile) return _text;
        _tick = tick;
        _tile = tile;
        _text = GenDate.DateFullStringAt(GenDate.TickGameToAbs(tick), Find.WorldGrid.LongLatOf(tile));
        return _text;
    }
}

/// <summary>Strings derived purely from a medal def; each group is rebuilt when a snapshot of the def data it reads stops matching.</summary>
public sealed class MedalDefText
{
    private struct TraitKey
    {
        public TraitDef Trait;
        public int Degree;
        public float Chance;
    }

    private static readonly ConditionalWeakTable<ThingDef, MedalDefText> ByDef = new();

    private readonly ThingDef _def;

    private StatDef[] _stats = [];
    private float[] _statValues = [];
    private bool _statsBuilt;
    private int _statsVersion;
    private string _statSummary;
    private string[] _colonStatLines = [];
    private string[] _prefixedStatLines = [];

    private TraitKey[] _removeKeys = [];
    private TraitKey[] _addKeys = [];
    private bool _traitsBuilt;
    private int _traitsVersion;
    private TaggedString[] _traitRemoveLines = [];
    private TaggedString[] _traitAddLines = [];

    private string _tooltip;
    private int _tooltipStatsVersion;
    private int _tooltipTraitsVersion;
    private bool _tooltipDynamicTraits;

    private string _titleSource;
    private string _title;

    private string _truncatedSource;
    private float _truncatedWidth;
    private GameFont _truncatedFont;
    private string _truncated;

    private MedalDefText(ThingDef def) => _def = def;

    public static MedalDefText For(ThingDef def)
    {
        if (ByDef.TryGetValue(def, out var text)) return text;
        text = new MedalDefText(def);
        ByDef.Add(def, text);
        return text;
    }

    /// <summary>"+1 Stat, -2 Other", or null when the def has no stat offsets.</summary>
    public string StatSummary
    {
        get
        {
            RefreshStats();
            return _statSummary;
        }
    }

    /// <summary>One "Stat: +1" line per stat offset.</summary>
    public string[] ColonStatLines
    {
        get
        {
            RefreshStats();
            return _colonStatLines;
        }
    }

    /// <summary>One "+1 Stat" line per stat offset.</summary>
    public string[] PrefixedStatLines
    {
        get
        {
            RefreshStats();
            return _prefixedStatLines;
        }
    }

    public TaggedString[] TraitRemoveLines
    {
        get
        {
            RefreshTraits();
            return _traitRemoveLines;
        }
    }

    public TaggedString[] TraitAddLines
    {
        get
        {
            RefreshTraits();
            return _traitAddLines;
        }
    }

    public string Title
    {
        get
        {
            var labelCap = _def.LabelCap;
            if (_title != null && ReferenceEquals(_titleSource, labelCap.RawText)) return _title;
            _titleSource = labelCap.RawText;
            _title = CultureInfo.CurrentCulture.TextInfo.ToTitleCase(labelCap);
            return _title;
        }
    }

    /// <summary>Measures with the current font, so the font is part of the key alongside the description and width.</summary>
    public string TruncatedDescription(float width)
    {
        var description = _def.description ?? "";
        var font = Text.Font;
        if (_truncated != null && ReferenceEquals(_truncatedSource, description) && _truncatedWidth == width && _truncatedFont == font)
            return _truncated;
        _truncatedSource = description;
        _truncatedWidth = width;
        _truncatedFont = font;
        _truncated = description.Truncate(width);
        return _truncated;
    }

    public string PreviewTooltip(bool dynamicTraits)
    {
        RefreshStats();
        RefreshTraits();
        if (_tooltip != null
            && _tooltipStatsVersion == _statsVersion
            && _tooltipTraitsVersion == _traitsVersion
            && _tooltipDynamicTraits == dynamicTraits)
            return _tooltip;

        _tooltipStatsVersion = _statsVersion;
        _tooltipTraitsVersion = _traitsVersion;
        _tooltipDynamicTraits = dynamicTraits;

        var sb = new SpanBuilder(stackalloc char[CharBuffer._2048]);
        for (var i = 0; i < _colonStatLines.Length; i++)
        {
            sb.Append(_colonStatLines[i]);
            sb.Append(Environment.NewLine);
        }

        var ext = dynamicTraits ? _def.GetModExtension<MedalExtension>() : null;
        if (ext != null)
        {
            AppendTraitLines(ref sb, "May remove ", ext.removesTraits);
            AppendTraitLines(ref sb, "May grant ", ext.addsTraits);
        }

        _tooltip = sb.ToString().TrimEnd();
        return _tooltip;
    }

    private static void AppendTraitLines(ref SpanBuilder sb, string prefix, List<MedalDynamicTrait> entries)
    {
        if (entries == null) return;
        for (var i = 0; i < entries.Count; i++)
        {
            sb.Append(prefix);
            sb.Append(entries[i].Label.CapitalizeFirst());
            sb.Append(" (");
            sb.Append(entries[i].chance.ToStringPercent());
            sb.Append(')');
            sb.Append(Environment.NewLine);
        }
    }

    private void RefreshStats()
    {
        var offsets = _def.equippedStatOffsets;
        var count = offsets?.Count ?? 0;
        if (_statsBuilt && StatsMatch(offsets, count)) return;

        _statsBuilt = true;
        _statsVersion++;
        _stats = new StatDef[count];
        _statValues = new float[count];
        _colonStatLines = new string[count];
        _prefixedStatLines = new string[count];

        var summary = new SpanBuilder(stackalloc char[CharBuffer._2048]);
        var line = new SpanBuilder(stackalloc char[CharBuffer._512]);
        for (var i = 0; i < count; i++)
        {
            var stat = offsets[i].stat;
            var value = offsets[i].value;
            _stats[i] = stat;
            _statValues[i] = value;

            var valueText = stat.ValueToString(value);
            var labelCap = stat.LabelCap;

            if (i > 0) summary.Append(", ");
            if (value >= 0) summary.Append('+');
            summary.Append(valueText);
            summary.Append(' ');
            summary.Append((string)labelCap);

            line.Clear();
            line.Append(labelCap.RawText);
            line.Append(": ");
            if (value > 0) line.Append('+');
            line.Append(valueText);
            _colonStatLines[i] = line.ToString();

            line.Clear();
            if (value >= 0) line.Append('+');
            line.Append(valueText);
            line.Append(' ');
            line.Append(labelCap.RawText);
            _prefixedStatLines[i] = line.ToString();
        }
        _statSummary = count == 0 ? null : summary.ToString();
    }

    private bool StatsMatch(List<StatModifier> offsets, int count)
    {
        if (count != _stats.Length) return false;
        for (var i = 0; i < count; i++)
            if (offsets[i].stat != _stats[i] || !offsets[i].value.Equals(_statValues[i]))
                return false;
        return true;
    }

    private void RefreshTraits()
    {
        var ext = _def.GetModExtension<MedalExtension>();
        var removes = ext?.removesTraits;
        var adds = ext?.addsTraits;
        if (_traitsBuilt && TraitsMatch(removes, _removeKeys) && TraitsMatch(adds, _addKeys)) return;

        _traitsBuilt = true;
        _traitsVersion++;
        _removeKeys = Snapshot(removes);
        _addKeys = Snapshot(adds);
        _traitRemoveLines = Translate("ROCKET_AwardingMayRemove", removes);
        _traitAddLines = Translate("ROCKET_AwardingMayGrant", adds);
    }

    private static bool TraitsMatch(List<MedalDynamicTrait> entries, TraitKey[] keys)
    {
        var count = entries?.Count ?? 0;
        if (count != keys.Length) return false;
        for (var i = 0; i < count; i++)
        {
            var entry = entries[i];
            if (entry.trait != keys[i].Trait || entry.degree != keys[i].Degree || !entry.chance.Equals(keys[i].Chance))
                return false;
        }
        return true;
    }

    private static TraitKey[] Snapshot(List<MedalDynamicTrait> entries)
    {
        var count = entries?.Count ?? 0;
        var keys = new TraitKey[count];
        for (var i = 0; i < count; i++)
            keys[i] = new TraitKey { Trait = entries[i].trait, Degree = entries[i].degree, Chance = entries[i].chance };
        return keys;
    }

    private static TaggedString[] Translate(string key, List<MedalDynamicTrait> entries)
    {
        var count = entries?.Count ?? 0;
        var lines = new TaggedString[count];
        for (var i = 0; i < count; i++)
            lines[i] = key.Translate(entries[i].Label.CapitalizeFirst(), entries[i].chance.ToStringPercent());
        return lines;
    }
}

/// <summary>Per-medal strings for the per-frame UI paths; every getter compares its inputs and rebuilds only when one changed.</summary>
public sealed class MedalStrings
{
    private readonly RocketMedal _medal;

    private string _labelSource;
    private string _label;

    private string _citationSource;
    private string _quotedCitation;

    private string _awardInfo;
    private string _awardInfoPresenter;
    private int _awardInfoTick;
    private PlanetTile _awardInfoTile;
    private DateCache _awardInfoDate;

    private string _inspect;
    private string _inspectBase;
    private string _inspectCoded;
    private string _inspectPresenter;
    private int _inspectTick;
    private PlanetTile _inspectTile;
    private int _inspectQuality;
    private string _inspectCitation;
    private DateCache _inspectDate;

    private PawnLineCache _awardedTo;
    private PawnLineCache _presentedBy;

    private string _dateLine;
    private int _dateLineTick;
    private PlanetTile _dateLineTile;
    private int _dateLineQuality;

    private TaggedLine _wornFor;
    private int _wornForDays = int.MinValue;

    public MedalStrings(RocketMedal medal) => _medal = medal;

    public string Label
    {
        get
        {
            var cleanLabel = GenLabel.ThingLabel(_medal.def, _medal.Stuff, 1);
            if (_label != null && ReferenceEquals(_labelSource, cleanLabel)) return _label;
            _labelSource = cleanLabel;
            _label = CultureInfo.CurrentCulture.TextInfo.ToTitleCase(cleanLabel);
            return _label;
        }
    }

    public string QuotedCitation
    {
        get
        {
            var citation = _medal.citation;
            if (_quotedCitation != null && ReferenceEquals(_citationSource, citation)) return _quotedCitation;
            _citationSource = citation;
            var length = (citation?.Length ?? 0) + 2;
            var sb = new SpanBuilder(length < CharBuffer._2048 ? stackalloc char[CharBuffer._2048] : new char[length + 1]);
            sb.Append('"');
            sb.Append(citation);
            sb.Append('"');
            _quotedCitation = sb.ToString();
            return _quotedCitation;
        }
    }

    public string AwardInfo
    {
        get
        {
            var presenter = _medal.awardedBy?.LabelShort;
            var tick = _medal.awardedTick;
            PlanetTile tile = default;
            if (tick >= 0) tile = Find.CurrentMap.Tile;
            if (_awardInfo != null && _awardInfoPresenter == presenter && _awardInfoTick == tick && _awardInfoTile == tile)
                return _awardInfo;

            _awardInfoPresenter = presenter;
            _awardInfoTick = tick;
            _awardInfoTile = tile;

            var date = tick >= 0 ? _awardInfoDate.Get(tick, tile) : null;
            var length = (presenter?.Length ?? 0) + (date?.Length ?? 0) + 32;
            var sb = new SpanBuilder(length < CharBuffer._2048 ? stackalloc char[CharBuffer._2048] : new char[length + 1]);
            if (presenter != null)
            {
                sb.Append("Presented by ");
                sb.Append(presenter);
            }
            if (date != null)
            {
                if (!sb.IsEmpty) sb.Append(" on ");
                sb.Append(date);
            }
            _awardInfo = sb.ToString();
            return _awardInfo;
        }
    }

    public string InspectString(string baseText)
    {
        var coded = _medal.BiocodeComp is { Biocoded: true, CodedPawn: not null } comp ? comp.CodedPawn.LabelShort : null;
        var presenter = _medal.awardedBy?.LabelShort;
        var tick = _medal.awardedTick;
        PlanetTile tile = default;
        if (tick >= 0) tile = _medal.Wearer?.Map?.Tile ?? Find.CurrentMap?.Tile ?? 0;
        var quality = _medal.ceremonyQuality;
        var citation = _medal.citation;

        if (_inspect != null
            && _inspectBase == baseText
            && _inspectCoded == coded
            && _inspectPresenter == presenter
            && _inspectTick == tick
            && _inspectTile == tile
            && _inspectQuality == quality
            && ReferenceEquals(_inspectCitation, citation))
            return _inspect;

        _inspectBase = baseText;
        _inspectCoded = coded;
        _inspectPresenter = presenter;
        _inspectTick = tick;
        _inspectTile = tile;
        _inspectQuality = quality;
        _inspectCitation = citation;

        var date = tick >= 0 ? _inspectDate.Get(tick, tile) : null;
        var length = (baseText?.Length ?? 0) + (coded?.Length ?? 0) + (presenter?.Length ?? 0) + (date?.Length ?? 0) + (citation?.Length ?? 0) + 128;
        var sb = new SpanBuilder(length < CharBuffer._2048 ? stackalloc char[CharBuffer._2048] : new char[length + 1]);
        sb.Append(baseText);

        if (coded != null)
        {
            if (!sb.IsEmpty) sb.Append(Environment.NewLine);
            sb.Append("Awarded to: ");
            sb.Append(coded);
        }

        if (presenter != null)
        {
            if (!sb.IsEmpty) sb.Append(Environment.NewLine);
            sb.Append("Presented by: ");
            sb.Append(presenter);
        }

        if (date != null)
        {
            if (!sb.IsEmpty) sb.Append(Environment.NewLine);
            sb.Append("Awarded: ");
            sb.Append(date);
        }

        if (quality >= 0)
        {
            if (!sb.IsEmpty) sb.Append(Environment.NewLine);
            sb.Append("Ceremony: ");
            sb.Append(CeremonyQuality.GetQualityLabel(quality).CapitalizeFirst());
        }

        if (!citation.NullOrEmpty())
        {
            if (!sb.IsEmpty) sb.Append(Environment.NewLine);
            sb.Append('"');
            sb.Append(citation);
            sb.Append('"');
        }

        _inspect = sb.ToString();
        return _inspect;
    }

    public ref readonly TaggedLine AwardedToLine(Pawn pawn)
    {
        if (_awardedTo.Stale(pawn))
            _awardedTo.Line.Set("ROCKET_MedalAwardedTo".Translate(pawn.NameFullColored));
        return ref _awardedTo.Line;
    }

    public ref readonly TaggedLine PresentedByLine(Pawn pawn)
    {
        if (_presentedBy.Stale(pawn))
        {
            var presenterName = pawn.Dead
                ? "ROCKET_PawnDeceased".Translate(pawn.NameFullColored).ToString()
                : pawn.NameFullColored.ToString();
            _presentedBy.Line.Set("ROCKET_MedalPresentedBy".Translate(presenterName));
        }
        return ref _presentedBy.Line;
    }

    public string DateLine
    {
        get
        {
            var tick = _medal.awardedTick;
            var quality = _medal.ceremonyQuality;
            PlanetTile tile = _medal.Wearer?.Map?.Tile ?? _medal.MapHeld?.Tile ?? Find.CurrentMap?.Tile ?? 0;
            if (_dateLine != null && _dateLineTick == tick && _dateLineTile == tile && _dateLineQuality == quality)
                return _dateLine;

            _dateLineTick = tick;
            _dateLineTile = tile;
            _dateLineQuality = quality;

            var date = GenDate.DateFullStringAt(GenDate.TickGameToAbs(tick), Find.WorldGrid.LongLatOf(tile));
            if (quality < 0)
            {
                _dateLine = date;
                return _dateLine;
            }

            var suffix = "ROCKET_AwardedAtQualityCeremony".Translate(CeremonyQuality.GetQualityLabel(quality).CapitalizeFirst()).RawText;
            var length = date.Length + (suffix?.Length ?? 0);
            var sb = new SpanBuilder(length < CharBuffer._2048 ? stackalloc char[CharBuffer._2048] : new char[length + 1]);
            sb.Append(date);
            sb.Append(suffix);
            _dateLine = sb.ToString().StripTags();
            return _dateLine;
        }
    }

    public ref readonly TaggedLine WornForLine(int days)
    {
        if (_wornFor.Plain == null || _wornForDays != days)
        {
            _wornForDays = days;
            _wornFor.Set("ROCKET_MedalWornFor".Translate(days.ToString()));
        }
        return ref _wornFor;
    }
}
