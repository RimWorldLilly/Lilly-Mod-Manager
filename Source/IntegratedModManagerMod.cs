using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Lilly.Framework.UI;
using Verse;

namespace Lilly.IntegratedModManager
{
    public sealed class IntegratedModManagerMod : Mod
    {
        internal static IntegratedModManagerMod Instance { get; private set; }

        internal static bool IsInGameMenuButtonRegistered { get; private set; }

        internal IntegratedModManagerSettings Settings { get; private set; }

        public IntegratedModManagerMod(ModContentPack content) : base(content)
        {
            Instance = this;
            Settings = GetSettings<IntegratedModManagerSettings>();

            string menuButtonLabel = ManagerTranslation.Get("LMM_0228");
            if (menuButtonLabel.NullOrEmpty() || menuButtonLabel == "LMM_0228")
                menuButtonLabel = "Mod Manager";

            // ProgramState.Entry is the title-menu visibility boundary. Do not
            // additionally require Current.Game == null: some return-to-menu flows
            // retain a Game reference while the title screen is already active.
            Func<bool> isVisible = () =>
                Current.ProgramState == ProgramState.Entry;

            var registerBefore = typeof(MainMenuButtonRegistry).GetMethod(
                "RegisterBefore",
                new[]
                {
                    typeof(string),
                    typeof(string),
                    typeof(string),
                    typeof(Action),
                    typeof(string),
                    typeof(int),
                    typeof(Func<bool>),
                    typeof(Func<bool>)
                });

            if (registerBefore != null)
            {
                try
                {
                    registerBefore.Invoke(
                        null,
                        new object[]
                        {
                            "Mods".Translate().ToString(),
                            "Lilly.ModManager.OpenManager",
                            menuButtonLabel,
                            new Action(IntegratedModManagerStartup.OpenModManager),
                            null,
                            100,
                            isVisible,
                            null
                        });
                }
                catch (Exception exception)
                {
                    Log.Error(
                        "[Lilly Mod Manager] Failed to register before the vanilla Mods button. " +
                        "Falling back to the Framework's normal title-menu registration. " + exception);
                    MainMenuButtonRegistry.Register(
                        "Lilly.ModManager.OpenManager",
                        menuButtonLabel,
                        IntegratedModManagerStartup.OpenModManager,
                        null,
                        100,
                        isVisible,
                        null);
                }
            }
            else
            {
                Log.Warning(
                    "[Lilly Mod Manager] The installed Lilly Framework does not provide " +
                    "RegisterBefore. The Mod Manager button will remain in the shared title-menu " +
                    "column, but it can only be appended after the vanilla buttons. " +
                    "Update Lilly Framework to 1.1.205 or newer to place it immediately above Mods.");

                MainMenuButtonRegistry.Register(
                    "Lilly.ModManager.OpenManager",
                    menuButtonLabel,
                    IntegratedModManagerStartup.OpenModManager,
                    null,
                    100,
                    isVisible,
                    null);
            }

            RegisterInGameMenuButton(menuButtonLabel);
            DesktopShortcut.Initialize(content.RootDir);
        }

