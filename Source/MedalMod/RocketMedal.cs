using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace MedalMod
{
    public class RocketMedal : Apparel
    {
        public CompBiocodable BiocodeComp => field ??= this.GetComp<CompBiocodable>();
        private Pawn _cachedPawn;
        private Command_Action _ceremonyGizmo;
        private Command_Action _citationGizmo;

        public MedalStrings Strings => field ??= new MedalStrings(this);

        public string citation;
        /// <summary>-1 until awarded at a ceremony.</summary>
        public int ceremonyQuality = -1;
        public bool isLocked = true;
        public Pawn awardedBy;
        public int awardedTick = -1;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref citation, "citation");
            Scribe_Values.Look(ref isLocked, "isLocked", true);
            Scribe_Values.Look(ref ceremonyQuality, "ceremonyQuality", -1);
            Scribe_References.Look(ref awardedBy, "awardedBy", true);
        }

        private void OpenCitationDialog()
        {
            Find.WindowStack.Add(new Dialog_WriteCitation(this));
        }

        public override string LabelNoCount
        {
            get
            {
                if (BiocodeComp is not { Biocoded: true, CodedPawn: not null }) return base.LabelNoCount;
                if (field != null && _cachedPawn == BiocodeComp.CodedPawn) return field;

                _cachedPawn = BiocodeComp.CodedPawn;

                var cleanLabel = GenLabel.ThingLabel(this.def, this.Stuff, 1);
                if (AllComps != null)
                {
                    foreach (var comp in AllComps)
                    {
                        if (comp is CompBiocodable) continue;
                        cleanLabel = comp.TransformLabel(cleanLabel);
                    }
                }
                var owner = _cachedPawn.LabelShort;
                var length = (owner?.Length ?? 0) + (cleanLabel?.Length ?? 0) + 3;
                var sb = new SpanBuilder(length < CharBuffer._2048 ? stackalloc char[CharBuffer._2048] : new char[length + 1]);
                sb.Append(owner);
                sb.Append("'s ");
                sb.Append(cleanLabel);
                field = sb.ToString();
                return field;
            }
        } = null;

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (var gizmo in base.GetGizmos())
                yield return gizmo;

            _ceremonyGizmo ??= new Command_Action { icon = this.def.uiIcon, action = StartMedalRitual };
            _ceremonyGizmo.defaultLabel = "ROCKET_AwardCeremony".Translate();
            _ceremonyGizmo.defaultDesc = "ROCKET_CeremonyDesc".Translate();
            _ceremonyGizmo.Disabled = false;
            _ceremonyGizmo.disabledReason = null;

            if (!ModsConfig.IdeologyActive)
                _ceremonyGizmo.Disable("Ideology DLC must be active to award medals.");

            if (BiocodeComp.Biocoded)
                _ceremonyGizmo.Disable("ROCKET_DisabledAlreadyAwarded".Translate());

            if (!ColonyHasPresenter(out _))
                _ceremonyGizmo.Disable("ROCKET_DisabledRequiresPresenter".Translate());

            yield return _ceremonyGizmo;

            _citationGizmo ??= new Command_Action { icon = MedalTextures.CitationIcon, action = OpenCitationDialog };
            _citationGizmo.defaultLabel = citation.NullOrEmpty() ? "ROCKET_WriteCitation".Translate() : "ROCKET_EditCitation".Translate();
            _citationGizmo.defaultDesc = "ROCKET_CitationDesc".Translate();

            yield return _citationGizmo;
        }

        private bool ColonyHasPresenter(out Pawn result)
        {
            result = null;
            if (this.Map == null) return false;
            foreach (var p in this.Map.mapPawns.FreeColonistsSpawned)
            {
                var role = p.Ideo?.GetRole(p);
                if (role != null && (role.def == PreceptDefOf.IdeoRole_Leader || role.def == PreceptDefOf.IdeoRole_Moralist))
                {
                    result = p;
                    return true;
                }
            }
            return false;
        }

        public string MedalLabel => Strings.Label;

        private void StartMedalRitual()
        {
            if (!ColonyHasPresenter(out var presenter)) return;
            var pattern = DefDatabase<RitualPatternDef>.GetNamedSilentFail("ROCKET_AwardMedalPattern");
            var dummyPreceptDef = DefDatabase<PreceptDef>.GetNamedSilentFail("ROCKET_MedalCeremonyPrecept");

            if (pattern == null || dummyPreceptDef == null)
            {
                Log.Error("[MedalMod] Missing Ritual Defs! Check your XML names.");
                return;
            }

            var safeMap = this.Map ?? this.MapHeld;
            if (safeMap == null) return;

            var ritualTarget = new TargetInfo(this);

            var fakeRitual = (Precept_Ritual)PreceptMaker.MakePrecept(dummyPreceptDef);
            fakeRitual.ideo = presenter.Ideo;
            fakeRitual.sourcePattern = pattern;
            var ceremonyName = "ROCKET_AwardCeremony".Translate();
            fakeRitual.SetName(ceremonyName);

            fakeRitual.behavior = pattern.ritualBehavior.GetInstance();
            fakeRitual.behavior.def = pattern.ritualBehavior;
            fakeRitual.outcomeEffect = pattern.ritualOutcomeEffect.GetInstance();
            fakeRitual.outcomeEffect.def = pattern.ritualOutcomeEffect;
            fakeRitual.outcomeEffect.compDatas ??= new();

            Dialog_BeginRitual.ActionCallback startAction = delegate (RitualRoleAssignments assignments)
            {
                var lordJob = new LordJob_Ritual(
                    selectedTarget: ritualTarget,
                    ritual: fakeRitual,
                    obligation: null,
                    allStages: pattern.ritualBehavior.stages,
                    assignments: assignments,
                    organizer: null,
                    spotOverride: null
                );
                LordMaker.MakeNewLord(Faction.OfPlayer, lordJob, safeMap, assignments.Participants);
                return true;
            };

            var outcomeDef = pattern.ritualOutcomeEffect;

            Find.WindowStack.Add(new Dialog_BeginRitual(
                ritualLabel: ceremonyName,
                ritual: fakeRitual,
                target: ritualTarget,
                map: safeMap,
                action: startAction,
                organizer: null,
                obligation: null,
                filter: null,
                okButtonText: "ROCKET_BeginCeremony".Translate(),
                requiredPawns: null,
                forcedForRole: null,
                outcomeDef
            ));
        }

        public override string GetInspectString() => Strings.InspectString(base.GetInspectString());
    }
}
