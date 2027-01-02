using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using UnityEngine;
using Verse.AI;
using Verse.AI.Group;
using Verse.Grammar;

namespace MedalMod
{
    /// <summary>Startup reloads these, because a language change destroys every loaded mod texture.</summary>
    [StaticConstructorOnStartup]
    public static class MedalTextures
    {
        public static Texture2D CitationIcon { get; private set; }
        public static Texture2D LockedIcon { get; private set; }
        public static Texture2D UnlockedIcon { get; private set; }
        public static Texture2D HonorIcon { get; private set; }

        internal static void Load()
        {
            CitationIcon = ContentFinder<Texture2D>.Get("UI/ButtonCitation");
            LockedIcon = ContentFinder<Texture2D>.Get("UI/Locked");
            UnlockedIcon = ContentFinder<Texture2D>.Get("UI/Unlocked");
            HonorIcon = ContentFinder<Texture2D>.Get("UI/Icons/RoyalFavor");
        }
    }

    public class MainButtonWorker_MedalCatalog : MainButtonWorker
    {
        public override bool Visible => MedalMod.Settings.ShowMedalCatalog;

        public override void Activate()
        {
            Find.WindowStack.Add(new Dialog_MedalCatalog());
        }
    }

    public class MedalDynamicTrait
    {
        public TraitDef trait;
        public int degree = 0;
        public float chance = 1.0f;

        /// <summary>Label of the specific degree, falling back to the defName when the degree is missing.</summary>
        public string Label
        {
            get
            {
                var data = trait?.DataAtDegree(degree);
                return data?.label ?? trait?.defName ?? "ROCKET_UnknownTrait".Translate();
            }
        }
    }

    public class MedalExtension : DefModExtension
    {
        public int honorAwarded = 0;
        public List<MedalDynamicTrait> addsTraits;
        public List<MedalDynamicTrait> removesTraits;
    }

    public class MedalMod : Mod
    {
        public const string HARMONY_ID = "com.rocket.medalmod";

        public static MedalModSettings Settings;

        /// <summary>Runs on the loading thread before defs exist, so it only hooks startup and reads settings; patching anything else here can load textures off the main thread.</summary>
        public MedalMod(ModContentPack content) : base(content)
        {
            MedalStartup.Hook();
            Settings = GetSettings<MedalModSettings>();
        }

        public override string SettingsCategory() => settingsCategory.Get();

        private enum SettingsTab { General, Display }
        private static SettingsTab currentTab = SettingsTab.General;
        private static readonly List<TabRecord> tabBuf = new();
        private static TabRecord generalTab;
        private static TabRecord displayTab;

        private static float wornSizeScale;
        private static string wornSizeLabel;
        private static LoadedLanguage wornSizeLanguage;
        private static int displayedMedalsCount;
        private static string displayedMedalsLabel;
        private static LoadedLanguage displayedMedalsLanguage;

        private static KeyedText settingsCategory = new("ROCKET_SettingsCategory");
        private static KeyedText generalTabLabel = new("ROCKET_SettingsTabGeneral");
        private static KeyedText displayTabLabel = new("ROCKET_SettingsTabDisplay");
        private static KeyedText requireCeremonyLabel = new("ROCKET_SettingRequireCeremony");
        private static KeyedText requireCeremonyDesc = new("ROCKET_SettingRequireCeremonyDesc");
        private static KeyedText lockMedalsLabel = new("ROCKET_SettingLockMedals");
        private static KeyedText lockMedalsDesc = new("ROCKET_SettingLockMedalsDesc");
        private static KeyedText promptForCitationLabel = new("ROCKET_SettingPromptForCitation");
        private static KeyedText promptForCitationDesc = new("ROCKET_SettingPromptForCitationDesc");
        private static KeyedText dynamicTraitsLabel = new("ROCKET_SettingDynamicTraits");
        private static KeyedText dynamicTraitsDesc = new("ROCKET_SettingDynamicTraitsDesc");
        private static KeyedText showCatalogLabel = new("ROCKET_SettingShowCatalog");
        private static KeyedText showCatalogDesc = new("ROCKET_SettingShowCatalogDesc");
        private static KeyedText drawMedalsLabel = new("ROCKET_SettingDrawMedals");
        private static KeyedText drawMedalsDesc = new("ROCKET_SettingDrawMedalsDesc");
        private static KeyedText wornMedalsHeader = new("ROCKET_SettingsWornMedalsHeader");

        public override void DoSettingsWindowContents(Rect inRect)
        {
            const float tabBarHeight = 32f;
            var contentRect = new Rect(inRect.x, inRect.y + tabBarHeight, inRect.width, inRect.height - tabBarHeight);

            // TabRecord loads textures in its static constructor, so the records cannot be built before the first draw.
            if (generalTab == null)
            {
                generalTab = new TabRecord(generalTabLabel.Get(), () => currentTab = SettingsTab.General, false);
                displayTab = new TabRecord(displayTabLabel.Get(), () => currentTab = SettingsTab.Display, false);
                tabBuf.Add(generalTab);
                tabBuf.Add(displayTab);
            }
            generalTab.label = generalTabLabel.Get();
            displayTab.label = displayTabLabel.Get();
            generalTab.selected = currentTab is SettingsTab.General;
            displayTab.selected = currentTab is SettingsTab.Display;

            Widgets.DrawMenuSection(contentRect);
            TabDrawer.DrawTabs(contentRect, tabBuf);

            var inner = contentRect.ContractedBy(12f);
            switch (currentTab)
            {
                case SettingsTab.General: DrawGeneralTab(inner); break;
                case SettingsTab.Display: DrawDisplayTab(inner); break;
            }
        }