        private static void RegisterInGameMenuButton(string label)
        {
            PropertyInfo upwardExpansionProperty = null;
            object previousExpansionValue = null;
            bool hasPreviousExpansionValue = false;

            try
            {
                Type registryType = typeof(MainMenuButtonRegistry).Assembly.GetType(
                    "Lilly.Framework.UI.InGameMenuButtonRegistry");
                MethodInfo registerBefore = registryType == null
                    ? null
                    : registryType.GetMethod(
                        "RegisterBefore",
                        new[]
                        {
                            typeof(string),
                            typeof(string),
                            typeof(string),
                            typeof(Action),
                            typeof(string),
                            typeof(int),
                            typeof(Func<bool>),
                            typeof(Func<bool>)
                        });
                upwardExpansionProperty = registryType == null
                    ? null
                    : registryType.GetProperty(
                        "ExpandUpwardForRegisteredButtons",
                        BindingFlags.Public | BindingFlags.Static);

                if (registerBefore == null ||
                    upwardExpansionProperty == null ||
                    !upwardExpansionProperty.CanWrite)
                {
                    Log.Warning(
                        "[Lilly Mod Manager] Lilly Framework does not provide the required " +
                        "InGameMenuButtonRegistry upward-expansion API. The legacy right-link " +
                        "Mod Manager button will be used instead. Update Lilly Framework " +
                        "to 1.1.268 or newer.");
                    return;
                }

                previousExpansionValue = upwardExpansionProperty.GetValue(null, null);
                hasPreviousExpansionValue = true;
                upwardExpansionProperty.SetValue(null, true, null);

                Func<bool> isVisible = () =>
                    Current.ProgramState == ProgramState.Playing;

                registerBefore.Invoke(
                    null,
                    new object[]
                    {
                        "Save".Translate().ToString(),
                        "Lilly.ModManager.OpenManager.InGame",
                        label,
                        new Action(IntegratedModManagerStartup.OpenModManager),
                        null,
                        100,
                        isVisible,
                        null
                    });

                IsInGameMenuButtonRegistered = true;
            }
            catch (Exception exception)
            {
                if (hasPreviousExpansionValue && upwardExpansionProperty != null)
                {
                    try
                    {
                        upwardExpansionProperty.SetValue(
                            null,
                            previousExpansionValue,
                            null);
                    }
                    catch (Exception restoreException)
                    {
                        Log.Warning(
                            "[Lilly Mod Manager] Could not restore the Framework in-game " +
                            "menu expansion setting after registration failed: " +
                            restoreException.Message);
                    }
                }

                IsInGameMenuButtonRegistered = false;
                Log.Warning(
                    "[Lilly Mod Manager] Could not register the Mod Manager button " +
                    "at the top of the in-game menu. The legacy right-link button will be used. " +
                    exception);
            }
        }

        public override string SettingsCategory()
        {
            return "Lilly - Integrated Mod Manager";
        }

        public override void DoSettingsWindowContents(UnityEngine.Rect inRect)
        {
            if (Settings == null)
                return;

            float x = inRect.x;
            float y = inRect.y;
            bool changed = false;

            bool improvedLayout = Settings.UseImprovedLayout;
            Widgets.CheckboxLabeled(
                new UnityEngine.Rect(x, y, inRect.width, 30f),
                ManagerTranslation.Get("LMM_0191"),
                ref improvedLayout);
            y += 36f;
            if (improvedLayout != Settings.UseImprovedLayout)
            {
                Settings.UseImprovedLayout = improvedLayout;
                changed = true;
            }

            bool autoRefreshMods = Settings.AutoRefreshMods;
            UnityEngine.Rect autoRefreshRect =
                new UnityEngine.Rect(x, y, inRect.width, 30f);
            Widgets.CheckboxLabeled(
                autoRefreshRect,
                ManagerTranslation.Get("LMM_0247"),
                ref autoRefreshMods);
            TooltipHandler.TipRegion(
                autoRefreshRect,
                ManagerTranslation.Get("LMM_0248"));
            y += 36f;
            if (autoRefreshMods != Settings.AutoRefreshMods)
            {
                Settings.AutoRefreshMods = autoRefreshMods;
                changed = true;
            }

            bool autoTagNewMods = Settings.AutoTagNewMods;
            Widgets.CheckboxLabeled(
                new UnityEngine.Rect(x, y, inRect.width, 30f),
                ManagerTranslation.Get("LMM_0188"),
                ref autoTagNewMods);
            y += 36f;
            if (autoTagNewMods != Settings.AutoTagNewMods)
            {
                Settings.AutoTagNewMods = autoTagNewMods;
                changed = true;
            }

            bool autoTagUpdatedMods = Settings.AutoTagUpdatedMods;
            Widgets.CheckboxLabeled(
                new UnityEngine.Rect(x, y, inRect.width, 30f),
                ManagerTranslation.Get("LMM_0189"),
                ref autoTagUpdatedMods);
            y += 40f;
            if (autoTagUpdatedMods != Settings.AutoTagUpdatedMods)
            {
                Settings.AutoTagUpdatedMods = autoTagUpdatedMods;
                changed = true;
            }

            if (Widgets.ButtonText(
                new UnityEngine.Rect(x, y, inRect.width, 34f),
                ManagerTranslation.Get("LMM_0230")))
            {
                WorkshopBatchUpdateWindow.OpenFromOptions();
            }

            y += 40f;
            if (Widgets.ButtonText(
                new UnityEngine.Rect(x, y, inRect.width, 34f),
                ManagerTranslation.Get("LMM_0209")))
            {
                DesktopShortcut.CreateFromOptions();
            }

            if (changed)
                WriteSettings();
        }
    }

