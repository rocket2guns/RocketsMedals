using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using UnityStubs.Gui;
using Verse;

namespace MedalMod
{
    public enum ServiceTabMode
    {
        Off,
        Host,
        Guest
    }

    /// <summary>Decides this mod's part in the "Service" inspector tab shared by Rocket's Ranks, Badges and Medals. Each mod carries this file, the same but for its namespace and KEY_PREFIX, and reaches the same answer alone from the host types that are loaded.</summary>
    public static class ServiceTab
    {
        private const string KEY_PREFIX = "ROCKET_MedalService_";
        internal const string TAB_LABEL_KEY = KEY_PREFIX + "Tab";

        /// <summary>One per mod, in hosting order. A mod takes part only when its host type is loaded.</summary>
        private static readonly string[] HostTypeNames =
        {
            "RocketsRanks.ITab_Service",
            "RocketsBadges.ITab_Service",
            "MedalMod.ITab_Service"
        };

        /// <summary>In sub-tab order. A section belongs to the mod whose namespace it is in.</summary>
        private static readonly SectionSpec[] SectionSpecs =
        {
            new("RocketsRanks.ITab_PawnRanks", KEY_PREFIX + "Promotions"),
            new("RocketsBadges.ITab_PawnBadge", KEY_PREFIX + "Assignments"),
            new("MedalMod.ITab_PawnMedals", KEY_PREFIX + "Medals"),
            new("RocketsRanks.ITab_PawnRankSettings", KEY_PREFIX + "Settings")
        };

        private static int unusableSectionsReported;
        private static bool unlistedReported;

        /// <summary>As of the last Arbitrate. Off when fewer than two mods take part; otherwise Host when this mod's ITab_Service is the one on pawns, Guest when another mod's is.</summary>
        public static ServiceTabMode Mode { get; private set; }

        /// <summary>Run after every def build. Sets Mode and puts this mod's ITab_Service on humanlike races when it hosts, off otherwise. The caller then puts its own section tabs on when the result is Off and takes them off otherwise.</summary>
        public static ServiceTabMode Arbitrate()
        {
            var own = typeof(ITab_Service);
            Type host = null;
            var takingPart = 0;
            var listed = false;
            for (var i = 0; i < HostTypeNames.Length; i++)
            {
                var type = GenTypes.GetTypeInAnyAssembly(HostTypeNames[i]);
                if (type == null) continue;

                takingPart++;
                host ??= type;
                listed |= type == own;
            }

            if (!listed)
                ReportUnlisted(own);
            if (!listed || takingPart < 2)
                Mode = ServiceTabMode.Off;
            else
                Mode = host == own ? ServiceTabMode.Host : ServiceTabMode.Guest;

            var hosting = Mode is ServiceTabMode.Host;
            ITab_Service.Rebind(hosting);
            SetOnHumanlikes(own, hosting);
            return Mode;
        }

        /// <summary>Puts a tab on, or takes it off, every humanlike race and its corpse. Safe to repeat, and needed again each time defs are rebuilt.</summary>
        public static void SetOnHumanlikes(Type tabType, bool present)
        {
            var tab = present ? InspectTabManager.GetSharedInstance(tabType) : null;
            var defs = DefDatabase<ThingDef>.AllDefsListForReading;
            for (var i = 0; i < defs.Count; i++)
            {
                var def = defs[i];
                if (def.race is not { Humanlike: true }) continue;

                SetOnDef(def, tabType, tab);
                SetOnDef(def.race.corpseDef, tabType, tab);
            }
        }

        private static void SetOnDef(ThingDef def, Type tabType, InspectTabBase tab)
        {
            if (def == null) return;

            if (tab == null)
            {
                def.inspectorTabs?.Remove(tabType);
                var resolved = def.inspectorTabsResolved;
                if (resolved == null) return;

                for (var i = resolved.Count - 1; i >= 0; i--)
                {
                    if (resolved[i]?.GetType() == tabType)
                        resolved.RemoveAt(i);
                }
                return;
            }

            def.inspectorTabs ??= new List<Type>();
            if (!def.inspectorTabs.Contains(tabType))
                def.inspectorTabs.Add(tabType);
            def.inspectorTabsResolved ??= new List<InspectTabBase>();
            if (!def.inspectorTabsResolved.Contains(tab))
                def.inspectorTabsResolved.Add(tab);
        }

