using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Gallop;
using UnityEngine;
using UnityEngine.UI;
using Entry = UmaDatabaseController.StoryMenuEntry;

public partial class UmaViewerUI
{
    private StoryRoutePlan storyPlan;
    private StoryRoutePlan singleStoryPlan;
    private StoryRoutePlan.Settings routeDefaults;
    private RectTransform storyRoutePanel;
    private ScrollRect routeList;
    private Text routeSummary;
    private Button routeApply;
    private Coroutine routeScan;
    private readonly Dictionary<int, StoryScenarioBranches.Cast> routeCasts = new();
    private Newtonsoft.Json.Linq.JObject routeCastIndex;
    private float routeFocus;
    private readonly Dictionary<(string key, int flags, Language language, string trainer, int character, int support), StoryRouteScript> routeScripts =
        new Dictionary<(string, int, Language, string, int, int), StoryRouteScript>();

    private (string, int, Language, string, int, int) RouteCacheKey(Entry entry) =>
        (RouteKey(entry), RouteFlags, Config.Instance.Language, Config.Instance.TrainerName,
            StoryActor(entry), StorySupport(entry)?.Id ?? 0);
    private int routeCount, routeUnavailable;
    private float routeY;
    private (float y, bool active)? routeTail;
    private int RouteFlags => (Config.Instance.TrainerGender == TrainerSex.Female ? 4 : 2) | 32 | 64 | 4096 | 8192;
    private string RouteKey(Entry entry) => entry == storySelectedEntry ? storySelectedKey :
        entry.StoryType != 1 || FindStoryResource(entry.Key) != null ? entry.Key : entry.ShortKey;

    private Toggle RouteToggle(Transform parent, string label, bool value, float x, float y, float width, Action<bool> change)
    {
        var toggle = Instantiate(storyShortToggle, parent);
        toggle.gameObject.SetActive(true);
        toggle.onValueChanged = new Toggle.ToggleEvent();
        toggle.name = label;
        toggle.interactable = true;
        toggle.SetIsOnWithoutNotify(value);
        SetGachaSetLabel(toggle.transform, label);
        var text = toggle.transform.Find("Label").GetComponent<Text>();
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = 14;
        text.resizeTextMaxSize = 21;
        PlaceGachaSetItem((RectTransform)toggle.transform, x, y, width, 38);
        toggle.onValueChanged.AddListener(on => change(on));
        return toggle;
    }

    private ScrollRect CreateStoryScroll(RectTransform panel, string name, float top, float height)
    {
        var list = Instantiate(storyCategories, panel);
        list.name = name;
        PlaceGachaSetItem((RectTransform)list.transform, 24, top, panel.rect.width - 48, height);
        list.gameObject.SetActive(true);
        list.horizontal = false;
        var content = list.content;
        foreach (var layout in content.GetComponents<LayoutGroup>()) layout.enabled = false;
        var fitter = content.GetComponent<ContentSizeFitter>();
        if (fitter) fitter.enabled = false;
        content.anchorMin = new Vector2(0, 1);
        content.anchorMax = Vector2.one;
        content.pivot = new Vector2(0, 1);
        content.sizeDelta = Vector2.zero;
        content.anchoredPosition = Vector2.zero;
        ClearStoryRows(list);
        return list;
    }

