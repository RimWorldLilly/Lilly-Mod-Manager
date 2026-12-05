using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Lilly.IntegratedModManager
{
    internal sealed class ManagerPresetLoadDialog : Window
    {
        private const float RowHeight = 38f;
        private readonly IList<ManagerPresetData> presets;
        private readonly List<FileInfo> vanillaLists;
        private readonly Action<ManagerPresetData> onLoad;
        private readonly Action<ManagerPresetData> onDelete;
        private readonly Action<IList<string>> onImportVanillaList;
        private readonly Func<ManagerPresetData, ManagerApplyChangesDialog.ComparisonData> getPresetComparisonData;
        private readonly Func<Dictionary<string, ManagerApplyChangesDialog.ModMetadata>> getCurrentComparisonMetadata;
        private readonly Func<string, string> getDisplayName;
        private Vector2 presetScrollPosition;
        private Vector2 vanillaScrollPosition;

        public override Vector2 InitialSize => new Vector2(
            Mathf.Min(UI.screenWidth - 80f, 1000f),
            Mathf.Min(UI.screenHeight - 100f, 620f));

        internal ManagerPresetLoadDialog(
            IList<ManagerPresetData> presets,
            Action<ManagerPresetData> onLoad,
            Action<ManagerPresetData> onDelete,
            Action<IList<string>> onImportVanillaList,
            Func<ManagerPresetData, ManagerApplyChangesDialog.ComparisonData> getPresetComparisonData,
            Func<Dictionary<string, ManagerApplyChangesDialog.ModMetadata>> getCurrentComparisonMetadata,
            Func<string, string> getDisplayName)
        {
            this.presets = presets ?? new List<ManagerPresetData>();
            this.onLoad = onLoad;
            this.onDelete = onDelete;
            this.onImportVanillaList = onImportVanillaList;
            this.getPresetComparisonData = getPresetComparisonData;
            this.getCurrentComparisonMetadata = getCurrentComparisonMetadata;
            this.getDisplayName = getDisplayName;
            vanillaLists = GenFilePaths.AllModListFiles
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .ThenByDescending(file => file.Name, StringComparer.OrdinalIgnoreCase).ToList();
            doCloseX = true;
            absorbInputAroundWindow = true;
            closeOnCancel = true;
            closeOnAccept = true;
        }

        public override void DoWindowContents(Rect rect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, rect.width, 32f), ManagerTranslation.Get("LMM_0122"));
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(0f, 38f, rect.width, 32f),
                ManagerTranslation.Get("LMM_0228"));

            const float columnGap = 14f;
            float columnWidth = (rect.width - columnGap) * 0.5f;
            float headingY = 80f;
            Rect vanillaHeading = new Rect(0f, headingY, columnWidth, 26f);
            Rect presetHeading = new Rect(columnWidth + columnGap, headingY, columnWidth, 26f);
            Widgets.Label(vanillaHeading, ManagerTranslation.Get("LMM_0130"));
            Widgets.DrawBox(vanillaHeading);
            Widgets.Label(presetHeading, ManagerTranslation.Get("LMM_0131"));
            Widgets.DrawBox(presetHeading);

            float listY = headingY + 28f;
            float listHeight = rect.height - listY - 44f;
            DrawVanillaLists(new Rect(0f, listY, columnWidth, listHeight));
            DrawPresets(new Rect(columnWidth + columnGap, listY, columnWidth, listHeight));

            float buttonY = rect.height - 34f;
            if (Widgets.ButtonText(new Rect(0f, buttonY, 190f, 30f),
                ManagerTranslation.Get("LMM_0225")))
                OpenVanillaModListFolder();

            if (Widgets.ButtonText(new Rect(198f, buttonY, 218f, 30f),
                ManagerTranslation.Get("LMM_0226")))
                OpenPresetFolder();

            if (Widgets.ButtonText(new Rect(rect.width - 120f, buttonY,
                120f, 30f), ManagerTranslation.Get("LMM_0124")))
                Close();
        }

        private static void OpenVanillaModListFolder()
        {
            string directory = Path.Combine(
                GenFilePaths.SaveDataFolderPath, "ModLists");
            OpenFolderInExplorer(directory, "바닐라 모드 목록");
        }

        private static void OpenPresetFolder()
        {
            try
            {
                OpenFolderInExplorer(
                    ManagerPresetStorage.GetPresetDirectoryPath(),
                    "관리자 프리셋");
            }
            catch (Exception exception)
            {
                Log.Warning("[Lilly Mod Manager] 프리셋 폴더 경로 확인 실패: " +
                    exception);
                Messages.Message("관리자 프리셋 폴더를 열지 못했습니다.",
                    MessageTypeDefOf.RejectInput);
            }
        }

        private static void OpenFolderInExplorer(string directory, string displayName)
        {
            try
            {
                Directory.CreateDirectory(directory);
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "\"" + directory + "\"",
                    UseShellExecute = false
                });
            }
            catch (Exception exception)
            {
                Log.Warning("[Lilly Mod Manager] 폴더 열기 실패 (" +
                    displayName + "): " + exception);
                Messages.Message(displayName + " 폴더를 열지 못했습니다.",
                    MessageTypeDefOf.RejectInput);
            }
        }

        private static void DrawListColumn(Rect rect, string title)
        {
            Widgets.Label(rect, title);
            Widgets.DrawBox(rect);
        }