    public sealed class IntegratedModManagerSettings : ModSettings
    {
        public List<ManagerCategoryData> Categories = new List<ManagerCategoryData>();
        public List<ManagerTagData> Tags = new List<ManagerTagData>();
        public List<ManagerModData> Mods = new List<ManagerModData>();
        public List<ManagerPresetData> Presets = new List<ManagerPresetData>();
        public List<string> FavoriteFolderKeys = new List<string>();
        public List<string> RecentFolderKeys = new List<string>();
        public List<string> ExcludedPackageIds = new List<string>();
        internal List<WorkshopUploadVersionRecord> WorkshopUploadVersions =
            new List<WorkshopUploadVersionRecord>();
        public bool AutoTagNewMods = true;
        public bool AutoTagUpdatedMods = true;
        public bool AutoRefreshMods = true;
        public bool UseImprovedLayout = false;
        public bool ShowCategoryOrderNumber = true;
        public int CategoryLabelOrder = 0;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref AutoTagNewMods, "autoTagNewMods", true);
            Scribe_Values.Look(ref AutoTagUpdatedMods, "autoTagUpdatedMods", true);
            Scribe_Values.Look(ref AutoRefreshMods, "autoRefreshMods", true);
            Scribe_Values.Look(ref UseImprovedLayout, "useImprovedLayout", false);
            Scribe_Values.Look(ref ShowCategoryOrderNumber, "showCategoryOrderNumber", true);
            Scribe_Values.Look(ref CategoryLabelOrder, "categoryLabelOrder", 0);
            CategoryLabelOrder = Math.Max(0, Math.Min(5, CategoryLabelOrder));
            Scribe_Collections.Look(ref Categories, "categories", LookMode.Deep);
            Scribe_Collections.Look(ref Tags, "tags", LookMode.Deep);
            Scribe_Collections.Look(ref Mods, "mods", LookMode.Deep);
            Scribe_Collections.Look(ref Presets, "presets", LookMode.Deep);
            Scribe_Collections.Look(ref FavoriteFolderKeys, "favoriteFolderKeys", LookMode.Value);
            Scribe_Collections.Look(ref RecentFolderKeys, "recentFolderKeys", LookMode.Value);
            Scribe_Collections.Look(ref ExcludedPackageIds, "excludedPackageIds", LookMode.Value);
            Scribe_Collections.Look(
                ref WorkshopUploadVersions,
                "workshopUploadVersions",
                LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                EnsureInitialized();
        }