    private void OpenStoryRoute()
    {
        if (storyRoutePanel || storyPlaying || storySelectingLive) return;
        singleStoryPlan = storyPlan;
        var original = (RectTransform)storyEntryPanel.transform;
        var panel = storyRoutePanel = CreateGachaSetWindow("Story Route", original.parent, () => CloseStoryRoute(false));
        var space = ((RectTransform)original.parent).rect.size;
        panel.sizeDelta = Vector2.Min(space - new Vector2(48, 48), new Vector2(1360, 1000));
        storyEntryPanel.SetActive(false);
        float w = panel.rect.width, h = panel.rect.height;
        SetGachaSetLabel(panel.Find("Title_BG"), UiLocalization.T("Continuous play"));
        routeSummary = GachaSetText("", panel, 20);
        routeSummary.alignment = TextAnchor.MiddleLeft;
        PlaceGachaSetItem(routeSummary.rectTransform, 32, 58, w - 64, 44);
        routeList = CreateStoryScroll(panel, "Route List", 108, h - 202);
        routeList.movementType = ScrollRect.MovementType.Clamped;
        var reset = CreateGachaSetButton("Reset", panel, () =>
        {
            storyPlan.Choices = routeDefaults.Copy();
            DrawRoute(true);
        });
        SetGachaSetLabel(reset.transform, UiLocalization.T("Restore defaults"));
        var focus = CreateGachaSetButton("Focus", panel, FocusRouteStart);
        SetGachaSetLabel(focus.transform, UiLocalization.T("Find start"));
        routeApply = CreateGachaSetButton("Play Route", panel, () => CloseStoryRoute(true));
        SetGachaSetLabel(routeApply.transform, UiLocalization.T("Start playback"));
        float width = Mathf.Min(218, (w - 96) / 3);
        PlaceGachaSetItem((RectTransform)reset.transform, w / 2 - width * 1.5f - 20, h - 73, width, 48);
        PlaceGachaSetItem((RectTransform)focus.transform, w / 2 - width / 2, h - 73, width, 48);
        PlaceGachaSetItem((RectTransform)routeApply.transform, w / 2 + width / 2 + 20, h - 73, width, 48);
        routeApply.interactable = reset.interactable = focus.interactable = false;
        routeScan = StartCoroutine(ReadRouteScripts(reset, focus));
    }

    private List<Entry> IndexScenarioCasts(List<Entry> visible, HashSet<int> members)
    {
        // The bundled index contains raw actor IDs only. New or updated
        // bundles fall back to the same extraction from the local timeline.
        routeCastIndex ??= Newtonsoft.Json.Linq.JObject.Parse(Resources.Load<TextAsset>("Story/scenario-casts").text);
        var pending = new List<Entry>();
        foreach (var e in visible)
        {
            if (routeCasts.ContainsKey(e.StoryId) || !StoryScenarioChapters.Team(e) && e.GalleryFlag != 5 &&
                (e.GalleryFlag != 3 || e.EventCategory != 1 || members.Count == 0)) continue;
            var path = FindStoryResource(e.Key);
            var data = path == null ? null : routeCastIndex[Main.AbList[path].Url];
            if (data != null) routeCasts[e.StoryId] = new StoryScenarioBranches.Cast(data);
            else pending.Add(e);
        }
        return pending;
    }

