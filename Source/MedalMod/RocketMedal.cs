using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace MedalMod
{
    public class RocketMedal : Apparel
    {
        private static KeyedText _ideologyRequired = new("ROCKET_DisabledRequiresIdeology");

        public CompBiocodable BiocodeComp => field ??= this.GetComp<CompBiocodable>();
        private Pawn _cachedPawn;
        private LoadedLanguage _cachedLanguage;
        private Command_Action _ceremonyGizmo;
        private Command_Action _citationGizmo;

        public MedalStrings Strings => field ??= new MedalStrings(this);

        public string citation;
        /// <summary>-1 until awarded at a ceremony.</summary>
        public int ceremonyQuality = -1;
        public bool isLocked = true;
        public Pawn awardedBy;
        public int awardedTick = -1;
        /// <summary>Outlives the awarder, whom the game discards some time after death or departure.</summary>
        public string awardedByName;
        public bool awardedByDead;

        public bool HasPresenter => awardedBy != null || awardedByName != null;
        public string PresenterLabelShort => awardedBy != null ? awardedBy.LabelShort : awardedByName;

        public override void ExposeData()
        {
            if (Scribe.mode is LoadSaveMode.Saving && awardedBy != null) RecordAwarder();
            base.ExposeData();
            Scribe_Values.Look(ref citation, "citation");
            Scribe_Values.Look(ref isLocked, "isLocked", true);
            Scribe_Values.Look(ref ceremonyQuality, "ceremonyQuality", -1);
            Scribe_Values.Look(ref awardedTick, "awardedTick", -1);
            Scribe_Values.Look(ref awardedByName, "awardedByName");
            Scribe_Values.Look(ref awardedByDead, "awardedByDead");
            Scribe_References.Look(ref awardedBy, "awardedBy", true);
        }

        private void RecordAwarder()
        {
            awardedByName = awardedBy.Name?.ToStringFull ?? awardedBy.LabelShort;
            awardedByDead = awardedBy.Dead;
            // A reference to a discarded pawn can never load, and the game warns about it on every save.
            if (awardedBy.Discarded) awardedBy = null;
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
                var language = LanguageDatabase.activeLanguage;
                if (field != null && _cachedPawn == BiocodeComp.CodedPawn && ReferenceEquals(_cachedLanguage, language)) return field;

                _cachedPawn = BiocodeComp.CodedPawn;
                _cachedLanguage = language;

                var cleanLabel = GenLabel.ThingLabel(this.def, this.Stuff, 1);
                if (AllComps != null)
                {
                    foreach (var comp in AllComps)
                    {
                        if (comp is CompBiocodable) continue;
                        cleanLabel = comp.TransformLabel(cleanLabel);
                    }
                }
                field = "ROCKET_MedalOwnedLabel".Translate(_cachedPawn.LabelShort, cleanLabel).ToString();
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
                _ceremonyGizmo.Disable(_ideologyRequired.Get());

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