        internal void EnsureInitialized()
        {
            if (Categories == null)
                Categories = new List<ManagerCategoryData>();
            if (Mods == null)
                Mods = new List<ManagerModData>();
            if (Tags == null)
                Tags = new List<ManagerTagData>();
            if (Presets == null)
                Presets = new List<ManagerPresetData>();
            if (FavoriteFolderKeys == null)
                FavoriteFolderKeys = new List<string>();
            if (RecentFolderKeys == null)
                RecentFolderKeys = new List<string>();
            if (ExcludedPackageIds == null)
                ExcludedPackageIds = new List<string>();
            if (WorkshopUploadVersions == null)
                WorkshopUploadVersions = new List<WorkshopUploadVersionRecord>();

            // The saved ManagerModData list is the baseline for detecting newly installed mods.
            // Create the baseline only on first initialization. On later launches, leave new
            // PackageIds absent here so AddInstalledModsMissingFromPreset can identify them and
            // apply the optional automatic "신규" tag. A non-empty legacy list already represents
            // an established baseline, even before this rule was introduced.
            bool establishInitialModBaseline = Mods.Count == 0;
            for (int i = Presets.Count - 1; i >= 0; i--)
            {
                if (Presets[i] == null || Presets[i].Id.NullOrEmpty() ||
                    Presets[i].Name.NullOrEmpty())
                    Presets.RemoveAt(i);
            }

            if (Categories.Count == 0)
            {
                Categories.Add(new ManagerCategoryData("before", ManagerTranslation.Get("LMM_0058")));
                Categories.Add(new ManagerCategoryData("core", ManagerTranslation.Get("LMM_0116")));
                Categories.Add(new ManagerCategoryData("normal", ManagerTranslation.Get("LMM_0065")));
                Categories.Add(new ManagerCategoryData("after", ManagerTranslation.Get("LMM_0121")));
            }

            bool hasUntagged = false;
            for (int i = 0; i < Tags.Count; i++)
            {
                ManagerTagData tag = Tags[i];
                if (tag == null)
                    continue;
                if (string.Equals(tag.Id, "untagged", StringComparison.OrdinalIgnoreCase))
                {
                    hasUntagged = true;
                    tag.IsSystem = true;
                    if (tag.Name.NullOrEmpty())
                        tag.Name = ManagerTranslation.Get("LMM_0082");
                }
                if (!ManagerTagColors.IsValidHex(tag.ColorHex))
                    tag.ColorHex = ManagerTagColors.RandomHex();
            }
            if (!hasUntagged)
                Tags.Insert(0, new ManagerTagData("untagged", ManagerTranslation.Get("LMM_0082")));

            ManagerCategoryData coreCategory = FindCategory("core") ?? Categories[0];
            ManagerCategoryData beforeCategory = FindCategory("before") ?? coreCategory;
            ManagerCategoryData normalCategory = FindCategory("normal") ?? Categories[Categories.Count - 1];
            int firstCoreLoadIndex = int.MaxValue;
            int activeLoadIndex = 0;
            Dictionary<string, int> activeOrderByPackageId =
                new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (ModMetaData activeMod in ModsConfig.ActiveModsInLoadOrder)
            {
                if (activeMod != null && !activeMod.PackageId.NullOrEmpty())
                    activeOrderByPackageId[activeMod.PackageId] = activeLoadIndex;
                if (activeMod != null && (activeMod.IsCoreMod || activeMod.Official))
                {
                    firstCoreLoadIndex = activeLoadIndex;
                    break;
                }
                activeLoadIndex++;
            }
            HashSet<string> assignedPackageIds =
                new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> excludedPackageIds = new HashSet<string>(ExcludedPackageIds,
                StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < Categories.Count; i++)
            {
                ManagerCategoryData category = Categories[i];
                if (category == null)
                {
                    Categories.RemoveAt(i--);
                    continue;
                }
// 기존 저장 데이터에 색상이 없으면 자동 생성
// if (!ManagerTagColors.IsValidHex(category.ColorHex))
//     category.ColorHex = ManagerTagColors.RandomHex();

                if (category.ModIds == null)
                    category.ModIds = new List<string>();

                category.ModIds.RemoveAll(excludedPackageIds.Contains);
                if (category.Folders == null)
                    category.Folders = new List<ManagerFolderData>();
                if (category.Folders.Count == 0)
                    category.Folders.Add(new ManagerFolderData(
                        "uncategorized", ManagerTranslation.Get("LMM_0040")));

                HashSet<string> folderPackageIds =
                    new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int folderIndex = category.Folders.Count - 1; folderIndex >= 0; folderIndex--)
                {
                    ManagerFolderData folder = category.Folders[folderIndex];
                    if (folder == null)
                    {
                        category.Folders.RemoveAt(folderIndex);
                        continue;
                    }

                    if (folder.ModIds == null)
                        folder.ModIds = new List<string>();
                    folder.ModIds.RemoveAll(excludedPackageIds.Contains);
                    for (int modIndex = folder.ModIds.Count - 1; modIndex >= 0; modIndex--)
                    {
                        string packageId = folder.ModIds[modIndex];
                        if (packageId.NullOrEmpty() ||
                            !category.ModIds.Contains(packageId) ||
                            !folderPackageIds.Add(packageId))
                            folder.ModIds.RemoveAt(modIndex);
                    }
                }

                ManagerFolderData uncategorized = FindFolder(category, "uncategorized");
                if (uncategorized == null)
                {
                    uncategorized = new ManagerFolderData("uncategorized", ManagerTranslation.Get("LMM_0040"));
                    category.Folders.Insert(0, uncategorized);
                }

                for (int modIndex = 0; modIndex < category.ModIds.Count; modIndex++)
                {
                    string packageId = category.ModIds[modIndex];
                    if (folderPackageIds.Add(packageId))
                        uncategorized.ModIds.Add(packageId);
                }

                for (int j = category.ModIds.Count - 1; j >= 0; j--)
                {
                    string packageId = category.ModIds[j];
                    if (packageId.NullOrEmpty() || !assignedPackageIds.Add(packageId))
                        category.ModIds.RemoveAt(j);
                }
            }