    private IEnumerator ReadRouteScripts(Button reset, Button focus)
    {
        routeUnavailable = 0;
        routeSummary.text = UiLocalization.T("Reading branches…");
        yield return null;
        StoryScenarioBranches scenario = null;
        if (ScenarioEntry)
        {
            // Inspect only small script bundles. Include the complete sibling sets
            // even when starting part way through a set or playing a short recap.
            var visible = storyVisibleEntries.Where(e => e.ScenarioId == storySelectedEntry.ScenarioId).ToList();
            var members = UmaDatabaseController.Instance.ScenarioMembers(storySelectedEntry.ScenarioId).ToHashSet();
            var pending = IndexScenarioCasts(visible, members);
            if (pending.Count > 0 && Config.Instance.CanDownloadMissingResources)
            {
                var assets = pending.Select(e => FindStoryResource(e.Key)).Where(path => path != null)
                    .Distinct().Select(path => Main.AbList[path]).ToList();
                yield return UmaViewerDownload.DownloadAssets(assets, (done, total, _) =>
                {
                    if (reset && !reset.interactable) routeSummary.text = UiLocalization.T("Fetching scripts") + $"   {done} / {total}";
                });
            }
            double last = Time.realtimeSinceStartupAsDouble;
            for (int i = 0; i < pending.Count; i++)
            {
                var entry = pending[i];
                try
                {
                    string path = FindStoryResource(entry.Key);
                    if (path != null && UmaViewerDownload.IsAssetCached(Main.AbList[path]))
                    {
                        using var resources = new StoryTimelineResources();
                        var timeline = resources.Load<StoryTimelineData>(path);
                        routeCasts[entry.StoryId] = new StoryScenarioBranches.Cast(timeline, StoryScenarioBranches.Tagged(entry));
                    }
                    else ++routeUnavailable;
                }
                catch (Exception error)
                {
                    ++routeUnavailable;
                    Debug.LogWarning("[Story] Cast unavailable for " + entry.Key + ": " + error.Message);
                }
                if (Time.realtimeSinceStartupAsDouble - last < .012) continue;
                routeSummary.text = UiLocalization.T("Reading cast") + $"   {i+1} / {pending.Count}";
                yield return null;
                last = Time.realtimeSinceStartupAsDouble;
            }
            scenario = new StoryScenarioBranches(visible, routeCasts, members, storyTrainees.Keys.ToHashSet());
        }
        var route = StoryRoute(storySelectedEntry, true, storyVisibleEntries).ToList();
        if (storySelectedEntry.VariantGroup > 0 || scenario?.Groups.ContainsKey(storySelectedEntry) == true)
        {
            var earlier = storyVisibleEntries.TakeWhile(item => item != storySelectedEntry)
                .Where(item => StoryRoutePlan.SameVariants(storySelectedEntry, item) ||
                    scenario?.Same(storySelectedEntry, item) == true ||
                    item.ScenarioLiveAfter != null && StoryRoutePlan.SameVariants(storySelectedEntry, item.ScenarioLiveAfter));
            route.InsertRange(0, earlier);
        }
        storyPlan = new StoryRoutePlan(route, true, storyPrerequisites, storyEntryConditions, storySelectedEntry,
            ScenarioEntry ? storyTrainee : 0, scenario);
        routeDefaults = storyPlan.Choices.Copy();
        var entries = storyPlan.Steps.SelectMany(s => s.Options).Where(e => e.StoryId > 0 &&
            (storyPlan.Rules.Count > 0 || e.StoryId is 400002020 or 400002027 or 400002044 or 400002217 or >= 400002219 and <= 400002222 || e.RaceTargets != null ||
                e.RaceEvent && e.VariantGroup != 0 && RaceVariant(e) == null)).ToList();
        if (entries.Count > 0 && Config.Instance.CanDownloadMissingResources)
        {
            var assets = entries.Select(e => FindStoryResource(RouteKey(e))).Where(path => path != null)
                .Distinct().Select(path => Main.AbList[path]).ToList();
            yield return UmaViewerDownload.DownloadAssets(assets, (done, total, _) =>
            {
                if (storyRoutePanel && reset && !reset.interactable) routeSummary.text = UiLocalization.T("Fetching scripts") + $"   {done} / {total}";
            });
        }
        int flags = RouteFlags;
        var recaps = new HashSet<Entry>(storyPlan.Steps.Where(step => step.Options.Count > 1)
            .SelectMany(step => step.Options).Where(e => e.RaceEvent && e.ShortKey != null && RaceVariant(e) == null));
        StoryTranslationCatalog translations = null;
        try
        {
            double slice = Time.realtimeSinceStartupAsDouble;
            for (int i = 0; i < entries.Count; ++i)
            {
                var entry = entries[i];
                string key = RouteKey(entry);
                var cache = RouteCacheKey(entry);
                try
                {
                    if (!routeScripts.TryGetValue(cache, out var script))
                    {
                        string path = FindStoryResource(key);
                        if (path != null && UmaViewerDownload.IsAssetCached(Main.AbList[path]))
                        {
                            using var resources = new StoryTimelineResources();
                            var timeline = resources.Load<StoryTimelineData>(path);
                            if (Config.Instance.Language == Language.Cn) translations ??= new StoryTranslationCatalog();
                            var localization = translations?.Load(path, timeline) ?? StoryTimelineTranslation.Untranslated(timeline);
                            SetStoryCharacter(entry, localization);
                            routeScripts[cache] = script = new StoryRouteScript(timeline, localization, flags);
                            if (entry.RaceEvent && entry.VariantGroup > 0 && entry.ShortKey == null && RaceVariant(entry) == null)
                                raceSummaries[cache] = SummaryLines(timeline, localization).Take(12).ToArray();
                        }
                    }
                    if (script != null) storyPlan.Scripts[entry] = script;
                    else ++routeUnavailable;
                    if (recaps.Contains(entry) && !raceSummaries.ContainsKey(cache))
                    {
                        if (Config.Instance.Language == Language.Cn) translations ??= new StoryTranslationCatalog();
                        ReadRaceSummary(entry, cache, translations);
                    }
                }
                catch (Exception error)
                {
                    ++routeUnavailable;
                    Debug.LogWarning("[Story] Route unavailable for " + key + ": " + error.Message);
                }
                if (Time.realtimeSinceStartupAsDouble - slice < .012) continue;
                routeSummary.text = UiLocalization.T("Reading scripts") + $"   {i+1} / {entries.Count}";
                yield return null;
                slice = Time.realtimeSinceStartupAsDouble;
            }
        }
        finally { translations?.Dispose(); }
        storyPlan.IndexSources();
        routeScan = null;
        reset.interactable = focus.interactable = true;
        DrawRoute(true);
    }