private void ConfirmDeleteVanillaList(FileInfo file)
{
    if (file == null)
        return;

    string name = Path.GetFileNameWithoutExtension(file.Name);

    Find.WindowStack.Add(
        Dialog_MessageBox.CreateConfirmation(
            ManagerTranslation.Get("LMM_0164") + name,
            () =>
            {
                try
                {
                    if (file.Exists)
                        file.Delete();

                    vanillaLists.Remove(file);

                    Messages.Message(
                        ManagerTranslation.Get("LMM_0165") + name,
                        MessageTypeDefOf.PositiveEvent);
                }
                catch (Exception exception)
                {
                    Log.Warning(
                        "Failed to delete vanilla mod list '" +
                        name + "': " + exception);

                    Messages.Message(
                        ManagerTranslation.Get("LMM_0166"),
                        MessageTypeDefOf.RejectInput);
                }
            },
            destructive: true));
}
private void DrawVanillaLists(Rect listRect)
{
    float contentHeight = Mathf.Max(
        listRect.height,
        vanillaLists.Count * RowHeight);

    float scrollbarWidth = contentHeight > listRect.height
        ? ManagerUiMetrics.VerticalScrollbarWidth : 0f;

    Rect viewRect = new Rect(
        0f, 0f,
        listRect.width - scrollbarWidth,
        contentHeight);

    Widgets.BeginScrollView(
        listRect, ref vanillaScrollPosition, viewRect);

    for (int i = 0; i < vanillaLists.Count; i++)
    {
        FileInfo file = vanillaLists[i];

        Rect rowRect = new Rect(
            0f, i * RowHeight,
            viewRect.width, RowHeight);

        DrawAlternatingRow(rowRect, i);

        string name = Path.GetFileNameWithoutExtension(file.Name);

        Widgets.Label(
            new Rect(rowRect.x + 8f, rowRect.y + 4f,
                Mathf.Max(40f, rowRect.width - 236f), 28f),
            name);

        // 불러오기
        if (Widgets.ButtonText(
            new Rect(rowRect.xMax - 228f, rowRect.y + 4f,
                72f, 28f),
            ManagerTranslation.Get("LMM_0123")))
        {
            List<string> activeIds;

            if (TryReadVanillaModList(file, out activeIds))
            {
                Close();

                if (onImportVanillaList != null)
                    onImportVanillaList(activeIds);
            }
            else
            {
                Messages.Message(
                    ManagerTranslation.Get("LMM_0132") + name,
                    MessageTypeDefOf.RejectInput);
            }

            Widgets.EndScrollView();
            return;
        }

        // 비교하기
        if (Widgets.ButtonText(
            new Rect(rowRect.xMax - 150f, rowRect.y + 4f,
                72f, 28f),
            ManagerTranslation.Get("LMM_0224")))
        {
            CompareVanillaList(file);
        }

        // 삭제
        if (Widgets.ButtonText(
            new Rect(rowRect.xMax - 62f, rowRect.y + 4f,
                54f, 28f),
            ManagerTranslation.Get("LMM_0045")))
        {
            ConfirmDeleteVanillaList(file);
        }
    }

    Widgets.EndScrollView();
}
        private void DrawPresets(Rect listRect)
        {
            float contentHeight = Mathf.Max(listRect.height, presets.Count * RowHeight);
            float scrollbarWidth = contentHeight > listRect.height
                ? ManagerUiMetrics.VerticalScrollbarWidth : 0f;
            Rect viewRect = new Rect(0f, 0f, listRect.width - scrollbarWidth, contentHeight);
            Widgets.BeginScrollView(listRect, ref presetScrollPosition, viewRect);
            for (int i = 0; i < presets.Count; i++)
            {
                ManagerPresetData preset = presets[presets.Count - 1 - i];
                if (preset == null)
                    continue;

                Rect rowRect = new Rect(0f, i * RowHeight, viewRect.width, RowHeight);
                DrawAlternatingRow(rowRect, i);
                Widgets.Label(new Rect(8f, rowRect.y + 4f,
                    Mathf.Max(40f, rowRect.width - 254f), 28f), preset.Name);
                if (Widgets.ButtonText(new Rect(rowRect.xMax - 246f, rowRect.y + 4f,
                    76f, 28f), ManagerTranslation.Get("LMM_0123")))
                {
                    Close();
                    if (onLoad != null)
                        onLoad(preset);
                    Widgets.EndScrollView();
                    return;
                }

                if (Widgets.ButtonText(new Rect(rowRect.xMax - 164f, rowRect.y + 4f,
                    76f, 28f), ManagerTranslation.Get("LMM_0224")))
                {
                    ComparePreset(preset);
                }

                if (Widgets.ButtonText(new Rect(rowRect.xMax - 82f, rowRect.y + 4f,
                    74f, 28f), ManagerTranslation.Get("LMM_0045")) && onDelete != null)
                    onDelete(preset);
            }
            Widgets.EndScrollView();
        }

        private void CompareVanillaList(FileInfo file)
        {
            List<string> targetPackageIds;
            if (!TryReadVanillaModList(file, out targetPackageIds))
            {
                string name = Path.GetFileNameWithoutExtension(file.Name);
                Messages.Message(
                    ManagerTranslation.Get("LMM_0132") + name,
                    MessageTypeDefOf.RejectInput);
                return;
            }

            OpenComparison(targetPackageIds, null, () =>
            {
                Close();
                if (onImportVanillaList != null)
                    onImportVanillaList(targetPackageIds);
            });
        }

        private void ComparePreset(ManagerPresetData preset)
        {
            if (preset == null || getPresetComparisonData == null)
                return;

            ManagerApplyChangesDialog.ComparisonData preview =
                getPresetComparisonData(preset);
            if (preview == null)
                return;

            OpenComparison(preview.PackageIds, preview.Metadata, () =>
            {
                Close();
                if (onLoad != null)
                    onLoad(preset);
            });
        }

        private void OpenComparison(
            IList<string> targetPackageIds,
            IDictionary<string, ManagerApplyChangesDialog.ModMetadata> targetMetadata,
            Action loadAction)
        {
            List<string> currentPackageIds = ModsConfig.ActiveModsInLoadOrder
                .Where(mod => mod != null && !mod.PackageId.NullOrEmpty())
                .Select(mod => mod.PackageId)
                .ToList();
            Dictionary<string, ManagerApplyChangesDialog.ModMetadata> currentMetadata =
                getCurrentComparisonMetadata == null
                    ? new Dictionary<string, ManagerApplyChangesDialog.ModMetadata>(
                        StringComparer.OrdinalIgnoreCase)
                    : getCurrentComparisonMetadata();
            if (targetMetadata == null)
                targetMetadata = currentMetadata;

            Find.WindowStack.Add(new ManagerApplyChangesDialog(
                currentPackageIds,
                targetPackageIds,
                getDisplayName,
                currentMetadata,
                targetMetadata,
                null,
                loadAction));
        }

        private static void DrawAlternatingRow(Rect rect, int index)
        {
            Widgets.DrawBoxSolid(rect, index % 2 == 0
                ? new Color(0.075f, 0.075f, 0.075f, 1f)
                : new Color(0.12f, 0.12f, 0.12f, 1f));
        }

        private static bool TryReadVanillaModList(FileInfo file, out List<string> activeIds)
        {
            activeIds = null;
            try
            {
                RimWorld.ModList modList;
                if (!GameDataSaveLoader.TryLoadModList(file.FullName, out modList) || modList == null)
                    return false;

                var idsField = typeof(RimWorld.ModList).GetField("ids",
                    System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Public);
                activeIds = idsField == null
                    ? null
                    : idsField.GetValue(modList) as List<string>;
                return activeIds != null;
            }
            catch (Exception exception)
            {
                Log.Warning("Failed to load vanilla mod list " + file.FullName + ": " + exception);
                Scribe.ForceStop();
                return false;
            }
        }
    }
}