            // ModsConfig.ActiveModsInLoadOrder는 ModsConfig.xml에 기록된 활성 모드 순서를 유지한다.
            // 최초 목록 생성 시 이 순서를 먼저 반영하고, 나머지 설치 모드는 뒤에 보충한다.
            foreach (ModMetaData mod in ModsConfig.ActiveModsInLoadOrder.Concat(ModLister.AllInstalledMods))
            {
                if (mod == null || mod.PackageId.NullOrEmpty())
                    continue;

                string packageId = mod.PackageId;
                if (excludedPackageIds.Contains(packageId))
                    continue;

                // 최초 초기화에서만 현재 설치된 모드를 기준 데이터로 등록한다.
                // 기존 저장 데이터가 있으면 신규 모드 검출 함수가 누락 항목을 처리해야 한다.
                if (establishInitialModBaseline)
                    GetOrCreateModData(mod);

                if (assignedPackageIds.Add(packageId))
                {
                    ManagerCategoryData category = coreCategory;
                    if (!mod.IsCoreMod && !mod.Official)
                    {
                        int modLoadIndex;
                        if (!activeOrderByPackageId.TryGetValue(packageId, out modLoadIndex))
                            modLoadIndex = -1;
                        category = modLoadIndex >= 0 && modLoadIndex < firstCoreLoadIndex
                            ? beforeCategory
                            : normalCategory;
                    }
                    category.ModIds.Add(packageId);
                    ManagerFolderData uncategorized = FindFolder(category, "uncategorized");
                    if (uncategorized == null)
                    {
                        uncategorized = new ManagerFolderData("uncategorized", ManagerTranslation.Get("LMM_0040"));
                        category.Folders.Insert(0, uncategorized);
                    }
                    uncategorized.ModIds.Add(packageId);
                }
            }

            Mods.RemoveAll(modData => modData == null ||
                excludedPackageIds.Contains(modData.PackageId));