        private static void DrawGeneralTab(Rect rect)
        {
            var listing = new Listing_Standard();
            listing.Begin(rect);
            Text.Font = GameFont.Small;

            listing.CheckboxLabeled(
                requireCeremonyLabel.Get(),
                ref Settings.MedalsRequireCeremony,
                requireCeremonyDesc.Get()
            );
            listing.CheckboxLabeled(
                lockMedalsLabel.Get(),
                ref Settings.LockMedalsUponAward,
                lockMedalsDesc.Get()
            );
            listing.CheckboxLabeled(
                promptForCitationLabel.Get(),
                ref Settings.PromptForCitationDuringRitual,
                promptForCitationDesc.Get()
            );
            listing.CheckboxLabeled(
                dynamicTraitsLabel.Get(),
                ref Settings.MedalDynamicTraits,
                dynamicTraitsDesc.Get()
            );

            listing.End();
        }

        private static void DrawDisplayTab(Rect rect)
        {
            var listing = new Listing_Standard();
            listing.Begin(rect);
            Text.Font = GameFont.Small;

            listing.CheckboxLabeled(
                showCatalogLabel.Get(),
                ref Settings.ShowMedalCatalog,
                showCatalogDesc.Get()
            );
            listing.CheckboxLabeled(
                drawMedalsLabel.Get(),
                ref Settings.DrawMedalsOnPawns,
                drawMedalsDesc.Get()
            );

            listing.Gap(10f);
            listing.GapLine();
            SubHeader(listing, wornMedalsHeader.Get());

            listing.Label(WornSizeLabel());
            Settings.MedalScale = listing.Slider(Settings.MedalScale, 0.1f, 2.0f);
            listing.Label(DisplayedMedalsLabel());
            listing.IntAdjuster(ref Settings.MaxDisplayedMedals, 1);

            listing.End();
        }

        private static string WornSizeLabel()
        {
            var language = LanguageDatabase.activeLanguage;
            if (wornSizeLabel != null && wornSizeScale.Equals(Settings.MedalScale) && ReferenceEquals(wornSizeLanguage, language)) return wornSizeLabel;
            wornSizeScale = Settings.MedalScale;
            wornSizeLanguage = language;
            wornSizeLabel = "ROCKET_SettingWornSize".Translate(wornSizeScale.ToStringPercent());
            return wornSizeLabel;
        }

        private static string DisplayedMedalsLabel()
        {
            var language = LanguageDatabase.activeLanguage;
            if (displayedMedalsLabel != null && displayedMedalsCount == Settings.MaxDisplayedMedals && ReferenceEquals(displayedMedalsLanguage, language)) return displayedMedalsLabel;
            displayedMedalsCount = Settings.MaxDisplayedMedals;
            displayedMedalsLanguage = language;
            displayedMedalsLabel = "ROCKET_SettingDisplayedMedals".Translate(displayedMedalsCount);
            return displayedMedalsLabel;
        }

        private static void SubHeader(Listing_Standard listing, string text)
        {
            Text.Font = GameFont.Medium;
            listing.Label(text);
            Text.Font = GameFont.Small;
            listing.Gap(4f);
        }

        public static bool CheckRitualStatus(Pawn pawn)
        {
            if (pawn.GetLord()?.LordJob is not LordJob_Ritual ritual) return false;
            var role = ritual.RoleFor(pawn);
            return role != null;
        }
    }