        /// <summary>Fills the host's list with every section whose owning mod takes part, in sub-tab order. A section that cannot be created or bound is reported once and left out, and then has no tab at all: its mod, as a guest, took its own tab off because a host type exists, not because hosting worked.</summary>
        internal static void BindSections(List<ServiceSection> sections)
        {
            for (var i = 0; i < SectionSpecs.Length; i++)
            {
                var spec = SectionSpecs[i];
                var type = GenTypes.GetTypeInAnyAssembly(spec.TypeName);
                if (type == null || !OwnerTakesPart(type)) continue;

                try
                {
                    sections.Add(new ServiceSection(i, spec.LabelKey, type));
                }
                catch (Exception e)
                {
                    if ((unusableSectionsReported & (1 << i)) != 0) continue;

                    unusableSectionsReported |= 1 << i;
                    LogError(spec.TypeName, "cannot be hosted and is left out.", e);
                }
            }
        }

        private static bool OwnerTakesPart(Type section)
        {
            for (var i = 0; i < HostTypeNames.Length; i++)
            {
                var host = GenTypes.GetTypeInAnyAssembly(HostTypeNames[i]);
                if (host != null && host.Namespace == section.Namespace) return true;
            }
            return false;
        }

        private static void ReportUnlisted(Type own)
        {
            if (unlistedReported) return;

            unlistedReported = true;
            LogError(own.FullName, "is not in the list of host types, so this mod keeps its own tab.", null);
        }

        internal static void LogError(string subject, string problem, Exception exception)
        {
            var sb = new SpanBuilder(stackalloc char[CharBuffer._2048]);
            sb.Append('[');
            sb.Append(typeof(ITab_Service).Namespace);
            sb.Append("] Service tab: ");
            sb.Append(subject);
            sb.Append(' ');
            sb.Append(problem);
            if (exception != null)
            {
                sb.AppendLine();
                sb.Append(exception.ToString());
            }
            Log.Error(sb.ToString());
        }
    }

    internal readonly struct SectionSpec
    {
        public readonly string TypeName;
        public readonly string LabelKey;

        public SectionSpec(string typeName, string labelKey)
        {
            TypeName = typeName;
            LabelKey = labelKey;
        }
    }

    /// <summary>One hosted tab. The host knows it only as its shared instance and delegates bound to its protected members, so no mod references another.</summary>
    internal sealed class ServiceSection
    {
        private const BindingFlags ANY_INSTANCE = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly AccessTools.FieldRef<InspectTabBase, Vector2> SizeRef =
            AccessTools.FieldRefAccess<InspectTabBase, Vector2>("size");

        public readonly int Index;
        public readonly string LabelKey;
        public readonly InspectTabBase Tab;
        public readonly Action Choose;
        public readonly Func<bool> IsShown;

        private readonly Action fillTab;
        private readonly Action updateSize;
        private bool failureReported;

        /// <summary>Throws when the tab cannot be created or its FillTab cannot be bound.</summary>
        public ServiceSection(int index, string labelKey, Type type)
        {
            Index = index;
            LabelKey = labelKey;
            Tab = InspectTabManager.GetSharedInstance(type);
            fillTab = Bind("FillTab");
            updateSize = Bind("UpdateSize");
            Choose = () => ITab_Service.Choose(this);
            IsShown = () => ITab_Service.IsShown(this);
        }

        public bool Visible
        {
            get
            {
                try
                {
                    return Tab.IsVisible;
                }
                catch (Exception e)
                {
                    Report("threw from IsVisible and is treated as hidden.", e);
                    return false;
                }
            }
        }

        /// <summary>The section's size after its own UpdateSize.</summary>
        public Vector2 Measure()
        {
            updateSize();
            return SizeRef(Tab);
        }

        /// <summary>FillTab inside a group of the section's own size. Afterwards every group and scroll view it left open is closed and font, anchor, wrap and colour are put back, so a section that throws cannot unbalance the rest of the frame.</summary>
        public void Draw(float top)
        {
            var size = SizeRef(Tab);
            var font = Text.Font;
            var anchor = Text.Anchor;
            var wordWrap = Text.WordWrap;
            var color = GUI.color;
            var backend = GuiBackend.Current;
            var scrollViews = Widgets.mouseOverScrollViewStack.Count;

            Widgets.BeginGroup(new Rect(0f, top, size.x, size.y));
            var groups = backend?.GroupCount ?? 0;
            try
            {
                fillTab();
            }
            catch (Exception e)
            {
                Report("threw while drawing.", e);
            }

            while (Widgets.mouseOverScrollViewStack.Count > scrollViews)
                Widgets.EndScrollView();
            while (backend != null && backend.GroupCount > groups)
                Widgets.EndGroup();
            Widgets.EndGroup();

            Text.Font = font;
            Text.Anchor = anchor;
            Text.WordWrap = wordWrap;
            GUI.color = color;
        }

        private Action Bind(string methodName)
        {
            var type = Tab.GetType();
            var method = type.GetMethod(methodName, ANY_INSTANCE, null, Type.EmptyTypes, null)
                ?? throw new MissingMethodException(type.FullName, methodName);
            return (Action)Delegate.CreateDelegate(typeof(Action), Tab, method);
        }