            for (int tagIndex = Tags.Count - 1; tagIndex >= 0; tagIndex--)
            {
                ManagerTagData tag = Tags[tagIndex];
                if (tag == null || tag.Id.NullOrEmpty())
                {
                    Tags.RemoveAt(tagIndex);
                    continue;
                }

                if (tag.Folders == null)
                    tag.Folders = new List<ManagerFolderData>();
                if (tag.Folders.Count == 0)
                    tag.Folders.Add(new ManagerFolderData("uncategorized", ManagerTranslation.Get("LMM_0040")));

                HashSet<string> linkedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int folderIndex = tag.Folders.Count - 1; folderIndex >= 0; folderIndex--)
                {
                    ManagerFolderData folder = tag.Folders[folderIndex];
                    if (folder == null)
                    {
                        tag.Folders.RemoveAt(folderIndex);
                        continue;
                    }

                    if (folder.ModIds == null)
                        folder.ModIds = new List<string>();
                    for (int modIndex = folder.ModIds.Count - 1; modIndex >= 0; modIndex--)
                    {
                        string packageId = folder.ModIds[modIndex];
                        ManagerModData modData = FindModData(packageId);
                        bool belongsToTag = modData != null &&
                            (tag.IsSystem
                                ? modData.TagIds == null || modData.TagIds.Count == 0
                                : modData.TagIds != null && modData.TagIds.Contains(tag.Id));
                        if (packageId.NullOrEmpty() || modData == null ||
                            !belongsToTag || !linkedIds.Add(packageId))
                            folder.ModIds.RemoveAt(modIndex);
                    }
                }

                ManagerFolderData unfiled = FindTagFolder(tag, "uncategorized");
                if (unfiled == null)
                {
                    unfiled = new ManagerFolderData("uncategorized", ManagerTranslation.Get("LMM_0040"));
                    tag.Folders.Insert(0, unfiled);
                }