    private void CloseStoryRoute(bool play)
    {
        if (!storyRoutePanel) return;
        if (play && (!routeApply.interactable || storySequenceReleasing || UmaAssetManager.LoadCoroutine != null)) return;
        if (routeScan != null) StopCoroutine(routeScan);
        routeScan = null;
        storyRoutePanel.gameObject.SetActive(false);
        Destroy(storyRoutePanel.gameObject);
        storyRoutePanel = null;
        if (!play)
        {
            storyPlan = singleStoryPlan;
            RefreshStoryEntryAvailability();
        }
        singleStoryPlan = null;
        routeDefaults = null;
        storyEntryPanel.SetActive(true);
        if (play) StartStoryEntry();
    }

    private float RouteWidth => Mathf.Min(routeList.content.rect.width, storyRoutePanel.rect.width - 66) - 40;
    private static string RouteResultName(string value)
    {
        // Use the actual award and prize wording, even for untranslated events.
        var match = Regex.Match(value ?? "", @"(特等奖|[一二三]等奖|参加奖|特賞|[1-3１-３]等賞|参加賞).*?[“『「](.+?)[”』」]");
        return match.Success ? match.Groups[1].Value + "   ·   " + match.Groups[2].Value : value;
    }

    private string RouteRequirement(Entry entry)
    {
        var rules = storyPlan.Rules[entry.StoryId].ToList();
        var visited = new HashSet<int>();
        while (rules.Count == 1)
        {
            var rule = rules[0];
            int prior = (int)rule["prior"], required = StoryEntryConditions.Required(rule);
            if (!visited.Add(prior)) break;
            if (required > 0)
            {
                string[] labels = storyPlan.Sources.TryGetValue(prior, out var source) ? source.Labels :
                    storyPlan.Prior.TryGetValue(prior, out var input) ? input.Labels : null;
                if (labels != null && required <= labels.Length)
                    return RouteResultName(labels[required - 1]);
                break;
            }
            var parent = storyPlan.Rules[prior].ToList();
            if (parent.Count != 0) { rules = parent; continue; }
            var item = storyCatalog.FirstOrDefault(e => e.StoryId == prior);
            if (item != null) return StoryTitle(item);
            break;
        }
        return UiLocalization.T("Prerequisites");
    }