    public class MedalModSettings : ModSettings
    {
        public bool MedalsRequireCeremony = true;
        public bool LockMedalsUponAward = true;
        public bool DrawMedalsOnPawns = true;
        public bool MedalDynamicTraits = true;
        public bool PromptForCitationDuringRitual = true;
        public float MedalScale = 0.8f;
        public int MaxDisplayedMedals = 9;
        public bool ShowMedalCatalog = true;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref MedalsRequireCeremony, "MedalsRequireCeremony", true);
            Scribe_Values.Look(ref LockMedalsUponAward, "LockMedalsUponAward", true);
            Scribe_Values.Look(ref DrawMedalsOnPawns, "DrawMedalsOnPawns", true);
            Scribe_Values.Look(ref MaxDisplayedMedals, "MaxDisplayedMedals", 9);
            Scribe_Values.Look(ref PromptForCitationDuringRitual, "PromptForCitationDuringRitual", true);
            Scribe_Values.Look(ref MedalDynamicTraits, "MedalDynamicTraits", true);
            Scribe_Values.Look(ref MedalScale, "MedalScale", 0.8f);
            Scribe_Values.Look(ref ShowMedalCatalog, "ShowMedalCatalog", true);
        }
    }

    public static class CeremonyQuality
    {
        private const float AttendanceWeight = 0.4f;
        private const float RoomWeight = 0.4f;
        private const float CitationWeight = 0.2f;

        /// <summary>Quality score from 0 to 1 weighted across attendance, room impressiveness and citation.</summary>
        public static float GetQualityScore(int attendees, int totalColonists, float roomImpressiveness, bool hasCitation)
        {
            var attendanceRatio = totalColonists > 0
                ? Mathf.Clamp01((float)attendees / totalColonists)
                : 0f;

            // 170 is vanilla's top impressiveness tier ("unbelievably impressive").
            var roomScore = Mathf.Clamp01(roomImpressiveness / 170f);
            var citationScore = hasCitation ? 1f : 0f;

            return (attendanceRatio * AttendanceWeight)
                 + (roomScore * RoomWeight)
                 + (citationScore * CitationWeight);
        }

        /// <summary>Stage index 0-3 (poor, decent, grand, legendary), matching GetQualityLabel.</summary>
        public static int GetStageIndex(float qualityScore)
        {
            if (qualityScore >= 0.8f) return 3;
            if (qualityScore >= 0.5f) return 2;
            if (qualityScore >= 0.25f) return 1;
            return 0;
        }

        public static int GetStageIndex(int attendees, int totalColonists) =>
            GetStageIndex(GetQualityScore(attendees, totalColonists, 0f, false));

        public static string GetQualityLabel(int stageIndex) =>
            stageIndex switch
            {
                3 => "ROCKET_CeremonyQualityLegendary".Translate(),
                2 => "ROCKET_CeremonyQualityGrand".Translate(),
                1 => "ROCKET_CeremonyQualityDecent".Translate(),
                _ => "ROCKET_CeremonyQualityPoor".Translate()
            };

        /// <summary>Room impressiveness at the target, 0 when outdoors.</summary>
        public static float GetRoomImpressiveness(TargetInfo target)
        {
            if (!target.HasThing && !target.Cell.IsValid) return 0f;
            var map = target.Map;
            if (map == null) return 0f;
            var cell = target.Cell;
            var room = cell.GetRoom(map);
            if (room == null || room.PsychologicallyOutdoors) return 0f;
            return room.GetStat(RoomStatDefOf.Impressiveness);
        }
    }

    /// <summary>Concatenates message parts on the stack, falling back to a heap buffer when the text would not fit.</summary>
    public static class MedalMessages
    {
        public static string Join(string first, string second, string third, string fourth = null)
        {
            var length = (first?.Length ?? 0) + (second?.Length ?? 0) + (third?.Length ?? 0) + (fourth?.Length ?? 0);
            var sb = new SpanBuilder(length < CharBuffer._2048 ? stackalloc char[CharBuffer._2048] : new char[length + 1]);
            sb.Append(first);
            sb.Append(second);
            sb.Append(third);
            sb.Append(fourth);
            return sb.ToString();
        }
    }

    public class RitualStageAction_StartBestowal : RitualStageAction
    {
        public override void Apply(LordJob_Ritual ritual)
        {
            var leader = ritual.PawnWithRole("leader");
            var awardee = ritual.PawnWithRole("awardee");
            if (leader != null && awardee != null)
            {
                if (MedalMod.Settings.PromptForCitationDuringRitual)
                    if (ritual.selectedTarget.Thing is RocketMedal medal && medal.citation.NullOrEmpty())
                        Find.WindowStack.Add(new Dialog_WriteCitation(medal));

                Messages.Message(
                    "ROCKET_MessageBestowalBegun".Translate(leader.NameShortColored, awardee.NameShortColored).Resolve(),
                    leader,
                    MessageTypeDefOf.PositiveEvent
                );
            }
            else
            {
                Log.Error("[MedalMod] RitualStageAction_StartBestowal: Leader or Awardee is null!");
            }
        }

        public override void ExposeData()
        {
        }
    }

    public class RitualOutcomeEffectWorkerAwardMedal : RitualOutcomeEffectWorker
    {
        [System.ThreadStatic]
        public static bool ApplyingCeremonyAward;

        public RitualOutcomeEffectWorkerAwardMedal() => InitializeSafety();

        public RitualOutcomeEffectWorkerAwardMedal(RitualOutcomeEffectDef def) : base(def) => InitializeSafety();

        private void InitializeSafety()
        {
            this.def ??= DefDatabase<RitualOutcomeEffectDef>.GetNamedSilentFail("ROCKET_AwardMedalOutcome");
            if (this.def is { comps: null }) this.def.comps = new();
        }

        private static KeyedText letterCitation = new("ROCKET_LetterMedalAwardedCitation");

        private const int MEDALS_DECORATED = 3;
        private const int MEDALS_HONORED = 5;
        private const int MEDALS_EXHALTED = 7;

        public override void Apply(float progress, Dictionary<Pawn, int> totalPresence, LordJob_Ritual jobRitual)
        {
            ApplyingCeremonyAward = true;
            try { ApplyImpl(progress, totalPresence, jobRitual); }
            finally { ApplyingCeremonyAward = false; }
        }

        private void ApplyImpl(float progress, Dictionary<Pawn, int> totalPresence, LordJob_Ritual jobRitual)
        {
            if (jobRitual.selectedTarget.Thing is not RocketMedal medal) return;
            var awardee = jobRitual.assignments.FirstAssignedPawn("awardee");
            var presenter = jobRitual.assignments.FirstAssignedPawn("leader");
            if (awardee == null || presenter == null) return;

            if (medal.Spawned) medal.DeSpawn();
            awardee.apparel.Wear(medal, false, false);
            if (LockedMedals.KeepIfUnworn(medal, awardee)) return;
            medal.isLocked = MedalMod.Settings.LockMedalsUponAward;
            medal.awardedBy = presenter;
            medal.awardedTick = Find.TickManager.TicksGame;

            var attendees = totalPresence.Count;
            var totalColonists = jobRitual.Map.mapPawns.FreeColonistsSpawnedCount;
            var roomImpressiveness = CeremonyQuality.GetRoomImpressiveness(jobRitual.selectedTarget);
            var hasCitation = !medal.citation.NullOrEmpty();

            var qualityScore = CeremonyQuality.GetQualityScore(
                attendees, totalColonists, roomImpressiveness, hasCitation);
            var stageIndex = CeremonyQuality.GetStageIndex(qualityScore);
            var qualityLabel = CeremonyQuality.GetQualityLabel(stageIndex);

            medal.ceremonyQuality = stageIndex;

            var awardedThought = DefDatabase<ThoughtDef>.GetNamed("ROCKET_AwardedMedal_Thought", false);
            var memory = (Thought_Memory)ThoughtMaker.MakeThought(awardedThought, stageIndex);
            awardee.needs?.mood?.thoughts.memories.TryGainMemory(memory);

            var spectatorThought = DefDatabase<ThoughtDef>.GetNamed("ROCKET_WitnessedMedalCeremony_Thought", false);
            if (spectatorThought != null)
            {
                foreach (var pawn in totalPresence.Keys)
                {
                    if (pawn == awardee) continue;
                    pawn.needs?.mood?.thoughts.memories.TryGainMemory(spectatorThought);
                }
            }

            var ext = medal.def.GetModExtension<MedalExtension>();
            if (ext is not null && ModsConfig.RoyaltyActive && Faction.OfEmpire != null)
                awardee.royalty.GainFavor(Faction.OfEmpire, ext.honorAwarded);

            if (MedalMod.Settings.MedalDynamicTraits)
            {
                var medalCount = 0;
                var worn = awardee.apparel.WornApparel;
                for (var i = 0; i < worn.Count; i++)
                    if (worn[i] is RocketMedal)
                        medalCount++;

                var decoratedDef = DefDatabase<TraitDef>.GetNamedSilentFail("ROCKET_Decorated");
                if (decoratedDef is not null)
                {
                    var targetDegree = medalCount switch
                    {
                        >= MEDALS_EXHALTED => 2,
                        >= MEDALS_HONORED => 1,
                        >= MEDALS_DECORATED => 0,
                        _ => -1
                    };
                    if (targetDegree >= 0)
                    {
                        var existing = awardee.story.traits.GetTrait(decoratedDef);
                        if (existing is null || targetDegree > existing.Degree)
                        {
                            if (existing is not null) awardee.story.traits.RemoveTrait(existing);
                            awardee.story.traits.GainTrait(new Trait(decoratedDef, targetDegree));
                            var label = decoratedDef.DataAtDegree(targetDegree).label.CapitalizeFirst();
                            Messages.Message(
                                "ROCKET_MessageNowConsidered".Translate(awardee.NameShortColored, label).Resolve(),
                                awardee,
                                MessageTypeDefOf.PositiveEvent
                            );
                        }
                    }
                }

                if (ext?.removesTraits != null)
                {
                    foreach (var entry in ext.removesTraits)
                    {
                        if (!Rand.Chance(entry.chance)) continue;

                        var existing = FindTrait(awardee, entry);
                        if (existing == null) continue;

                        awardee.story.traits.RemoveTrait(existing);
                        Messages.Message(
                            "ROCKET_MessageTraitOvercome".Translate(awardee.NameShortColored, entry.Label).Resolve(),
                            awardee,
                            MessageTypeDefOf.PositiveEvent
                        );
                    }
                }

                if (ext?.addsTraits != null)
                {
                    foreach (var entry in ext.addsTraits)
                    {
                        if (!Rand.Chance(entry.chance)) continue;
                        if (FindTrait(awardee, entry) != null) continue;

                        var newTrait = new Trait(entry.trait, entry.degree);
                        if (ConflictsWithExisting(awardee, newTrait)) continue;

                        awardee.story.traits.GainTrait(newTrait);
                        Messages.Message(
                            "ROCKET_MessageTraitGained".Translate(awardee.NameShortColored, entry.Label).Resolve(),
                            awardee,
                            MessageTypeDefOf.PositiveEvent
                        );
                    }
                }
            }

            var medalName = medal.MedalLabel;

            Find.LetterStack.ReceiveLetter(
                label: "ROCKET_LetterMedalAwardedLabel".Translate(medalName),
                text: LetterText(medal, awardee, presenter, medalName, qualityLabel, attendees),
                LetterDefOf.PositiveEvent,
                lookTargets: awardee
            );

            var medalTale = DefDatabase<TaleDef>.GetNamedSilentFail("ROCKET_AwardedMedalTale");
            if (medalTale != null)
                TaleRecorder.RecordTale(medalTale, presenter, awardee);

            Find.WindowStack.Add(new Dialog_MedalAwarded(medal, awardee, presenter));
        }

        private static Trait FindTrait(Pawn pawn, MedalDynamicTrait entry)
        {
            var traits = pawn.story.traits.allTraits;
            for (var i = 0; i < traits.Count; i++)
                if (traits[i].def == entry.trait && traits[i].Degree == entry.degree)
                    return traits[i];
            return null;
        }

        private static bool ConflictsWithExisting(Pawn pawn, Trait newTrait)
        {
            var traits = pawn.story.traits.allTraits;
            for (var i = 0; i < traits.Count; i++)
                if (traits[i].def.ConflictsWith(newTrait))
                    return true;
            return false;
        }

        private static string LetterText(RocketMedal medal, Pawn awardee, Pawn presenter, string medalName, string qualityLabel, int attendees)
        {
            var text = "ROCKET_LetterMedalAwardedText".Translate(
                awardee.NameFullColored,
                medalName,
                presenter.NameFullColored,
                qualityLabel,
                attendees,
                awardee.NameShortColored).ToString();
            var citation = medal.citation;
            if (citation.NullOrEmpty()) return text;
            return MedalMessages.Join(text, "\n\n", letterCitation.Verbatim(citation));
        }
    }

    public class RitualRole_Presenter : RitualRoleColonist
    {
        public override bool AppliesToPawn(Pawn p, out string reason, TargetInfo selectedTarget, LordJob_Ritual ritual = null, RitualRoleAssignments assignments = null, Precept_Ritual precept = null, bool skipReason = false)
        {
            if (!base.AppliesToPawn(p, out reason, selectedTarget, ritual, assignments, precept, skipReason))
                return false;
            var role = p.Ideo?.GetRole(p);
            if (role != null && (role.def == PreceptDefOf.IdeoRole_Leader || role.def == PreceptDefOf.IdeoRole_Moralist))
            {
                reason = null;
                return true;
            }
            if (!skipReason) reason = "ROCKET_MustBeLeaderOrGuide".Translate();
            return false;
        }
    }

    public class JobGiver_AwardSpeech : JobGiver_GiveSpeechFacingTarget
    {
        private static readonly AccessTools.FieldRef<InteractionDef, Texture2D> SymbolTexRef =
            AccessTools.FieldRefAccess<InteractionDef, Texture2D>("symbolTex");

        protected override Job TryGiveJob(Pawn pawn)
        {
            if (pawn.GetLord()?.LordJob is not LordJob_Ritual lordJob) return null;
            lordJob.Ritual.outcomeEffect ??= DefDatabase<RitualOutcomeEffectDef>.GetNamedSilentFail("ROCKET_AwardMedalOutcome").GetInstance();
            lordJob.Ritual.outcomeEffect.compDatas ??= new();
            var awardee = lordJob.assignments.FirstAssignedPawn("awardee");
            if (awardee is not { Spawned: true }) return null;
            var targetB = (LocalTargetInfo)awardee;
            var job = JobMaker.MakeJob(JobDefOf.GiveSpeech, (LocalTargetInfo)pawn.Position, targetB);
            job.showSpeechBubbles = true;
            job.speechFaceSpectatorsIfPossible = this.faceSpectatorsIfPossible;
            var interactDef = DefDatabase<InteractionDef>.GetNamedSilentFail("ROCKET_Speech_AwardMedal");
            if (interactDef != null && lordJob.selectedTarget.Thing is RocketMedal medal)
            {
                var medalTexture = medal.def.uiIcon;
                if (medalTexture != null)
                    SymbolTexRef(interactDef) = medalTexture;
            }
            job.interaction = interactDef;
            job.speechSoundMale = this.soundDefMale ?? SoundDefOf.Speech_Leader_Male;
            job.speechSoundFemale = this.soundDefFemale ?? SoundDefOf.Speech_Leader_Female;
            return job;
        }
    }

    [HarmonyPatch]
    public static class PatchSpeechGrammar
    {
        private static readonly AccessTools.FieldRef<PlayLogEntry_InteractionWithMany, InteractionDef> IntDefRef =
            AccessTools.FieldRefAccess<PlayLogEntry_InteractionWithMany, InteractionDef>("intDef");

        private static readonly AccessTools.FieldRef<PlayLogEntry_InteractionWithMany, Pawn> InitiatorRef =
            AccessTools.FieldRefAccess<PlayLogEntry_InteractionWithMany, Pawn>("initiator");

        // Resolved lazily so every social log entry costs a reference compare, not a defName string compare.
        private static InteractionDef _awardSpeechDef;

        /// <summary>The cache holds a def instance, and a language change replaces every def.</summary>
        internal static void DropDefCache() => _awardSpeechDef = null;

        public static MethodBase TargetMethod() => AccessTools.Method(typeof(PlayLogEntry_InteractionWithMany), "GenerateGrammarRequest");

        public static void Postfix(Verse.LogEntry __instance, ref GrammarRequest __result)
        {
            if (__instance is not PlayLogEntry_InteractionWithMany manyLog) return;
            var intDef = IntDefRef(manyLog);
            if (intDef == null) return;
            var awardDef = _awardSpeechDef ??= DefDatabase<InteractionDef>.GetNamedSilentFail("ROCKET_Speech_AwardMedal");
            if (awardDef == null || intDef != awardDef) return;

            var initiator = InitiatorRef(manyLog);
            var lordJob = initiator?.GetLord()?.LordJob as LordJob_Ritual;
            var awardee = lordJob?.assignments.FirstAssignedPawn("awardee");
            if (awardee == null) return;
            var rules = GrammarUtility.RulesForPawn("RECIPIENT", awardee, __result.Constants);
            __result.Rules.AddRange(rules);
        }
    }

    [HarmonyPatch(typeof(Pawn_ApparelTracker), nameof(Pawn_ApparelTracker.IsLocked))]
    public static class PatchRankAlwaysForced
    {
        public static void Postfix(Apparel __0, ref bool __result)
        {
            if (__0 is RocketMedal medal)
                __result = medal.isLocked;
        }
    }

    /// <summary>Strip can nest (a corpse strips its inner pawn), so each call gets its own list instead of a shared buffer.</summary>
    public static class LockedMedals
    {
        public static List<RocketMedal> Collect(Pawn_ApparelTracker apparel)
        {
            if (apparel == null) return null;
            List<RocketMedal> locked = null;
            var worn = apparel.WornApparel;
            for (var i = 0; i < worn.Count; i++)
                if (worn[i] is RocketMedal { isLocked: true } medal)
                    (locked ??= new List<RocketMedal>()).Add(medal);
            return locked;
        }

        public static void Restore(Pawn_ApparelTracker apparel, List<RocketMedal> locked)
        {
            if (locked == null || locked.Count == 0) return;
            if (apparel == null) return;

            for (var i = 0; i < locked.Count; i++)
            {
                var medal = locked[i];
                if (medal.Destroyed) continue;
                if (apparel.WornApparel.Contains(medal)) continue;

                if (medal.Spawned) medal.DeSpawn();
                Restoring = true;
                try { apparel.Wear(medal, false, true); }
                finally { Restoring = false; }
                KeepIfUnworn(medal, apparel.pawn);
            }
        }

        public static bool Restoring;

        /// <summary>A medal vanilla refused to wear is in no container; without this it is lost on the next save.</summary>
        public static bool KeepIfUnworn(RocketMedal medal, Pawn pawn)
        {
            if (medal.Destroyed || medal.Spawned || medal.holdingOwner != null) return false;
            var map = pawn.MapHeld;
            if (map == null || !GenPlace.TryPlaceThing(medal, pawn.PositionHeld, map, ThingPlaceMode.Near))
                pawn.inventory?.innerContainer.TryAdd(medal);
            return true;
        }
    }

    /// <summary>Medals lock through isLocked, never vanilla's lockedApparel list, which is null for most pawns and makes vanilla Unlock throw mid-removal.</summary>
    [HarmonyPatch(typeof(Pawn_ApparelTracker), nameof(Pawn_ApparelTracker.Unlock))]
    public static class PatchMedalUnlock
    {
        private static readonly AccessTools.FieldRef<Pawn_ApparelTracker, List<Apparel>> LockedRef =
            AccessTools.FieldRefAccess<Pawn_ApparelTracker, List<Apparel>>("lockedApparel");

        public static bool Prefix(Pawn_ApparelTracker __instance, Apparel apparel)
        {
            if (apparel is not RocketMedal) return true;
            LockedRef(__instance)?.Remove(apparel);
            return false;
        }
    }

    /// <summary>Losing a body part re-checks worn apparel with HasPartsToWear and silently discards failures; the ceremony gate must not apply there.</summary>
    [HarmonyPatch(typeof(Pawn_ApparelTracker), nameof(Pawn_ApparelTracker.Notify_LostBodyPart))]
    public static class PatchLostBodyPartKeepsMedals
    {
        public static bool Checking;

        public static void Prefix() => Checking = true;

        public static void Finalizer() => Checking = false;
    }

    [HarmonyPatch(typeof(Corpse), nameof(Corpse.Strip))]
    public static class PatchCorpseStripMedals
    {
        public static void Prefix(Corpse __instance, out List<RocketMedal> __state) =>
            __state = LockedMedals.Collect(__instance.InnerPawn?.apparel);

        public static void Postfix(Corpse __instance, List<RocketMedal> __state) =>
            LockedMedals.Restore(__instance.InnerPawn?.apparel, __state);
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Strip))]
    public static class PatchPawnStripMedals
    {
        public static void Prefix(Pawn __instance, out List<RocketMedal> __state) =>
            __state = LockedMedals.Collect(__instance.apparel);

        public static void Postfix(Pawn __instance, List<RocketMedal> __state) =>
            LockedMedals.Restore(__instance.apparel, __state);
    }

    [HarmonyPatch(typeof(JobGiver_OptimizeApparel), nameof(JobGiver_OptimizeApparel.ApparelScoreRaw))]
    public static class PatchMedalNoAutoEquip
    {
        public static void Postfix(Pawn pawn, Apparel ap, ref float __result)
        {
            if (ap is RocketMedal)
                __result = -10000f;
        }
    }

    [HarmonyPatch(typeof(ApparelUtility), nameof(ApparelUtility.HasPartsToWear))]
    public static class Patch_ApparelUtility_HasPartsToWear
    {
        public static void Postfix(Pawn p, ThingDef apparel, ref bool __result)
        {
            if (!__result || p == null) return;
            if (!typeof(RocketMedal).IsAssignableFrom(apparel.thingClass)) return;

            if (RitualOutcomeEffectWorkerAwardMedal.ApplyingCeremonyAward) return;
            if (LockedMedals.Restoring || PatchLostBodyPartKeepsMedals.Checking) return;
            if (PawnOwnsBiocodedMedalDef(p, apparel)) return;

            if (MedalMod.Settings.MedalsRequireCeremony && !MedalMod.CheckRitualStatus(p))
                __result = false;
        }

        private static bool PawnOwnsBiocodedMedalDef(Pawn p, ThingDef apparelDef)
        {
            var worn = p.apparel?.WornApparel;
            if (worn != null)
            {
                for (var i = 0; i < worn.Count; i++)
                {
                    if (worn[i].def != apparelDef) continue;
                    if (worn[i] is RocketMedal m && m.BiocodeComp is { Biocoded: true } b && b.CodedPawn == p)
                        return true;
                }
            }
            var inv = p.inventory?.innerContainer;
            if (inv == null) return false;
            for (var i = 0; i < inv.Count; i++)
            {
                if (inv[i].def != apparelDef) continue;
                if (inv[i] is RocketMedal m && m.BiocodeComp is { Biocoded: true } b && b.CodedPawn == p)
                    return true;
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(Pawn_ApparelTracker), nameof(Pawn_ApparelTracker.Wear))]
    public static class PatchMedalBiocodeManual
    {
        public static bool Prefix(Pawn_ApparelTracker __instance, Apparel newApparel)
        {
            if (newApparel is not RocketMedal medal) return true;
            var comp = medal.BiocodeComp;
            if (comp == null) return true;

            // The bestowal Apply path bypasses the ceremony rejection — see ApplyingCeremonyAward.
            if (!RitualOutcomeEffectWorkerAwardMedal.ApplyingCeremonyAward
                && MedalMod.Settings.MedalsRequireCeremony
                && !MedalMod.CheckRitualStatus(__instance.pawn)
                && !comp.Biocoded)
            {
                var wearer = __instance.pawn;
                if (wearer.Faction is { IsPlayer: true } || wearer.HostFaction is { IsPlayer: true })
                    Messages.Message("ROCKET_FailMedalNeedsCeremony".Translate(), MessageTypeDefOf.RejectInput, false);
                return false;
            }

            if (comp.Biocoded && comp.CodedPawn != __instance.pawn)
            {
                Messages.Message("ROCKET_MedalBiocodeReject".Translate(comp.CodedPawn.LabelShort), MessageTypeDefOf.RejectInput, false);
                return false;
            }

            if (!comp.Biocoded)
            {
                var pawn = __instance.pawn;
                comp.CodeFor(pawn);
                var cleanLabel = GenLabel.ThingLabel(medal.def, medal.Stuff, 1);
                Log.Message(MedalMessages.Join("[MedalMod] Biocoded ", cleanLabel, " to ", pawn.LabelShort));
                Messages.Message(
                    "ROCKET_MessageMedalAwarded".Translate(pawn.NameShortColored, medal.MedalLabel).Resolve(),
                    pawn,
                    MessageTypeDefOf.PositiveEvent);
                if (pawn.needs is { mood: not null })
                {
                    var awardedThought = DefDatabase<ThoughtDef>.GetNamed("ROCKET_AwardedMedal_Thought", false);
                    if (awardedThought != null)
                        pawn.needs.mood.thoughts.memories.TryGainMemory(awardedThought);
                }
            }
            return true;
        }
    }

    /// <summary>Redoes everything derived from defs after each StaticConstructorOnStartupUtility.CallAll, which ends every def build: at launch and after a language change. A static constructor would run only for the first.</summary>
    public static class MedalStartup
    {
        private static Harmony harmony;
        private static bool hooked;
        private static bool patched;
        private static int runs;

        internal static void Hook()
        {
            if (hooked) return;

            hooked = true;
            try
            {
                harmony ??= new Harmony(MedalMod.HARMONY_ID);
                harmony.Patch(
                    AccessTools.Method(typeof(StaticConstructorOnStartupUtility), nameof(StaticConstructorOnStartupUtility.CallAll)),
                    postfix: new HarmonyMethod(typeof(MedalStartup), nameof(AfterCallAll)));
            }
            catch (Exception e)
            {
                LogFailure("hook StaticConstructorOnStartupUtility.CallAll, so it falls back to its safety net", e);
            }
        }

        public static void AfterCallAll() => Run();

        /// <summary>Queued by StartupSafetyNet to run after the first CallAll.</summary>
        internal static void RunIfMissed()
        {
            if (runs > 0) return;

            Log.Warning("[MedalMod] The startup hook on StaticConstructorOnStartupUtility.CallAll did not fire, so startup ran late. After changing language, restart the game, or pawns lose their Medals tab and the mod's icons.");
            Run();
        }

        private static void Run()
        {
            var watch = Stopwatch.StartNew();
            Step("apply Harmony patches", ApplyPatches);
            Step("arbitrate inspector tabs", ArbitrateTabs);
            Step("load UI textures", MedalTextures.Load);
            Step("drop caches built before this def build", DropStaleCaches);
            runs++;
            LogSummary(watch.ElapsedMilliseconds);
        }

        /// <summary>Each step is isolated so one failing does not stop the rest.</summary>
        private static void Step(string name, Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                LogFailure(name, e);
            }
        }

        private static void ApplyPatches()
        {
            if (patched) return;

            // a failed PatchAll is not retried: Harmony would apply the classes that had succeeded a second time
            patched = true;
            harmony ??= new Harmony(MedalMod.HARMONY_ID);
            harmony.PatchAll(typeof(MedalStartup).Assembly);
        }

        /// <summary>Alone, the Medals tab goes on pawns. With the shared Service tab on, it comes off and is shown as a section of whichever mod hosts.</summary>
        private static void ArbitrateTabs() =>
            ServiceTab.SetOnHumanlikes(typeof(ITab_PawnMedals), ServiceTab.Arbitrate() is ServiceTabMode.Off);

        private static void DropStaleCaches()
        {
            PatchSpeechGrammar.DropDefCache();
            Dialog_MedalCatalog.DropGrayscaleCache();
        }

        private static void LogFailure(string step, Exception exception)
        {
            var sb = new SpanBuilder(stackalloc char[CharBuffer._2048]);
            sb.Append("[MedalMod] Startup failed to ");
            sb.Append(step);
            sb.Append(": ");
            sb.Append(exception.ToString());
            Log.Error(sb.ToString());
        }

        private static void LogSummary(long milliseconds)
        {
            var sb = new SpanBuilder(stackalloc char[CharBuffer._256]);
            sb.Append("[MedalMod] Startup ");
            sb.Append(runs);
            sb.Append(": ");
            sb.Append(ServiceTab.Mode switch
            {
                ServiceTabMode.Host => "Service tab hosted by this mod",
                ServiceTabMode.Guest => "Service tab hosted by another mod",
                _ => "own Medals tab"
            });
            sb.Append(", ");
            sb.Append(milliseconds);
            sb.Append(" ms.");
            Log.Message(sb.ToString());
        }
    }

    /// <summary>Its static constructor runs inside the first CallAll, so the check it queues runs just after the postfix should have.</summary>
    [StaticConstructorOnStartup]
    public static class StartupSafetyNet
    {
        static StartupSafetyNet() => LongEventHandler.ExecuteWhenFinished(MedalStartup.RunIfMissed);
    }

    [HarmonyPatch(typeof(PawnRenderNodeWorker), nameof(PawnRenderNodeWorker.CanDrawNow))]
    public static class PatchMedalVisibility
    {
        public static void Postfix(PawnRenderNode node, PawnDrawParms parms, ref bool __result)
        {
            if (!__result) return;
            if (node is not PawnRenderNode_Apparel { apparel: RocketMedal apparelNode }) return;
            if (!MedalMod.Settings.DrawMedalsOnPawns)
            {
                __result = false;
                return;
            }

            if (parms.facing == Rot4.North)
            {
                __result = false;
                return;
            }

            var worn = parms.pawn.apparel.WornApparel;
            var maxDisplayed = MedalMod.Settings.MaxDisplayedMedals;
            var myIndex = 0;

            for (var i = 0; i < worn.Count; i++)
            {
                if (worn[i] is not RocketMedal) continue;
                if (worn[i] == apparelNode)
                {
                    if (myIndex >= maxDisplayed) __result = false;
                    return;
                }
                myIndex++;
            }
        }
    }

    [HarmonyPatch(typeof(ApparelUtility), nameof(ApparelUtility.CanWearTogether))]
    public static class PatchMedalConflict
    {
        public static void Postfix(ThingDef A, ThingDef B, BodyDef body, ref bool __result)
        {
            if (__result) return;
            var aIsMedal = typeof(RocketMedal).IsAssignableFrom(A.thingClass);
            var bIsMedal = typeof(RocketMedal).IsAssignableFrom(B.thingClass);
            if (aIsMedal && bIsMedal)
                __result = true;
        }
    }

    [HarmonyPatch(typeof(ApparelGraphicRecordGetter), nameof(ApparelGraphicRecordGetter.TryGetGraphicApparel))]
    public static class PatchMedalGraphicRecord
    {
        public static bool Prefix(Apparel apparel, BodyTypeDef bodyType, ref ApparelGraphicRecord rec, ref bool __result)
        {
            if (apparel is not RocketMedal medal) return true;

            var graphic = GraphicDatabase.Get<Graphic_Single>(
                medal.def.apparel.wornGraphicPath,
                ShaderDatabase.CutoutComplex,
                Vector2.one,
                medal.DrawColor,
                medal.DrawColorTwo
            );

            rec = new ApparelGraphicRecord(graphic, apparel);
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(PawnRenderNodeWorker), nameof(PawnRenderNodeWorker.ScaleFor))]
    public static class PatchMedalScale
    {
        private const float BaseScale = 0.3f;

        public static void Postfix(PawnRenderNode node, PawnDrawParms parms, ref Vector3 __result)
        {
            if (node is not PawnRenderNode_Apparel { apparel: RocketMedal }) return;
            __result *= BaseScale * BodyScale(parms);
        }

        public static float GetScale(PawnRenderNode node, PawnDrawParms parms)
        {
            if (node is not PawnRenderNode_Apparel { apparel: RocketMedal }) return 0f;
            return BodyScale(parms);
        }

        /// <summary>The player's scale setting only applies once a body type is known; a pawn without one draws at 1.</summary>
        public static float BodyScale(in PawnDrawParms parms)
        {
            var bodyModifier = 1.0f;
            var bodyType = parms.pawn?.story?.bodyType;
            if (bodyType == null) return bodyModifier;
            if (bodyType == BodyTypeDefOf.Hulk) bodyModifier = 1.15f;
            else if (bodyType == BodyTypeDefOf.Fat) bodyModifier = 1.15f;
            else if (bodyType == BodyTypeDefOf.Thin) bodyModifier = 0.9f;
            else if (bodyType == BodyTypeDefOf.Female) bodyModifier = 0.95f;
            bodyModifier *= MedalMod.Settings.MedalScale;
            return bodyModifier;
        }
    }

    [HarmonyPatch(typeof(PawnRenderNodeWorker), nameof(PawnRenderNodeWorker.OffsetFor))]
    public static class PatchMedalOffset
    {
        private const float BaseXOffset = 0.02f;
        private const float RowZDrop = 0.1f;

        public static void Postfix(PawnRenderNode node, PawnDrawParms parms, ref Vector3 __result)
        {
            if (node is not PawnRenderNode_Apparel { apparel: RocketMedal } apparelNode)
                return;

            __result.z += -0.148f;
            var scale = PatchMedalScale.BodyScale(parms);
            var indexOffset = 0.1f * scale;
            var bodyType = parms.pawn?.story?.bodyType;
            var shift = 0.02f * scale;
            var maxMedalsPerRow = bodyType != null && (bodyType == BodyTypeDefOf.Hulk || bodyType == BodyTypeDefOf.Fat) ? 4 : 3;
            var sideOn = parms.facing == Rot4.West || parms.facing == Rot4.East;

            __result.x += sideOn ? 0 : shift;

            var worn = parms.pawn.apparel.WornApparel;
            var totalMedals = 0;
            var myIndex = -1;

            for (var i = 0; i < worn.Count; i++)
            {
                if (worn[i] is not RocketMedal) continue;
                if (worn[i] == apparelNode.apparel)
                    myIndex = totalMedals;
                totalMedals++;
            }
            if (myIndex == -1) return;

            var reverseIndex = (totalMedals - 1) - myIndex;

            var row = reverseIndex / maxMedalsPerRow;
            var col = reverseIndex % maxMedalsPerRow;

            var totalRows = (totalMedals + maxMedalsPerRow - 1) / maxMedalsPerRow;
            var medalsInThisRow = maxMedalsPerRow;

            if (row == totalRows - 1 && totalMedals % maxMedalsPerRow != 0)
                medalsInThisRow = totalMedals % maxMedalsPerRow;

            // A partially filled bottom row is centred by shifting it right by half the missing width.
            var missingMedals = maxMedalsPerRow - medalsInThisRow;
            var centeredCol = col + (missingMedals / 2f);

            var baseX = sideOn ? 0 : BaseXOffset;
            var shiftX = baseX + (centeredCol * indexOffset);
            if (parms.facing == Rot4.West || parms.facing == Rot4.North)
                __result.x -= shiftX;
            else
                __result.x += shiftX;

            __result.z -= (row * RowZDrop * scale);
        }
    }
}