        private void Report(string problem, Exception exception)
        {
            if (failureReported) return;

            failureReported = true;
            ServiceTab.LogError(Tab.GetType().FullName, problem, exception);
        }
    }

    /// <summary>The host: a sub-tab bar listing the sections visible for the selection, over the chosen section drawing itself. It passes OnOpen, TabUpdate, UpdateSize, Notify_ClickOutsideWindow and Notify_ClearingAllMapsMemory on to sections; a section's ExtraOnGUI is never called.</summary>
    public sealed class ITab_Service : ITab
    {
        private const float TAB_BAR_TOP_GAP = 4f;
        private const float TAB_BAR_HEIGHT = TAB_BAR_TOP_GAP + TabDrawer.TabHeight;
        private const float CLOSE_BUTTON_WIDTH = 28f;

        /// <summary>The border a menu section draws under its tabs.</summary>
        private static readonly Color TabBarLineColor = new(0.53f, 0.53f, 0.53f);

        private static readonly List<ServiceSection> sections = new();
        private static readonly List<TabRecord> tabRecords = new();
        private static int tabRecordsMask;
        private static LoadedLanguage tabRecordsLanguage;
        private static int chosenIndex;
        private static ServiceSection shown;

        public ITab_Service()
        {
            labelKey = ServiceTab.TAB_LABEL_KEY;
        }

        public override bool IsVisible
        {
            get
            {
                for (var i = 0; i < sections.Count; i++)
                {
                    if (sections[i].Visible) return true;
                }
                return false;
            }
        }

        internal static void Rebind(bool hosting)
        {
            sections.Clear();
            tabRecords.Clear();
            shown = null;
            if (hosting)
                ServiceTab.BindSections(sections);
        }

        internal static void Choose(ServiceSection section)
        {
            chosenIndex = section.Index;
            shown = section;
            section.Tab.OnOpen();
        }

        internal static bool IsShown(ServiceSection section) => ReferenceEquals(shown, section);

        public override void OnOpen()
        {
            ShowChosen();
            shown?.Tab.OnOpen();
        }

        public override void TabUpdate()
        {
            if (shown is { Visible: true })
                shown.Tab.TabUpdate();
        }

        public override void Notify_ClickOutsideWindow() => shown?.Tab.Notify_ClickOutsideWindow();

        public override void Notify_ClearingAllMapsMemory()
        {
            for (var i = 0; i < sections.Count; i++)
                sections[i].Tab.Notify_ClearingAllMapsMemory();
        }

        protected override void UpdateSize()
        {
            var width = 0f;
            var height = 0f;
            for (var i = 0; i < sections.Count; i++)
            {
                var sectionSize = sections[i].Measure();
                width = Mathf.Max(width, sectionSize.x);
                height = Mathf.Max(height, sectionSize.y);
            }
            size = new Vector2(width, height + TAB_BAR_HEIGHT);
        }

        protected override void FillTab()
        {
            var visibleMask = ShowChosen();
            if (shown == null) return;

            EnsureTabRecords(visibleMask);
            Widgets.DrawLineHorizontal(0f, TAB_BAR_HEIGHT, size.x, TabBarLineColor);
            TabDrawer.DrawTabs(new Rect(0f, TAB_BAR_HEIGHT, size.x - CLOSE_BUTTON_WIDTH, size.y - TAB_BAR_HEIGHT), tabRecords);
            shown.Draw(TAB_BAR_HEIGHT);
        }

        /// <summary>Shows the remembered section when it is visible for the selection, otherwise the first visible one, leaving the remembered choice alone. Returns the visible sections as a mask of their indices.</summary>
        private static int ShowChosen()
        {
            var visibleMask = 0;
            ServiceSection first = null;
            ServiceSection chosen = null;
            for (var i = 0; i < sections.Count; i++)
            {
                var section = sections[i];
                if (!section.Visible) continue;

                visibleMask |= 1 << section.Index;
                first ??= section;
                if (section.Index == chosenIndex)
                    chosen = section;
            }
            shown = chosen ?? first;
            return visibleMask;
        }

        private static void EnsureTabRecords(int visibleMask)
        {
            var language = LanguageDatabase.activeLanguage;
            if (tabRecords.Count > 0 && tabRecordsMask == visibleMask && ReferenceEquals(tabRecordsLanguage, language)) return;

            tabRecordsMask = visibleMask;
            tabRecordsLanguage = language;
            tabRecords.Clear();
            for (var i = 0; i < sections.Count; i++)
            {
                var section = sections[i];
                if ((visibleMask & (1 << section.Index)) != 0)
                    tabRecords.Add(new TabRecord(section.LabelKey.Translate(), section.Choose, section.IsShown));
            }
        }
    }
}