    private static readonly Color32 RouteOn = new Color32(33, 37, 43, 255);
    private static readonly Color32 RouteOff = new Color32(99, 104, 111, 255);

    private void RouteLine(float x, float y, float w, float h, bool active)
    {
        var line = LiveRenderUI.Panel("Route link", routeList.content, Vector2.zero);
        var image = line.GetComponent<Image>();
        image.raycastTarget = false;
        image.color = active ? new Color32(81, 89, 99, 255) : new Color32(177, 180, 186, 255);
        PlaceGachaSetItem(line, x, y, w, h);
    }

    private float RouteCenter => 20 + RouteWidth / 2;

    private void RouteHeading(string label, bool muted = false)
    {
        var text = GachaSetText(label, routeList.content, muted ? 17 : 20);
        text.color = muted ? RouteOff : new Color32(52, 76, 100, 255);
        PlaceGachaSetItem(text.rectTransform, 20, routeY, RouteWidth, 32);
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.resizeTextForBestFit = false;
        text.fontSize = text.resizeTextMaxSize;
        float h = Mathf.Max(32, Mathf.Ceil(text.preferredHeight) + 6);
        text.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, h);
        routeY += h;
    }

    private readonly struct BranchNode
    {
        internal readonly string Label;
        internal readonly bool Active;
        internal readonly Action Choose;
        internal readonly Entry Entry;
        internal BranchNode(string label, bool active, Action choose = null, Entry entry = null)
        {
            Label = label;
            Active = active;
            Choose = choose;
            Entry = entry;
        }
    }

    private RectTransform DrawNode(BranchNode node, float x, float y, float w)
    {
        bool origin = node.Entry == storySelectedEntry;
        string title = origin ? UiLocalization.T("Start") + "  ·  " + node.Label : node.Label;
        var rect = LiveRenderUI.Panel(node.Entry?.Key ?? "Condition", routeList.content, Vector2.zero);
        var bg = rect.GetComponent<Image>();
        bg.raycastTarget = false;
        bg.color = node switch
        {
            { Active: false } => new Color32(193, 197, 202, 255),
            { Entry: { StoryType: 3 or 5 } } => new Color32(205, 234, 255, 255),
            { Entry: { StoryType: 2 or 6 } } => new Color32(255, 217, 233, 255),
            _ => Color.white
        };
        PlaceGachaSetItem(rect, x, y, w, 46);
        Text text;
        RectTransform control;
        if (node.Choose != null)
        {
            var toggle = RouteToggle(rect, title, node.Active, 12, 4, w - 24, on =>
            {
                if (on || node.Active) node.Choose();
                DrawRoute(false);
            });
            control = (RectTransform)toggle.transform;
            text = control.Find("Label").GetComponent<Text>();
            // Let the full label toggle the selection, including wrapped lines.
            text.raycastTarget = true;
        }
        else
        {
            text = GachaSetText(title, rect, 20);
            control = text.rectTransform;
            PlaceGachaSetItem(control, 12, 4, w - 24, 38);
        }
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.resizeTextForBestFit = false;
        text.fontSize = 20;
        text.color = node.Active ? RouteOn : RouteOff;
        float height = Mathf.Max(38, Mathf.Ceil(text.preferredHeight) + 8);
        control.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height + 8);
        if (origin) routeFocus = y;
        return rect;
    }

    // Forks split into columns and converge on the next shared node. Large
    // single-choice sets use parallel rows between the two vertical rails.
    private void DrawBranches(List<BranchNode> nodes)
    {
        int count = nodes.Count;
        if (count == 0) return;
        float mid = RouteCenter;
        bool any = nodes.Any(n => n.Active);
        // Draw the previous exit only once it has a successor.
        if (routeTail is { } previous)
            RouteLine(mid - 2, previous.y, 4, 12, previous.active);
        if (count == 1)
        {
            float w = Mathf.Min(RouteWidth, 830);
            if (routeTail.HasValue) RouteLine(mid - 2, routeY, 4, 10, any);
            routeY += 10;
            routeY += DrawNode(nodes[0], mid - w / 2, routeY, w).rect.height;
        }
        else if (count <= 3 && RouteWidth / count > 275)
        {
            float pitch = (RouteWidth + 16) / count;
            float start = routeY + 16;
            var cards = new RectTransform[count];
            for (int i = 0; i < count; i++)
                cards[i] = DrawNode(nodes[i], 20 + i * pitch, start, pitch - 16);
            float height = cards.Max(r => r.rect.height);
            float end = start + height;
            for (int i = 0; i < count; i++)
            {
                var card = cards[i];
                float cx = card.anchoredPosition.x + card.rect.width / 2;
                bool on = nodes[i].Active;
                RouteLine(cx - 2, routeY + 2, 4, 14, on);
                RouteLine(cx - 2, start + card.rect.height, 4, height - card.rect.height + 12, on);
                if (Mathf.Abs(cx - mid) < 1) continue;
                RouteLine(Mathf.Min(mid, cx), routeY + 2, Mathf.Abs(mid - cx), 4, on);
                RouteLine(Mathf.Min(mid, cx), end + 8, Mathf.Abs(mid - cx), 4, on);
            }
            if (routeTail.HasValue) RouteLine(mid - 2, routeY, 4, 6, any);
            routeY = end + 8;
        }
        else
        {
            float w = Mathf.Min(RouteWidth - 64, 960), left = mid - w / 2, right = left + w;
            RouteLine(left - 22, routeY, w / 2 + 24, 4, any);
            float top = routeY;
            routeY += 12;
            float selectedY = 0;
            foreach (var node in nodes)
            {
                float height = DrawNode(node, left, routeY, w).rect.height;
                if (node.Active) selectedY = routeY + height / 2;
                RouteLine(left - 22, routeY + height / 2 - 2, 22, 4, node.Active);
                RouteLine(right, routeY + height / 2 - 2, 22, 4, node.Active);
                routeY += height + 6;
            }
            RouteLine(left - 22, top, 4, routeY - top - 12, false);
            RouteLine(right + 18, top + 12, 4, routeY - top - 8, false);
            if (any)
            {
                RouteLine(left - 22, top, 4, selectedY - top + 2, true);
                RouteLine(right + 18, selectedY - 2, 4, routeY - selectedY + 2, true);
            }
            RouteLine(mid - 2, routeY, w / 2 + 24, 4, any);
        }
        routeTail = (routeY, any);
        routeY += 12;
    }

    private void FocusRouteStart() => ScrollRoute(routeFocus - 16);

    private void ScrollRoute(float y)
    {
        routeList.StopMovement();
        var content = routeList.content;
        content.anchoredPosition = new Vector2(0, Mathf.Clamp(y, 0,
            Mathf.Max(0, content.rect.height - routeList.viewport.rect.height)));
    }

    private string BranchHeading(StoryRoutePlan.Step step)
    {
        var first = step.First;
        var scenario = storyPlan.Scenario;
        if (scenario?.Partners.ContainsKey(first) == true)
            return UiLocalization.T("Linked character") + "  ·  " +
                (StoryLocalizedTitle(first.Key, first.JapaneseTitle) ?? first.JapaneseTitle).Split('＜', '<')[0];
        if (scenario != null && scenario.Field.TryGetValue(first, out int actor))
            return string.Format(UiLocalization.T("{0} in the race"), StoryCharacterName(actor));
        if (StoryScenarioChapters.Team(first)) return UiLocalization.T("Team members");
        if (first.StoryId == 400002030) return UiLocalization.T("Round 5 result · Team name");
        if (first.StoryId is 400001035 or 400002022 or 400002027)
            return UiLocalization.T("Race version");
        if (first.StoryId == 400013030) return UiLocalization.T("Breeders’ Cup · Team result");
        if (first.RaceAfter != null) return UiLocalization.T("Race field");
        if (first.ScenarioLiveAfter != null) return UiLocalization.T("Live version and ending");
        if (storyPlan.HasDressVariants(step)) return UiLocalization.T("Outfit · Trainee");
        return first.RaceEvent ? RaceHeading(step) : UiLocalization.T("Story versions");
    }

    private string BranchLabel(StoryRoutePlan.Step step, Entry option)
    {
        string title = StoryTitle(option);
        if (option.SourceRow != 0 && option.SourceSlot > 0)
            title += "   ·   " + string.Format(UiLocalization.T("Part {0}"), option.SourceSlot);
        if (step.Options.Count == 1 || option.Category == "Training Scenario" && storyChapters.ContainsKey(option)) return title;
        string outcome = RaceVariant(option);
        if (outcome == null && option.RaceEvent) outcome = DistinctRaceSummary(step, option);
        if (outcome == null && step.Options.Any(e => e != option && StoryTitle(e) == title))
            outcome = ((char)('A' + step.Options.IndexOf(option))).ToString();
        return outcome == null ? title : outcome + "   ·   " + title;
    }

    private void DrawRoute(bool focus)
    {
        storyPlan.Refresh();
        float saved = routeList.content.anchoredPosition.y;
        ClearStoryRows(routeList);
        Canvas.ForceUpdateCanvases();
        routeY = 10;
        routeTail = null;
        routeCount = 0;
        routeFocus = 0;
        foreach (var prior in storyPlan.Prior.Values)
        {
            var entry = storyCatalog.FirstOrDefault(e => e.StoryId == prior.Story);
            RouteHeading(UiLocalization.T("Earlier") + "  ·  " + (entry == null ? prior.Story.ToString() : StoryTitle(entry)));
            ++routeCount;
            var labels = prior.Labels ?? new[] { UiLocalization.T("Skipped"), UiLocalization.T("Occurred") };
            DrawBranches(labels.Select((label, i) => new BranchNode(prior.Result ? RouteResultName(label) : label,
                storyPlan.History(prior.Story) == prior.Values[i], () => storyPlan.Choices.History[prior.Story] = prior.Values[i])).ToList());
        }
        if (storyPlan.PriorTeamName)
        {
            ++routeCount;
            RouteHeading(UiLocalization.T("Earlier · Team name"));
            DrawBranches(storyVisibleEntries.Where(e => e.StoryId is >= 400002031 and <= 400002035).Select(e => {
                int i = e.StoryId - 400002031;
                return new BranchNode(storyChapters[e].Suffix, storyPlan.Choices.TeamName == i, () => storyPlan.Choices.TeamName = i);
            }).ToList());
        }
        int lastActor = 0;
        foreach (var step in storyPlan.Steps)
        {
            var current = step.Selected;
            var first = step.First;
            if (step.ExtraStart == step && step != storyPlan.Steps[0])
            {
                bool enabled = storyPlan.Choices.Extras.Contains(step);
                ++routeCount;
                DrawBranches(new List<BranchNode> { new BranchNode(UiLocalization.T("Include other events in this group (gallery order)"),
                    enabled, () => {
                        if (enabled) storyPlan.Choices.Extras.Remove(step);
                        else storyPlan.Choices.Extras.Add(step);
                    }) });
            }
            if (step.EventActor > 0 && lastActor != step.EventActor && first != storySelectedEntry)
            {
                int actor = step.EventActor;
                bool on = storyPlan.IncludeEvent(step);
                ++routeCount;
                DrawBranches(new List<BranchNode> { new BranchNode(StoryCharacterName(actor) + " · " + UiLocalization.T("Include character events (gallery order)"),
                    on, () => storyPlan.Choices.Events[actor] = !on) });
            }
            lastActor = step.EventActor;
            if (step.Optional)
            {
                ++routeCount;
                DrawOptionalEpisode(step);
            }
            else
            {
                bool grouped = step.Options.Count > 1;
                bool conditional = step.Options.Any(e => storyPlan.Rules.Contains(e.StoryId));
                if (grouped)
                {
                    if (!step.Hidden && !step.Linked) ++routeCount;
                    RouteHeading(BranchHeading(step) + (step.Linked ? " · " + UiLocalization.T("Linked") : ""), step.Hidden);
                }
                else if (conditional) RouteHeading(UiLocalization.T("Requires") + "  ·  " + RouteRequirement(first));
                var nodes = new List<BranchNode>();
                foreach (var item in step.Options)
                {
                    string title = BranchLabel(step, item);
                    bool unresolved = storyPlan.Unresolved(item);
                    if (unresolved) title += "  ·  " + UiLocalization.T("History unknown");
                    Action choose = !step.Hidden && !unresolved && storyPlan.ScenarioAllows(item) && (grouped || conditional)
                        ? () => storyPlan.Require(item) : null;
                    nodes.Add(new BranchNode(title, item == current, choose, item));
                }
                DrawBranches(nodes);
            }
            if (current == null) continue;
            if (current.StoryType == 6 && current.ScenarioLiveAfter == null)
            {
                var cast = CreateGachaSetButton("Characters", routeList.content, () => BeginStoryLiveSelection(current));
                SetGachaSetLabel(cast.transform, UiLocalization.T("Live cast"));
                PlaceGachaSetItem((RectTransform)cast.transform, RouteCenter - 112, routeY, 224, 44);
                routeY += 54;
            }
            if (!storyPlan.Scripts.TryGetValue(current, out var script)) continue;
            var reachable = script.Reachable(fork => storyPlan.Pick(current, fork));
            var forks = script.Forks.Where(fork => reachable.Contains(fork) && storyPlan.ChangesRoute(current, fork) &&
                storyPlan.Pick(current, fork).HasValue && !(fork.Result && storyPlan.Roots[current].HasValue))
                .Select(fork => fork.Selection).Distinct();
            foreach (var fork in forks)
            {
                ++routeCount;
                int? pick = storyPlan.Pick(current, fork);
                var results = RaceResults(current, fork);
                if (results != null) RouteHeading(ScenarioRaceHeading(current));
                else if (!string.IsNullOrWhiteSpace(fork.Prompt)) RouteHeading(fork.Prompt, true);
                var nodes = new List<BranchNode>();
                for (int i = 0; i < fork.Labels.Length; ++i)
                {
                    int option = i;
                    string label = results != null ? results[i] : fork.Result ? RouteResultName(fork.Labels[i]) : fork.Labels[i];
                    if (string.IsNullOrWhiteSpace(label) || results == null && fork.Labels.Count(text => text == label) > 1)
                        label = (char)('A' + i) + "  " + label;
                    nodes.Add(new BranchNode(label, pick == i, () => storyPlan.SetPick(current, fork, option)));
                }
                DrawBranches(nodes);
            }
        }
        routeList.content.sizeDelta = new Vector2(0, routeY + 12);
        Canvas.ForceUpdateCanvases();
        if (focus) FocusRouteStart();
        else ScrollRoute(saved);
        RefreshRouteAvailability();
    }

    private void RefreshRouteAvailability()
    {
        RefreshStoryEntryAvailability();
        routeApply.interactable = storyEntryPlay.interactable;
        int count = storyPlan.Playlist.Count();
        routeSummary.text = string.Format(UiLocalization.T("{0} parts  ·  {1} conditions"), count, routeCount);
        if (!routeApply.interactable) routeSummary.text += "   ·   " + storyEntryStatus.text;
        else if (routeUnavailable > 0 || storyPlan.Missing.Count > 0)
            routeSummary.text += "  ·  " + UiLocalization.T("Some scripts unavailable");
    }
}