                for (int modIndex = 0; modIndex < Mods.Count; modIndex++)
                {
                    ManagerModData modData = Mods[modIndex];
                    bool belongsToTag = modData != null &&
                        (tag.IsSystem
                            ? modData.TagIds == null || modData.TagIds.Count == 0
                            : modData.TagIds != null && modData.TagIds.Contains(tag.Id));
                    if (belongsToTag && linkedIds.Add(modData.PackageId))
                        unfiled.ModIds.Add(modData.PackageId);
                }
            }
        }

        private static ManagerFolderData FindFolder(ManagerCategoryData category, string id)
        {
            if (category.Folders == null)
                return null;
            for (int i = 0; i < category.Folders.Count; i++)
            {
                if (category.Folders[i] != null &&
                    string.Equals(category.Folders[i].Id, id,
                        StringComparison.OrdinalIgnoreCase))
                    return category.Folders[i];
            }
            return null;
        }

        private static ManagerFolderData FindTagFolder(ManagerTagData tag, string id)
        {
            if (tag.Folders == null)
                return null;
            for (int i = 0; i < tag.Folders.Count; i++)
            {
                if (tag.Folders[i] != null &&
                    string.Equals(tag.Folders[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return tag.Folders[i];
            }
            return null;
        }

        internal ManagerCategoryData FindCategory(string id)
        {
            if (Categories == null)
                return null;

            for (int i = 0; i < Categories.Count; i++)
            {
                if (Categories[i] != null &&
                    string.Equals(Categories[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return Categories[i];
            }
            return null;
        }

        internal ManagerModData FindModData(string packageId)
        {
            if (Mods == null)
                return null;

            for (int i = 0; i < Mods.Count; i++)
            {
                if (Mods[i] != null &&
                    string.Equals(Mods[i].PackageId, packageId, StringComparison.OrdinalIgnoreCase))
                    return Mods[i];
            }
            return null;
        }

        internal Version GetLastUploadedVersion(ulong workshopId)
        {
            if (workshopId == 0UL || WorkshopUploadVersions == null)
                return null;

            string key = workshopId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Version highestVersion = null;
            for (int i = 0; i < WorkshopUploadVersions.Count; i++)
            {
                WorkshopUploadVersionRecord record = WorkshopUploadVersions[i];
                if (record == null ||
                    !string.Equals(record.WorkshopId, key, StringComparison.Ordinal))
                    continue;

                Version parsed;
                if (Version.TryParse(record.UploadedVersion, out parsed) &&
                    (highestVersion == null || parsed > highestVersion))
                    highestVersion = parsed;
            }

            return highestVersion;
        }

        internal bool RememberLastUploadedVersion(ulong workshopId, Version version)
        {
            if (workshopId == 0UL || version == null)
                return false;

            if (WorkshopUploadVersions == null)
                WorkshopUploadVersions = new List<WorkshopUploadVersionRecord>();

            string key = workshopId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string versionText = version.ToString();
            WorkshopUploadVersionRecord matchingRecord = null;
            bool changed = false;

            for (int i = WorkshopUploadVersions.Count - 1; i >= 0; i--)
            {
                WorkshopUploadVersionRecord record = WorkshopUploadVersions[i];
                if (record == null ||
                    !string.Equals(record.WorkshopId, key, StringComparison.Ordinal))
                    continue;

                if (matchingRecord == null)
                {
                    matchingRecord = record;
                    continue;
                }

                WorkshopUploadVersions.RemoveAt(i);
                changed = true;
            }

            if (matchingRecord == null)
            {
                WorkshopUploadVersions.Add(
                    new WorkshopUploadVersionRecord(key, versionText));
                return true;
            }

            Version previousVersion;
            if (!Version.TryParse(matchingRecord.UploadedVersion, out previousVersion) ||
                version > previousVersion)
            {
                matchingRecord.UploadedVersion = versionText;
                changed = true;
            }

            return changed;
        }

        internal ManagerTagData FindTag(string id)
        {
            if (Tags == null)
                return null;
            for (int i = 0; i < Tags.Count; i++)
            {
                if (Tags[i] != null &&
                    string.Equals(Tags[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return Tags[i];
            }
            return null;
        }

        internal ManagerModData GetOrCreateModData(ModMetaData mod)
        {
            ManagerModData data = FindModData(mod.PackageId);
            if (data != null)
                return data;

            data = new ManagerModData(mod.PackageId, mod.Active);
            Mods.Add(data);
            return data;
        }
    }

    public sealed class ManagerCategoryData : IExposable
    {
        public string Id;
        public string Name;
        public bool Enabled = true;

    // 카테고리 배경색
    public string ColorHex;
    
        public List<string> ModIds = new List<string>();
        public List<ManagerFolderData> Folders = new List<ManagerFolderData>();

        public ManagerCategoryData()
        {
        }

        public ManagerCategoryData(string id, string name)
        {
            Id = id;
            Name = name;

              // 기본 색상 자동 지정
    ColorHex = ColorHex = null;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref Id, "id");
            Scribe_Values.Look(ref Name, "name");
            Scribe_Values.Look(ref Enabled, "enabled", true);


    // 카테고리 색상 저장 및 불러오기
    Scribe_Values.Look(ref ColorHex, "colorHex", null);
    
            Scribe_Collections.Look(ref ModIds, "mods", LookMode.Value);
            Scribe_Collections.Look(ref Folders, "folders", LookMode.Deep);
        }

        internal ManagerCategoryData Copy()
        {
            ManagerCategoryData copy = new ManagerCategoryData(Id, Name);

            copy.Enabled = Enabled;

            // 색상 복사
            copy.ColorHex = ManagerTagColors.IsValidHex(ColorHex)
                ? ColorHex
                : null;

            copy.ModIds = ModIds == null
                ? new List<string>()
                : new List<string>(ModIds);

            copy.Folders = Folders == null
                ? new List<ManagerFolderData>()
                : Folders.Select(folder => folder.Copy()).ToList();

            return copy;
        }

    }

    public sealed class ManagerFolderData : IExposable
    {
        public string Id;
        public string Name;
        public bool Collapsed;
        public List<string> ModIds = new List<string>();

        public ManagerFolderData()
        {
        }

        public ManagerFolderData(string id, string name)
        {
            Id = id;
            Name = name;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref Id, "id");
            Scribe_Values.Look(ref Name, "name");
            Scribe_Values.Look(ref Collapsed, "collapsed", false);
            Scribe_Collections.Look(ref ModIds, "mods", LookMode.Value);
        }

        internal ManagerFolderData Copy()
        {
            ManagerFolderData copy = new ManagerFolderData(Id, Name);
            copy.Collapsed = Collapsed;
            copy.ModIds = ModIds == null
                ? new List<string>()
                : new List<string>(ModIds);
            return copy;
        }
    }

    public sealed class ManagerTagData : IExposable
    {
        public string Id;
        public string Name;
        public bool IsSystem;
        public string ColorHex;
        public List<ManagerFolderData> Folders = new List<ManagerFolderData>();

        public ManagerTagData()
        {
        }

        public ManagerTagData(string id, string name)
        {
            Id = id;
            Name = name;
            IsSystem = string.Equals(id, "untagged", StringComparison.OrdinalIgnoreCase);
            ColorHex = ManagerTagColors.RandomHex();
            Folders.Add(new ManagerFolderData("uncategorized", ManagerTranslation.Get("LMM_0040")));
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref Id, "id");
            Scribe_Values.Look(ref Name, "name");
            Scribe_Values.Look(ref IsSystem, "isSystem", false);
            Scribe_Values.Look(ref ColorHex, "colorHex", null);
            Scribe_Collections.Look(ref Folders, "folders", LookMode.Deep);
        }

        internal ManagerTagData Copy()
        {
            ManagerTagData copy = new ManagerTagData(Id, Name);
            copy.IsSystem = IsSystem;
            copy.ColorHex = ColorHex;
            copy.Folders = Folders == null
                ? new List<ManagerFolderData>()
                : Folders.Select(folder => folder.Copy()).ToList();
            return copy;
        }
    }

    public sealed class ManagerModData : IExposable
    {
        public string PackageId;
        public bool Enabled = true;
        public string DisplayName;
        public string ColorHex;
        public string InstalledVersion;
        public List<string> TagIds = new List<string>();

        public ManagerModData()
        {
        }

        public ManagerModData(string packageId, bool enabled)
        {
            PackageId = packageId;
            Enabled = enabled;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref PackageId, "packageId");
            Scribe_Values.Look(ref Enabled, "enabled", true);
            Scribe_Values.Look(ref DisplayName, "displayName", null);
            Scribe_Values.Look(ref ColorHex, "colorHex", null);
            Scribe_Values.Look(ref InstalledVersion, "installedVersion", null);
            Scribe_Collections.Look(ref TagIds, "tags", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && TagIds == null)
                TagIds = new List<string>();
        }

        internal ManagerModData Copy()
        {
            ManagerModData copy = new ManagerModData(PackageId, Enabled);
            copy.DisplayName = DisplayName;
            copy.ColorHex = ColorHex;
            copy.InstalledVersion = InstalledVersion;
            copy.TagIds = TagIds == null ? new List<string>() : new List<string>(TagIds);
            return copy;
        }
    }

    public sealed class ManagerPresetData : IExposable
    {
        public string Id;
        public string Name;
        public List<ManagerCategoryData> Categories = new List<ManagerCategoryData>();
        public List<ManagerTagData> Tags = new List<ManagerTagData>();
        public List<ManagerModData> Mods = new List<ManagerModData>();

        public ManagerPresetData()
        {
        }

        public ManagerPresetData(
            string id,
            string name,
            IEnumerable<ManagerCategoryData> categories,
            IEnumerable<ManagerTagData> tags,
            IEnumerable<ManagerModData> mods)
        {
            Id = id;
            Name = name;
            Categories = categories.Select(category => category.Copy()).ToList();
            Tags = tags.Select(tag => tag.Copy()).ToList();
            Mods = mods.Select(mod => mod.Copy()).ToList();
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref Id, "id");
            Scribe_Values.Look(ref Name, "name");
            Scribe_Collections.Look(ref Categories, "categories", LookMode.Deep);
            Scribe_Collections.Look(ref Tags, "tags", LookMode.Deep);
            Scribe_Collections.Look(ref Mods, "mods", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (Categories == null)
                    Categories = new List<ManagerCategoryData>();
                if (Tags == null)
                    Tags = new List<ManagerTagData>();
                if (Mods == null)
                    Mods = new List<ManagerModData>();
            }
        }

        internal ManagerPresetData Copy()
        {
            return new ManagerPresetData(Id, Name, Categories, Tags, Mods);
        }
    }
}
