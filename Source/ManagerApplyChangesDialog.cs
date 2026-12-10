using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace Lilly.IntegratedModManager
{
    internal sealed class ManagerApplyChangesDialog : Window
    {
        internal sealed class TagMetadata
        {
            internal readonly string Name;
            internal readonly string ColorHex;

            internal TagMetadata(string name, string colorHex)
            {
                Name = name;
                ColorHex = colorHex;
            }
        }

        internal sealed class ModMetadata
        {
            internal readonly string CategoryLabel;
            internal readonly string CategoryColorHex;
            internal readonly List<TagMetadata> Tags = new List<TagMetadata>();

            internal ModMetadata(string categoryLabel, string categoryColorHex)
            {
                CategoryLabel = categoryLabel;
                CategoryColorHex = categoryColorHex;
            }
        }

        internal sealed class ComparisonData
        {
            internal readonly List<string> PackageIds;
            internal readonly Dictionary<string, ModMetadata> Metadata;

            internal ComparisonData(
                IList<string> packageIds,
                Dictionary<string, ModMetadata> metadata)
            {
                PackageIds = CopyIds(packageIds);
                Metadata = metadata ?? new Dictionary<string, ModMetadata>(
                    StringComparer.OrdinalIgnoreCase);
            }
        }

        internal sealed class IssueNavigationData
        {
            internal readonly List<string>[] PackageIds;
            internal readonly int[] Counts;

            internal IssueNavigationData(
                IList<string> requiredIds, int requiredCount,
                IList<string> conflictIds, int conflictCount,
                IList<string> loadOrderIds, int loadOrderCount,
                IList<string> versionIds, int versionCount)
            {
                PackageIds = new[]
                {
                    CopyIds(requiredIds), CopyIds(conflictIds),
                    CopyIds(loadOrderIds), CopyIds(versionIds)
                };
                Counts = new[] { requiredCount, conflictCount, loadOrderCount, versionCount };
            }
        }

        private const float RowHeight = 27f;
        private readonly List<string> beforeIds;
        private readonly List<string> afterIds;
        private readonly Func<string, string> getDisplayName;
        private readonly IDictionary<string, ModMetadata> beforeMetadata;
        private readonly IDictionary<string, ModMetadata> afterMetadata;
        private readonly Action cancelChanges;
        private readonly Action<bool> applyChanges;
        private readonly Action loadSelection;
        private readonly Dictionary<string, int> beforePositions;
        private readonly Dictionary<string, int> afterPositions;
        private readonly HashSet<string> movedIds;
        private readonly HashSet<string> addedIds;
        private readonly HashSet<string> removedIds;
        private readonly int addedCount;
        private readonly int removedCount;
        private readonly IssueNavigationData issueNavigationData;
        private readonly int[] issueNavigationPositions = { -1, -1, -1, -1 };
        private readonly float[] scrollViewportHeights = new float[2];
        private string selectedIssuePackageId;
        private int selectedIssueScrollIndex = 1;
        private readonly Vector2[] scroll = new Vector2[2];

        public override Vector2 InitialSize
        {
            get
            {
                return new Vector2(
                    Mathf.Clamp(UI.screenWidth - 80f, 680f, 1240f),
                    Mathf.Clamp(UI.screenHeight - 80f, 500f, 760f));
            }
        }

        internal ManagerApplyChangesDialog(
            IList<string> beforePackageIds,
            IList<string> afterPackageIds,
            Func<string, string> getDisplayName,
            IDictionary<string, ModMetadata> beforeMetadata,
            IDictionary<string, ModMetadata> afterMetadata,
            Action cancelChanges,
            Action<bool> applyChanges,
            IssueNavigationData issueNavigationData = null)
            : this(beforePackageIds, afterPackageIds, getDisplayName,
                beforeMetadata, afterMetadata, cancelChanges, applyChanges, null,
                issueNavigationData)
        {
        }

        internal ManagerApplyChangesDialog(
            IList<string> beforePackageIds,
            IList<string> afterPackageIds,
            Func<string, string> getDisplayName,
            IDictionary<string, ModMetadata> beforeMetadata,
            IDictionary<string, ModMetadata> afterMetadata,
            Action cancelChanges,
            Action loadSelection)
            : this(beforePackageIds, afterPackageIds, getDisplayName,
                beforeMetadata, afterMetadata, cancelChanges, null, loadSelection, null)
        {
        }

        private ManagerApplyChangesDialog(
            IList<string> beforePackageIds,
            IList<string> afterPackageIds,
            Func<string, string> getDisplayName,
            IDictionary<string, ModMetadata> beforeMetadata,
            IDictionary<string, ModMetadata> afterMetadata,
            Action cancelChanges,
            Action<bool> applyChanges,
            Action loadSelection,
            IssueNavigationData issueNavigationData)
        {
            beforeIds = CopyIds(beforePackageIds);
            afterIds = CopyIds(afterPackageIds);
            this.getDisplayName = getDisplayName;
            this.beforeMetadata = beforeMetadata;
            this.afterMetadata = afterMetadata;
            this.cancelChanges = cancelChanges;
            this.applyChanges = applyChanges;
            this.loadSelection = loadSelection;
            this.issueNavigationData = issueNavigationData;

            // 실제 목록 인덱스를 보관해 반대편 모드로 스크롤할 때 사용한다.
            beforePositions = BuildPositions(beforeIds);
            afterPositions = BuildPositions(afterIds);

            HashSet<string> beforeIdSet =
                new HashSet<string>(beforeIds, StringComparer.OrdinalIgnoreCase);
            HashSet<string> afterIdSet =
                new HashSet<string>(afterIds, StringComparer.OrdinalIgnoreCase);
            movedIds = FindMovedIdsByLIS(beforeIds, afterIds, beforePositions);
            addedIds = new HashSet<string>(
                afterIds.Where(id => !beforeIdSet.Contains(id)),
                StringComparer.OrdinalIgnoreCase);
            removedIds = new HashSet<string>(
                beforeIds.Where(id => !afterIdSet.Contains(id)),
                StringComparer.OrdinalIgnoreCase);

            // 추가/제거 개수와 행 강조는 양쪽 원본 목록의 실제 포함 여부를 기준으로 한다.
            addedCount = addedIds.Count;
            removedCount = removedIds.Count;
            doCloseX = true;
            closeOnAccept = false;
            closeOnCancel = true;
            absorbInputAroundWindow = true;
        }

        public override void DoWindowContents(Rect rect)
        {
            GameFont oldFont = Text.Font;
            TextAnchor oldAnchor = Text.Anchor;
            try
            {
                Text.Font = GameFont.Medium;
                Text.Anchor = TextAnchor.MiddleLeft;
                float titleWidth = issueNavigationData == null
                    ? rect.width - 34f
                    : Mathf.Min(270f, rect.width * 0.30f);
                Widgets.Label(new Rect(0f, 0f, titleWidth, 30f),
                    ManagerTranslation.Get("LMM_0213"));
                if (issueNavigationData != null)
                    DrawIssueNavigationButtons(rect.width, titleWidth + 8f);

                Text.Font = GameFont.Small;
                Widgets.Label(new Rect(0f, 32f, rect.width, 24f),
                    string.Format(ManagerTranslation.Get("LMM_0216"),
                        addedCount, removedCount, movedIds.Count));

                DrawNavigationButtons(rect.width);

                const float gap = 12f;
                const float top = 100f;
                const float footer = 70f;
                float width = (rect.width - gap) * 0.5f;
                float height = Mathf.Max(100f, rect.height - top - footer);
                DrawColumn(new Rect(0f, top, width, height), "LMM_0214",
                    beforeIds, afterPositions, beforeMetadata, 0);
                DrawColumn(new Rect(width + gap, top, width, height), "LMM_0215",
                    afterIds, beforePositions, afterMetadata, 1);

                Text.Font = GameFont.Tiny;
                Rect legend = new Rect(0f, rect.height - 66f, rect.width, 22f);
                Color oldColor = GUI.color;
                GUI.color = new Color(1f, 0.58f, 0.16f, 1f);
                Widgets.Label(legend, ManagerTranslation.Get("LMM_0217"));
                GUI.color = oldColor;

                Text.Font = GameFont.Small;
                if (loadSelection != null)
                {
                    float loadButtonGap = 8f;
                    float loadButtonWidth = (rect.width - loadButtonGap) * 0.5f;
                    float loadButtonY = rect.height - 36f;

                    if (Widgets.ButtonText(
                        new Rect(0f, loadButtonY, loadButtonWidth, 30f),
                        ManagerTranslation.Get("LMM_0223")))
                    {
                        Close();
                        return;
                    }

                    if (Widgets.ButtonText(
                        new Rect(loadButtonWidth + loadButtonGap, loadButtonY, loadButtonWidth, 30f),
                        ManagerTranslation.Get("LMM_0123")))
                    {
                        Close();
                        loadSelection();
                        return;
                    }

                    return;
                }

                float buttonGap = 8f;
                float buttonWidth = (rect.width - buttonGap * 3f) * 0.25f;
                float x = 0f;
                float y = rect.height - 36f;

                if (Widgets.ButtonText(new Rect(x, y, buttonWidth, 30f), ManagerTranslation.Get("LMM_0220")))
                {
                    Close();
                    return;
                }
                x += buttonWidth + buttonGap;
                if (Widgets.ButtonText(new Rect(x, y, buttonWidth, 30f), ManagerTranslation.Get("LMM_0219")))
                {
                    Close();
                    if (cancelChanges != null)
                        cancelChanges();
                    return;
                }
                x += buttonWidth + buttonGap;
                if (Widgets.ButtonText(new Rect(x, y, buttonWidth, 30f), ManagerTranslation.Get("LMM_0222")))
                {
                    Close();
                    if (applyChanges != null)
                        applyChanges(false);
                    return;
                }
                x += buttonWidth + buttonGap;
                if (Widgets.ButtonText(new Rect(x, y, buttonWidth, 30f), ManagerTranslation.Get("LMM_0221")))
                {
                    Close();
                    if (applyChanges != null)
                        applyChanges(true);
                    return;
                }
            }
            finally
            {
                Text.Font = oldFont;
                Text.Anchor = oldAnchor;
            }
        }

        private void DrawIssueNavigationButtons(float width, float startX)
        {
            string[] labels = { "필수 누락", "충돌", "로드 순서", "버전 불일치" };
            Color[] colors =
            {
                new Color(1f, 0.28f, 0.28f, 1f),
                new Color(1f, 0.415f, 0.26f, 1f),
                new Color(1f, 0.55f, 0.24f, 1f),
                new Color(1f, 0.685f, 0.22f, 1f)
            };
            const float gap = 4f;
            float availableWidth = Mathf.Max(100f, width - startX - 34f);
            float buttonWidth = (availableWidth - gap * 3f) / 4f;
            GameFont oldFont = Text.Font;
            TextAnchor oldAnchor = Text.Anchor;
            Color oldColor = GUI.color;
            try
            {
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleCenter;

                for (int i = 0; i < labels.Length; i++)
                {
                    Rect buttonRect = new Rect(startX + i * (buttonWidth + gap),
                        0f, buttonWidth, 30f);
                    bool previousEnabled = GUI.enabled;
                    bool buttonEnabled = previousEnabled &&
                        issueNavigationData.Counts[i] > 0 &&
                        issueNavigationData.PackageIds[i].Count > 0;
                    Color accentColor = colors[i];
                    Color backgroundColor = buttonEnabled
                        ? new Color(
                            accentColor.r * 0.30f,
                            accentColor.g * 0.30f,
                            accentColor.b * 0.30f,
                            1f)
                        : new Color(0.15f, 0.15f, 0.15f, 1f);

                    // 메인 화면 상단 오류 버튼과 같은 어두운 배경/밝은 글자 대비를 사용한다.
                    GUI.color = Color.white;
                    Widgets.DrawBoxSolid(buttonRect, backgroundColor);
                    if (buttonEnabled)
                        Widgets.DrawHighlightIfMouseover(buttonRect);
                    Widgets.DrawBox(buttonRect);

                    GUI.enabled = buttonEnabled;
                    bool clicked = Widgets.ButtonInvisible(buttonRect);
                    GUI.enabled = previousEnabled;

                    GUI.color = buttonEnabled
                        ? Color.white
                        : new Color(0.55f, 0.55f, 0.55f, 1f);
                    Widgets.Label(buttonRect,
                        labels[i] + " " + issueNavigationData.Counts[i]);

                    if (clicked)
                        NavigateToIssue(i);
                }
            }
            finally
            {
                GUI.enabled = true;
                GUI.color = oldColor;
                Text.Font = oldFont;
                Text.Anchor = oldAnchor;
            }
        }

        private void NavigateToIssue(int issueType)
        {
            if (issueNavigationData == null || issueType < 0 ||
                issueType >= issueNavigationData.PackageIds.Length)
                return;

            List<string> targets = issueNavigationData.PackageIds[issueType];
            if (targets == null || targets.Count == 0)
                return;

            int target = -1;
            int scrollIndex = 1;
            for (int offset = 1; offset <= targets.Count; offset++)
            {
                int candidate = (issueNavigationPositions[issueType] + offset) % targets.Count;
                string packageId = targets[candidate];
                if (afterPositions.ContainsKey(packageId))
                {
                    target = candidate;
                    scrollIndex = 1;
                    break;
                }
                if (beforePositions.ContainsKey(packageId))
                {
                    target = candidate;
                    scrollIndex = 0;
                    break;
                }
            }
            if (target < 0)
                return;

            issueNavigationPositions[issueType] = target;
            string packageIdToSelect = targets[target];
            selectedIssuePackageId = packageIdToSelect;
            selectedIssueScrollIndex = scrollIndex;
            int rowIndex = scrollIndex == 1
                ? afterPositions[packageIdToSelect]
                : beforePositions[packageIdToSelect];
            float viewportHeight = scrollViewportHeights[scrollIndex];
            if (viewportHeight <= 0f)
                viewportHeight = Mathf.Max(40f,
                    (InitialSize.y - 100f - 70f) * 0.5f - 36f);
            int rowCount = scrollIndex == 1 ? afterIds.Count : beforeIds.Count;
            float contentHeight = Mathf.Max(viewportHeight, rowCount * RowHeight);
            float maxScroll = Mathf.Max(0f, contentHeight - viewportHeight);
            Vector2 position = scroll[scrollIndex];
            position.y = Mathf.Clamp(
                rowIndex * RowHeight - (viewportHeight - RowHeight) * 0.5f,
                0f, maxScroll);
            scroll[scrollIndex] = position;
        }

                private void DrawNavigationButtons(float width)
        {
            const float gap = 4f;
            const float y = 58f;
            float buttonWidth = (width - gap * 7f) / 8f;
            float x = 0f;

            DrawNavigationButton(ref x, buttonWidth, gap, y, "이전 차이", -1);
            DrawNavigationButton(ref x, buttonWidth, gap, y, "다음 차이", 0);
            DrawNavigationButton(ref x, buttonWidth, gap, y, "이전 추가", -2);
            DrawNavigationButton(ref x, buttonWidth, gap, y, "다음 추가", 1);
            DrawNavigationButton(ref x, buttonWidth, gap, y, "이전 삭제", -3);
            DrawNavigationButton(ref x, buttonWidth, gap, y, "다음 삭제", 2);
            DrawNavigationButton(ref x, buttonWidth, gap, y, "이전 순서 차이", -4);
            DrawNavigationButton(ref x, buttonWidth, gap, y, "다음 순서 차이", 3);
        }

        private void DrawNavigationButton(
            ref float x, float width, float gap, float y, string label, int kind)
        {
            if (Widgets.ButtonText(new Rect(x, y, width, 28f), label))
                NavigateToDifference(kind);
            x += width + gap;
        }

        private void NavigateToDifference(int kind)
        {
            bool previous = kind < 0;
            int category = previous ? -kind - 1 : kind;
            if (category < 0 || category > 3)
                return;

            IList<string> ids = category == 2 ? beforeIds : afterIds;
            HashSet<string> targets = category == 1 ? addedIds
                : category == 2 ? removedIds
                : category == 3 ? movedIds
                : new HashSet<string>(addedIds.Concat(removedIds).Concat(movedIds),
                    StringComparer.OrdinalIgnoreCase);
            if (targets.Count == 0 || ids.Count == 0)
                return;

            int scrollIndex = category == 2 ? 0 : 1;
            float viewportHeight = Mathf.Max(40f, (InitialSize.y - 100f - 70f) * 0.5f - 36f);
            float currentScroll = scroll[scrollIndex].y;

            // 탐색 커서를 별도로 저장하지 않고 현재 스크롤 위치에서 시작한다.
            // 사용자가 목록을 직접 스크롤한 뒤에도 이전/다음 탐색이 화면 위치를 따른다.
            int anchorIndex = Mathf.Clamp(
                Mathf.FloorToInt((currentScroll + viewportHeight * 0.5f) / RowHeight),
                0, ids.Count - 1);
            int target = -1;

            if (previous)
            {
                for (int i = anchorIndex - 1; i >= 0; i--)
                    if (targets.Contains(ids[i])) { target = i; break; }
                if (target < 0)
                    for (int i = ids.Count - 1; i > anchorIndex; i--)
                        if (targets.Contains(ids[i])) { target = i; break; }
            }
            else
            {
                for (int i = anchorIndex + 1; i < ids.Count; i++)
                    if (targets.Contains(ids[i])) { target = i; break; }
                if (target < 0)
                    for (int i = 0; i < anchorIndex; i++)
                        if (targets.Contains(ids[i])) { target = i; break; }
            }

            if (target < 0)
                return;

            string targetPackageId = ids[target];
            SetScrollToRow(scrollIndex, target, viewportHeight);

            // 차이 탐색으로 오른쪽 목록을 이동하면 동일 PackageId가 있는 왼쪽 행도 함께 표시한다.
            // 추가/삭제 항목처럼 반대편에 존재하지 않는 모드는 기존 한쪽 스크롤만 유지한다.
            int counterpartIndex;
            int counterpartScrollIndex = scrollIndex == 1 ? 0 : 1;
            Dictionary<string, int> counterpartPositions =
                scrollIndex == 1 ? beforePositions : afterPositions;
            if (counterpartPositions.TryGetValue(targetPackageId, out counterpartIndex))
            {
                float counterpartViewportHeight = scrollViewportHeights[counterpartScrollIndex];
                if (counterpartViewportHeight <= 0f)
                    counterpartViewportHeight = viewportHeight;
                SetScrollToRow(
                    counterpartScrollIndex, counterpartIndex, counterpartViewportHeight);
            }
            else if (category == 2 && afterIds.Count > 0)
            {
                // 제거된 모드는 적용 후 목록에 없으므로, 적용 전 목록에서 가장 가까운
                // 공통 모드를 찾아 오른쪽 목록도 해당 위치로 이동한다.
                bool foundCounterpart = false;
                for (int distance = 1; distance < beforeIds.Count; distance++)
                {
                    int previousIndex = target - distance;
                    if (previousIndex >= 0 &&
                        afterPositions.TryGetValue(beforeIds[previousIndex], out counterpartIndex))
                    {
                        foundCounterpart = true;
                        break;
                    }

                    int nextIndex = target + distance;
                    if (nextIndex < beforeIds.Count &&
                        afterPositions.TryGetValue(beforeIds[nextIndex], out counterpartIndex))
                    {
                        foundCounterpart = true;
                        break;
                    }
                }

                // 목록 전체가 교체되어 공통 모드가 없으면 같은 행番号に近い位置へ移動する。
                if (!foundCounterpart)
                    counterpartIndex = Mathf.Clamp(target, 0, afterIds.Count - 1);

                float counterpartViewportHeight = scrollViewportHeights[counterpartScrollIndex];
                if (counterpartViewportHeight <= 0f)
                    counterpartViewportHeight = viewportHeight;
                SetScrollToRow(
                    counterpartScrollIndex, counterpartIndex, counterpartViewportHeight);
            }
        }

        private void SetScrollToRow(int scrollIndex, int rowIndex, float viewportHeight)
        {
            int rowCount = scrollIndex == 0 ? beforeIds.Count : afterIds.Count;
            float contentHeight = Mathf.Max(viewportHeight, rowCount * RowHeight);
            float maxScroll = Mathf.Max(0f, contentHeight - viewportHeight);
            Vector2 position = scroll[scrollIndex];
            position.y = Mathf.Clamp(
                rowIndex * RowHeight - (viewportHeight - RowHeight) * 0.5f,
                0f, maxScroll);
            scroll[scrollIndex] = position;
        }

        private void DrawColumn(
            Rect rect,
            string headingKey,
            IList<string> ids,
            Dictionary<string, int> otherPositions,
            IDictionary<string, ModMetadata> metadataByPackageId,
            int scrollIndex)
        {
            Widgets.DrawBoxSolid(rect, new Color(0.065f, 0.065f, 0.065f, 1f));
            Widgets.DrawBox(rect);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(new Rect(rect.x + 8f, rect.y + 2f, rect.width - 16f, 28f),
                string.Format(ManagerTranslation.Get(headingKey), ids.Count));

            Rect viewport = new Rect(rect.x + 4f, rect.y + 32f, rect.width - 8f,
                Mathf.Max(40f, rect.height - 36f));
            scrollViewportHeights[scrollIndex] = viewport.height;
            IList<string> otherIds = scrollIndex == 0 ? afterIds : beforeIds;
            int otherScrollIndex = scrollIndex == 0 ? 1 : 0;
            float contentHeight = Mathf.Max(viewport.height, ids.Count * RowHeight);
            float barWidth = contentHeight > viewport.height
                ? ManagerUiMetrics.VerticalScrollbarWidth : 0f;
            Rect view = new Rect(0f, 0f, Mathf.Max(0f, viewport.width - barWidth), contentHeight);
            Widgets.BeginScrollView(viewport, ref scroll[scrollIndex], view);

            if (ids.Count == 0)
            {
                Widgets.Label(new Rect(8f, 4f, Mathf.Max(40f, view.width - 16f), 24f),
                    ManagerTranslation.Get("LMM_0218"));
            }
            else
            {
                for (int i = 0; i < ids.Count; i++)
                {
                    string id = ids[i];
                    Rect row = new Rect(0f, i * RowHeight, view.width, RowHeight);
                    Widgets.DrawBoxSolid(row, i % 2 == 0
                        ? new Color(0.09f, 0.09f, 0.09f, 1f)
                        : new Color(0.13f, 0.13f, 0.13f, 1f));

                    Color? highlightColor = null;
                    if (movedIds.Contains(id) && otherPositions.ContainsKey(id))
                    {
                        // LIS에 포함되지 않은 최소 이동 모드.
                        highlightColor = new Color(1f, 0.58f, 0.16f, 1f);
                    }
                    else if (scrollIndex == 0 && removedIds.Contains(id))
                    {
                        // 적용 전 목록에만 남아 있는 모드: 적용 후 제거.
                        highlightColor = new Color(1f, 0.30f, 0.30f, 1f);
                    }
                    else if (scrollIndex == 1 && addedIds.Contains(id))
                    {
                        // 적용 후 목록에만 존재하는 모드: 새로 추가.
                        highlightColor = new Color(0.30f, 0.85f, 0.38f, 1f);
                    }

                    if (highlightColor.HasValue)
                    {
                        Color oldColor = GUI.color;
                        GUI.color = highlightColor.Value;
                        Widgets.DrawBox(row.ContractedBy(1f), 2);
                        GUI.color = oldColor;
                    }
                    if (scrollIndex == selectedIssueScrollIndex &&
                        string.Equals(id, selectedIssuePackageId,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        Color oldColor = GUI.color;
                        GUI.color = new Color(0.25f, 0.9f, 0.45f, 1f);
                        Widgets.DrawBox(row.ContractedBy(1f), 2);
                        GUI.color = oldColor;
                    }

                    Text.Font = GameFont.Tiny;
                    Widgets.Label(new Rect(row.x + 6f, row.y + 2f, 30f, RowHeight - 4f),
                        (i + 1).ToString());

                    ModMetadata metadata = null;
                    if (metadataByPackageId != null)
                        metadataByPackageId.TryGetValue(id, out metadata);

                    float categoryWidth = metadata != null &&
                        !string.IsNullOrEmpty(metadata.CategoryLabel)
                            ? Mathf.Clamp(view.width * 0.19f, 76f, 104f)
                            : 0f;
                    float tagsWidth = metadata != null && metadata.Tags.Count > 0
                        ? Mathf.Clamp(view.width * 0.29f, 90f, 148f)
                        : 0f;

                    float categoryX = row.x + 40f;
                    if (categoryWidth > 0f)
                        DrawCategoryChip(
                            new Rect(categoryX, row.y + 3f, categoryWidth, 21f), metadata);

                    float nameX = categoryX + categoryWidth +
                        (categoryWidth > 0f ? 6f : 0f);
                    float tagsX = row.xMax - tagsWidth - 6f;
                    if (tagsWidth > 0f)
                        DrawTagChips(
                            new Rect(tagsX, row.y + 3f, tagsWidth, 21f), metadata.Tags);

                    Text.Font = GameFont.Small;
                    string name = getDisplayName == null ? id : getDisplayName(id);
                    float nameRight = tagsWidth > 0f ? tagsX - 5f : row.xMax - 6f;
                    Widgets.Label(new Rect(nameX, row.y + 2f,
                        Mathf.Max(30f, nameRight - nameX), RowHeight - 4f),
                        string.IsNullOrEmpty(name) ? id : name);

                    // 모드를 클릭하면 반대편 목록의 같은 모드가 보이도록 스크롤한다.
                    if (Widgets.ButtonInvisible(row))
                    {
                        int otherIndex;
                        if (otherPositions.TryGetValue(id, out otherIndex))
                        {
                            float otherContentHeight =
                                Mathf.Max(viewport.height, otherIds.Count * RowHeight);
                            float maxScroll = Mathf.Max(0f,
                                otherContentHeight - viewport.height);
                            float targetScroll = otherIndex * RowHeight -
                                (viewport.height - RowHeight) * 0.5f;
                            Vector2 otherScroll = scroll[otherScrollIndex];
                            otherScroll.y = Mathf.Clamp(targetScroll, 0f, maxScroll);
                            scroll[otherScrollIndex] = otherScroll;
                        }
                    }
                }
            }

            Widgets.EndScrollView();
        }

        private static void DrawCategoryChip(Rect rect, ModMetadata metadata)
        {
            if (metadata == null || string.IsNullOrEmpty(metadata.CategoryLabel))
                return;

            Color oldColor = GUI.color;
            GameFont oldFont = Text.Font;
            TextAnchor oldAnchor = Text.Anchor;
            Widgets.DrawBoxSolid(rect, ManagerTagColors.Background(metadata.CategoryColorHex));
            GUI.color = ManagerTagColors.Foreground(metadata.CategoryColorHex);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(rect.ContractedBy(2f), metadata.CategoryLabel);
            GUI.color = oldColor;
            Text.Font = oldFont;
            Text.Anchor = oldAnchor;
            TooltipHandler.TipRegion(rect, metadata.CategoryLabel);
        }

        private static void DrawTagChips(Rect rect, IList<TagMetadata> tags)
        {
            if (tags == null || tags.Count == 0 || rect.width <= 0f)
                return;

            Color oldColor = GUI.color;
            GameFont oldFont = Text.Font;
            TextAnchor oldAnchor = Text.Anchor;
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;

            float x = rect.x;
            for (int i = 0; i < tags.Count; i++)
            {
                TagMetadata tag = tags[i];
                if (tag == null || string.IsNullOrEmpty(tag.Name))
                    continue;

                float chipWidth = Mathf.Clamp(Text.CalcSize(tag.Name).x + 10f, 28f, 74f);
                if (x + chipWidth > rect.xMax)
                {
                    int hiddenCount = tags.Count - i;
                    float overflowWidth = Mathf.Min(34f, rect.xMax - x);
                    if (overflowWidth >= 24f)
                    {
                        Rect moreRect = new Rect(x, rect.y, overflowWidth, rect.height);
                        Widgets.DrawBoxSolid(moreRect, new Color(0.22f, 0.22f, 0.22f, 1f));
                        GUI.color = Color.white;
                        Widgets.Label(moreRect, "+" + hiddenCount);
                        GUI.color = oldColor;
                    }
                    break;
                }

                Rect chipRect = new Rect(x, rect.y, chipWidth, rect.height);
                Widgets.DrawBoxSolid(chipRect, ManagerTagColors.Background(tag.ColorHex));
                GUI.color = ManagerTagColors.Foreground(tag.ColorHex);
                Widgets.Label(chipRect.ContractedBy(2f), tag.Name);
                GUI.color = oldColor;
                x += chipWidth + 3f;
            }

            GUI.color = oldColor;
            Text.Font = oldFont;
            Text.Anchor = oldAnchor;
            TooltipHandler.TipRegion(rect,
                string.Join(", ", tags.Where(tag => tag != null)
                    .Select(tag => tag.Name).ToArray()));
        }

        private static HashSet<string> FindMovedIdsByLIS(
            IList<string> beforeIds,
            IList<string> afterIds,
            IDictionary<string, int> beforePositions)
        {
            HashSet<string> moved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (beforeIds == null || afterIds == null || beforePositions == null)
                return moved;

            // 적용 후 순서대로, 적용 전 공통 모드들의 인덱스 수열을 만든다.
            List<string> commonIdsInAfterOrder = new List<string>();
            List<int> beforeIndexSequence = new List<int>();
            for (int i = 0; i < afterIds.Count; i++)
            {
                string packageId = afterIds[i];
                int beforeIndex;
                if (packageId.NullOrEmpty() ||
                    !beforePositions.TryGetValue(packageId, out beforeIndex))
                    continue;

                commonIdsInAfterOrder.Add(packageId);
                beforeIndexSequence.Add(beforeIndex);
            }

            int count = beforeIndexSequence.Count;
            if (count <= 1)
                return moved;

            // O(n log n) patience/LIS 알고리즘. 이전 인덱스가 증가하는
            // 가장 긴 부분 수열에 포함된 모드들은 상대 순서를 유지한 것으로 본다.
            List<int> tailSequenceIndices = new List<int>();
            int[] previousSequenceIndex = new int[count];
            for (int i = 0; i < count; i++)
            {
                int low = 0;
                int high = tailSequenceIndices.Count;
                while (low < high)
                {
                    int middle = low + (high - low) / 2;
                    if (beforeIndexSequence[tailSequenceIndices[middle]] <
                        beforeIndexSequence[i])
                        low = middle + 1;
                    else
                        high = middle;
                }

                previousSequenceIndex[i] = low > 0
                    ? tailSequenceIndices[low - 1]
                    : -1;

                if (low == tailSequenceIndices.Count)
                    tailSequenceIndices.Add(i);
                else
                    tailSequenceIndices[low] = i;
            }

            HashSet<string> unchangedIds =
                new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int sequenceIndex = tailSequenceIndices[tailSequenceIndices.Count - 1];
            while (sequenceIndex >= 0)
            {
                unchangedIds.Add(commonIdsInAfterOrder[sequenceIndex]);
                sequenceIndex = previousSequenceIndex[sequenceIndex];
            }

            // LIS에서 제외된 공통 모드만 최소 이동 집합으로 표시한다.
            for (int i = 0; i < commonIdsInAfterOrder.Count; i++)
            {
                string packageId = commonIdsInAfterOrder[i];
                if (!unchangedIds.Contains(packageId))
                    moved.Add(packageId);
            }

            return moved;
        }

        private static List<string> CopyIds(IList<string> source)
        {
            return source == null ? new List<string>()
                : source.Where(id => !string.IsNullOrEmpty(id)).ToList();
        }

        private static Dictionary<string, int> BuildPositions(IList<string> ids)
        {
            Dictionary<string, int> result =
                new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < ids.Count; i++)
                if (!result.ContainsKey(ids[i]))
                    result.Add(ids[i], i);
            return result;
        }
    }
}
