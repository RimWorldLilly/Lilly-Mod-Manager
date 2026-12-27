using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Steam;

namespace Lilly.IntegratedModManager
{
    internal sealed class WorkshopBatchUpdateCandidate
    {
        internal readonly ModMetaData Mod;
        internal readonly ulong WorkshopId;
        internal readonly Version LocalVersion;
        internal readonly Version WorkshopVersion;

        internal WorkshopBatchUpdateCandidate(
            ModMetaData mod,
            ulong workshopId,
            Version localVersion,
            Version workshopVersion)
        {
            Mod = mod;
            WorkshopId = workshopId;
            LocalVersion = localVersion;
            WorkshopVersion = workshopVersion;
        }
    }

    internal static class WorkshopBatchUpdateScanner
    {
        private const string OwnedAuthorName = "Lilly";

        internal static List<WorkshopBatchUpdateCandidate> FindCandidates()
        {
            List<ModMetaData> installedMods = ModLister.AllInstalledMods == null
                ? new List<ModMetaData>()
                : ModLister.AllInstalledMods.Where(mod => mod != null).ToList();

            Dictionary<ulong, Version> workshopVersions =
                new Dictionary<ulong, Version>();

            for (int i = 0; i < installedMods.Count; i++)
            {
                ModMetaData mod = installedMods[i];
                if (!mod.OnSteamWorkshop)
                    continue;

                ulong workshopId = GetWorkshopFolderId(mod);
                Version workshopVersion;
                if (workshopId == 0UL || !TryGetModVersion(mod, out workshopVersion))
                    continue;

                Version existingVersion;
                if (!workshopVersions.TryGetValue(workshopId, out existingVersion) ||
                    workshopVersion > existingVersion)
                    workshopVersions[workshopId] = workshopVersion;
            }

            List<WorkshopBatchUpdateCandidate> candidates =
                new List<WorkshopBatchUpdateCandidate>();
            HashSet<ulong> includedIds = new HashSet<ulong>();

            for (int i = 0; i < installedMods.Count; i++)
            {
                ModMetaData localMod = installedMods[i];
                if (localMod.OnSteamWorkshop ||
                    localMod.Official ||
                    localMod.RootDir == null ||
                    !IsOwnedMod(localMod) ||
                    !localMod.CanToUploadToWorkshop())
                    continue;

                ulong workshopId = ReadLocalPublishedFileId(localMod);
                if (workshopId == 0UL || !includedIds.Add(workshopId))
                    continue;

                Version localVersion;
                Version workshopVersion;
                if (!TryGetModVersion(localMod, out localVersion) ||
                    !workshopVersions.TryGetValue(workshopId, out workshopVersion))
                    continue;

                // Never overwrite a newer Workshop version with an older local copy.
                if (localVersion <= workshopVersion)
                    continue;

                candidates.Add(new WorkshopBatchUpdateCandidate(
                    localMod,
                    workshopId,
                    localVersion,
                    workshopVersion));
            }

            return candidates
                .OrderBy(candidate => candidate.Mod.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static bool IsOwnedMod(ModMetaData mod)
        {
            string packageId = mod.PackageId ?? string.Empty;
            if (string.Equals(packageId, OwnedAuthorName, StringComparison.OrdinalIgnoreCase) ||
                packageId.StartsWith(OwnedAuthorName + ".", StringComparison.OrdinalIgnoreCase))
                return true;

            string authors = mod.AuthorsString ?? string.Empty;
            string[] names = authors.Split(
                new[] { ',', ';', '&', '\r', '\n' },
                StringSplitOptions.RemoveEmptyEntries);

            for (int i = 0; i < names.Length; i++)
            {
                if (string.Equals(
                    names[i].Trim(),
                    OwnedAuthorName,
                    StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private static ulong ReadLocalPublishedFileId(ModMetaData mod)
        {
            try
            {
                string path = Path.Combine(
                    mod.RootDir.FullName,
                    "About",
                    "PublishedFileId.txt");

                if (!File.Exists(path))
                    return 0UL;

                string[] lines = File.ReadAllLines(path);
                for (int i = 0; i < lines.Length; i++)
                {
                    ulong id;
                    if (TryParseWorkshopId(lines[i], out id))
                        return id;
                }
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[Lilly Mod Manager] Could not read PublishedFileId.txt for " +
                    mod.PackageId + ": " + exception.Message);
            }

            return 0UL;
        }

        private static ulong GetWorkshopFolderId(ModMetaData mod)
        {
            ulong id;
            if (TryParseWorkshopId(mod.FolderName, out id))
                return id;

            DirectoryInfo directory = mod.RootDir;
            while (directory != null)
            {
                if (TryParseWorkshopId(directory.Name, out id))
                    return id;
                directory = directory.Parent;
            }

            return 0UL;
        }

        private static bool TryParseWorkshopId(string value, out ulong id)
        {
            id = 0UL;
            if (value.NullOrEmpty())
                return false;

            string trimmed = value.Trim();
            return trimmed.Length >= 6 &&
                ulong.TryParse(trimmed, out id) &&
                id > 0UL;
        }

        private static bool TryGetModVersion(ModMetaData mod, out Version version)
        {
            version = null;
            string[] memberNames =
            {
                "Version",
                "ModVersion",
                "CurrentVersion",
                "WorkshopVersion"
            };

            for (int i = 0; i < memberNames.Length; i++)
            {
                object value = ReadMember(mod, memberNames[i]);
                if (value == null)
                    continue;

                string text = value.ToString();
                if (text.NullOrEmpty())
                    continue;

                text = text.Trim();
                if (text.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                    text = text.Substring(1);

                if (Version.TryParse(text, out version))
                    return true;
            }

            version = null;
            return false;
        }

        private static object ReadMember(object instance, string memberName)
        {
            if (instance == null)
                return null;

            try
            {
                Type type = instance.GetType();
                PropertyInfo property = AccessTools.Property(type, memberName);
                if (property != null)
                    return property.GetValue(instance, null);

                FieldInfo field = AccessTools.Field(type, memberName);
                if (field != null)
                    return field.GetValue(instance);
            }
            catch (Exception)
            {
                // A missing or inaccessible optional metadata member only excludes this mod.
            }

            return null;
        }
    }

    internal sealed class WorkshopBatchUpdateWindow : Window
    {
        private readonly List<WorkshopBatchUpdateCandidate> candidates;
        private Vector2 scrollPosition;

        public override Vector2 InitialSize
        {
            get
            {
                return new Vector2(
                    Mathf.Min(800f, UI.screenWidth - 80f),
                    Mathf.Min(620f, UI.screenHeight - 80f));
            }
        }

        internal WorkshopBatchUpdateWindow(
            List<WorkshopBatchUpdateCandidate> candidates)
        {
            this.candidates = candidates ?? new List<WorkshopBatchUpdateCandidate>();
            doCloseX = true;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = true;
        }

        internal static void OpenFromOptions()
        {
            if (!SteamManager.Initialized)
            {
                Messages.Message(
                    ManagerTranslation.Get("LMM_0242"),
                    MessageTypeDefOf.RejectInput);
                return;
            }

            List<WorkshopBatchUpdateCandidate> candidates;
            try
            {
                candidates = WorkshopBatchUpdateScanner.FindCandidates();
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[Lilly Mod Manager] Failed to scan local Workshop update candidates: " +
                    exception);
                Messages.Message(
                    ManagerTranslation.Get("LMM_0236"),
                    MessageTypeDefOf.RejectInput);
                return;
            }

            if (candidates.Count == 0)
            {
                Messages.Message(
                    ManagerTranslation.Get("LMM_0236"),
                    MessageTypeDefOf.RejectInput);
                return;
            }

            Log.Message(
                "[Lilly Mod Manager] Workshop batch scan found " +
                candidates.Count + " local mods with a higher numeric modVersion.");
            Find.WindowStack.Add(new WorkshopBatchUpdateWindow(candidates));
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(
                new Rect(0f, 0f, inRect.width, 34f),
                ManagerTranslation.Get("LMM_0231"));

            Text.Font = GameFont.Small;
            Widgets.Label(
                new Rect(0f, 38f, inRect.width, 42f),
                ManagerTranslation.Get("LMM_0232"));
            Widgets.Label(
                new Rect(0f, 78f, inRect.width, 24f),
                string.Format(
                    ManagerTranslation.Get("LMM_0233"),
                    candidates.Count));

            const float rowHeight = 58f;
            Rect listRect = new Rect(
                0f,
                108f,
                inRect.width,
                inRect.height - 152f);
            float contentHeight = candidates.Count * rowHeight;
            Rect viewRect = new Rect(
                0f,
                0f,
                listRect.width - 18f,
                Mathf.Max(listRect.height, contentHeight));

            Widgets.BeginScrollView(listRect, ref scrollPosition, viewRect);
            for (int i = 0; i < candidates.Count; i++)
            {
                WorkshopBatchUpdateCandidate candidate = candidates[i];
                Rect row = new Rect(0f, i * rowHeight, viewRect.width, rowHeight - 4f);
                Widgets.DrawBoxSolid(
                    row,
                    i % 2 == 0
                        ? new Color(0.12f, 0.12f, 0.12f, 1f)
                        : new Color(0.08f, 0.08f, 0.08f, 1f));

                Widgets.Label(
                    new Rect(row.x + 8f, row.y + 4f, row.width - 230f, 22f),
                    candidate.Mod.Name);
                Widgets.Label(
                    new Rect(row.x + 8f, row.y + 28f, row.width - 230f, 20f),
                    candidate.Mod.PackageId + "  |  " + candidate.WorkshopId);
                Widgets.Label(
                    new Rect(row.xMax - 218f, row.y + 12f, 210f, 34f),
                    string.Format(
                        ManagerTranslation.Get("LMM_0234"),
                        candidate.LocalVersion,
                        candidate.WorkshopVersion));
            }
            Widgets.EndScrollView();

            float buttonY = inRect.height - 34f;
            if (Widgets.ButtonText(
                new Rect(0f, buttonY, 210f, 30f),
                ManagerTranslation.Get("LMM_0235")))
            {
                Close();
                string confirmation =
                    string.Format(
                        ManagerTranslation.Get("LMM_0237"),
                        candidates.Count) +
                    "\n\n" +
                    "ConfirmContentAuthor".Translate();

                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    confirmation,
                    () => WorkshopBatchUpdateQueue.Start(candidates)));
            }

            if (Widgets.ButtonText(
                new Rect(inRect.width - 120f, buttonY, 120f, 30f),
                ManagerTranslation.Get("LMM_0223")))
                Close();
        }
    }

    internal sealed class WorkshopBatchUpdateProgressWindow : Window
    {
        public override Vector2 InitialSize
        {
            get { return new Vector2(620f, 210f); }
        }

        internal WorkshopBatchUpdateProgressWindow()
        {
            doCloseX = false;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = true;
            closeOnAccept = false;
            closeOnCancel = false;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(
                new Rect(0f, 0f, inRect.width, 34f),
                ManagerTranslation.Get("LMM_0238"));
            Text.Font = GameFont.Small;

            if (WorkshopBatchUpdateQueue.IsRunning)
            {
                Widgets.Label(
                    new Rect(0f, 48f, inRect.width, 26f),
                    string.Format(
                        ManagerTranslation.Get("LMM_0239"),
                        WorkshopBatchUpdateQueue.CompletedCount +
                            WorkshopBatchUpdateQueue.FailedCount + 1,
                        WorkshopBatchUpdateQueue.TotalCount,
                        WorkshopBatchUpdateQueue.CurrentModName));
                Widgets.Label(
                    new Rect(0f, 82f, inRect.width, 24f),
                    string.Format(
                        ManagerTranslation.Get("LMM_0240"),
                        WorkshopBatchUpdateQueue.CompletedCount,
                        WorkshopBatchUpdateQueue.FailedCount));
            }
            else
            {
                Widgets.Label(
                    new Rect(0f, 48f, inRect.width, 54f),
                    string.Format(
                        ManagerTranslation.Get("LMM_0241"),
                        WorkshopBatchUpdateQueue.CompletedCount,
                        WorkshopBatchUpdateQueue.FailedCount));

                if (WorkshopBatchUpdateQueue.FailedNames.Count > 0)
                {
                    string failedNames = string.Join(
                        ", ",
                        WorkshopBatchUpdateQueue.FailedNames.ToArray());
                    Widgets.Label(
                        new Rect(0f, 104f, inRect.width, 44f),
                        failedNames);
                }

                if (Widgets.ButtonText(
                    new Rect(inRect.width - 120f, inRect.height - 34f, 120f, 30f),
                    ManagerTranslation.Get("LMM_0243")))
                    Close();
            }
        }
    }

    internal static class WorkshopBatchUpdateQueue
    {
        private static readonly Queue<WorkshopBatchUpdateCandidate> pending =
            new Queue<WorkshopBatchUpdateCandidate>();
        private static readonly List<string> failedNames =
            new List<string>();

        private static WorkshopBatchUpdateCandidate current;

        internal static bool IsRunning { get; private set; }
        internal static int TotalCount { get; private set; }
        internal static int CompletedCount { get; private set; }
        internal static int FailedCount { get; private set; }
        internal static string CurrentModName
        {
            get { return current == null ? string.Empty : current.Mod.Name; }
        }
        internal static IReadOnlyList<string> FailedNames
        {
            get { return failedNames; }
        }

        internal static void Start(List<WorkshopBatchUpdateCandidate> candidates)
        {
            if (IsRunning)
                return;

            pending.Clear();
            failedNames.Clear();
            CompletedCount = 0;
            FailedCount = 0;
            TotalCount = candidates == null ? 0 : candidates.Count;

            if (TotalCount == 0)
                return;

            for (int i = 0; i < candidates.Count; i++)
                pending.Enqueue(candidates[i]);

            IsRunning = true;
            Find.WindowStack.Add(new WorkshopBatchUpdateProgressWindow());
            StartNext();
        }

        internal static void NotifyUploadCompleted()
        {
            if (!IsRunning || current == null)
                return;

            CompletedCount++;
            Log.Message(
                "[Lilly Mod Manager] Workshop batch upload callback received for " +
                current.Mod.PackageId + " (" + current.WorkshopId + ").");

            current = null;
            StartNext();
        }

        private static void StartNext()
        {
            while (IsRunning && pending.Count > 0)
            {
                WorkshopBatchUpdateCandidate candidate = pending.Dequeue();
                current = candidate;

                try
                {
                    Type workshopType =
                        typeof(ModMetaData).Assembly.GetType("Verse.Steam.Workshop");
                    MethodInfo bakeAndUpload = workshopType == null
                        ? null
                        : workshopType.GetMethod(
                            "BakeAndUpload",
                            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                            null,
                            new[] { typeof(ModMetaData) },
                            null);

                    if (bakeAndUpload == null)
                        throw new MissingMethodException(
                            "Verse.Steam.Workshop.BakeAndUpload(ModMetaData) was not found.");

                    Log.Message(
                        "[Lilly Mod Manager] Starting Workshop batch upload: " +
                        candidate.Mod.PackageId + " (" + candidate.WorkshopId + "), local " +
                        candidate.LocalVersion + ", Workshop " + candidate.WorkshopVersion + ".");

                    bakeAndUpload.Invoke(null, new object[] { candidate.Mod });
                    return;
                }
                catch (Exception exception)
                {
                    Exception reported = exception is TargetInvocationException &&
                        exception.InnerException != null
                            ? exception.InnerException
                            : exception;

                    FailedCount++;
                    failedNames.Add(candidate.Mod.Name + " [" + candidate.Mod.PackageId + "]");
                    Log.Warning(
                        "[Lilly Mod Manager] Could not start Workshop batch upload for " +
                        candidate.Mod.PackageId + ": " + reported);
                    current = null;
                }
            }

            Finish();
        }

        private static void Finish()
        {
            if (!IsRunning)
                return;

            IsRunning = false;
            current = null;

            string summary = string.Format(
                ManagerTranslation.Get("LMM_0241"),
                CompletedCount,
                FailedCount);

            Log.Message("[Lilly Mod Manager] " + summary);
            if (FailedNames.Count > 0)
            {
                Log.Warning(
                    "[Lilly Mod Manager] Workshop batch upload start failures: " +
                    string.Join(", ", FailedNames.ToArray()));
            }

            Messages.Message(
                summary,
                FailedCount == 0
                    ? MessageTypeDefOf.TaskCompletion
                    : MessageTypeDefOf.RejectInput);
        }
    }

    [HarmonyPatch]
    internal static class WorkshopBatchUpdateCompletionPatch
    {
        private static MethodBase TargetMethod()
        {
            Type workshopType =
                typeof(ModMetaData).Assembly.GetType("Verse.Steam.Workshop");
            if (workshopType == null)
                return null;

            const BindingFlags flags =
                BindingFlags.Static |
                BindingFlags.Instance |
                BindingFlags.Public |
                BindingFlags.NonPublic;

            return workshopType.GetMethods(flags).FirstOrDefault(
                method => method.Name == "OnItemSubmitted" &&
                    method.GetParameters().Length == 0);
        }

        private static void Postfix()
        {
            WorkshopBatchUpdateQueue.NotifyUploadCompleted();
        }
    }
}
