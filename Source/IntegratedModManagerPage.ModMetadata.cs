using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Net;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Steam;

namespace Lilly.IntegratedModManager
{
    internal sealed partial class IntegratedModManagerPage
    {
        private string GetDisplayName(ModMetaData mod)
                {
                    if (mod == null)
                        return string.Empty;
        
                    ManagerModData state = FindModState(mod.PackageId);
                    if (state != null && !state.DisplayName.NullOrEmpty())
                        return state.DisplayName;
        
                    return mod.Name.NullOrEmpty() ? mod.FolderName : mod.Name;
                }

        private string GetWorkshopPublishedFileId(ModMetaData mod)
        {
            if (mod == null || mod.PackageId.NullOrEmpty())
                return string.Empty;

            string cachedId;
            if (workshopPublishedFileIdCache.TryGetValue(mod.PackageId, out cachedId))
                return cachedId;

            string publishedFileId = string.Empty;
            try
            {
                if (mod.RootDir != null && mod.RootDir.Exists)
                {
                    string rootPath = mod.RootDir.FullName;
                    string[] candidates =
                    {
                        System.IO.Path.Combine(rootPath, "About", "PublishedFileId.txt"),
                        System.IO.Path.Combine(rootPath, "PublishedFileId.txt")
                    };

                    for (int i = 0; i < candidates.Length; i++)
                    {
                        if (!File.Exists(candidates[i]))
                            continue;

                        string value = File.ReadAllText(candidates[i]).Trim();
                        if (!value.NullOrEmpty())
                        {
                            publishedFileId = value;
                            break;
                        }
                    }
                }
            }
            catch (Exception)
            {
                // Workshop ID 파일을 읽을 수 없어도 모드 검색은 계속 동작해야 한다.
            }

            workshopPublishedFileIdCache[mod.PackageId] = publishedFileId;
            return publishedFileId;
        }
        
        // Workshop 모드는 Steam에 게시된 최신 설명문을 우선 표시한다.
        // Steam 조회가 완료되기 전이거나 실패하면 로컬 About.xml 설명으로 대체한다.
        private string GetModDescription(ModMetaData mod)
        {
            if (mod == null)
                return ManagerTranslation.Get("LMM_0061");

            string description = mod.Description;
            if (mod.OnSteamWorkshop)
            {
                description = WorkshopPreviewGallery.GetDescription(
                    GetCachedWorkshopId(mod), description);
            }

            if (description.NullOrEmpty())
                return ManagerTranslation.Get("LMM_0061");

            return WebUtility.HtmlDecode(description);
        }

        private static string GetModVersionText(ModMetaData mod)
                {
                    if (mod == null)
                        return string.Empty;
        
                    string[] candidateNames = { "Version", "ModVersion", "CurrentVersion", "WorkshopVersion" };
                    foreach (string propertyName in candidateNames)
                    {
                        object value = ReadMetadataValue(mod, propertyName);
                        string text = value == null ? null : value.ToString();
                        if (!text.NullOrEmpty())
                            return text;
                    }
        
                    return string.Empty;
                }
        
        private static string GetSupportedGameVersionText(ModMetaData mod)
                {
                    if (mod == null)
                        return string.Empty;
        
                    // RimWorld는 About.xml의 supportedVersions를 내부 메타데이터에서
                    // Version 목록으로 파싱해 SupportedVersionsReadOnly로 공개한다.
                    // supportedVersions 원본 필드는 ModMetaData가 아니라 내부 meta 객체에 있다.
                    List<Version> supportedVersions = mod.SupportedVersionsReadOnly;
                    if (supportedVersions == null || supportedVersions.Count == 0)
                        return string.Empty;
        
                    return string.Join(", ", supportedVersions
                        .Where(version => version != null)
                        .Select(version => version.ToString())
                        .ToArray());
                }
        
        private static string GetDependencyText(ModMetaData mod)
                {
                    if (mod == null)
                        return string.Empty;
        
                    List<string> dependencyNames = new List<string>();
                    foreach (string propertyName in new[] { "Dependencies", "LoadBefore", "LoadAfter", "RequiredMods" })
                    {
                        object value = ReadMetadataValue(mod, propertyName);
                        if (value == null)
                            continue;
        
                        if (value is IEnumerable enumerable && !(value is string))
                        {
                            foreach (object item in enumerable)
                            {
                                if (item != null && !item.ToString().NullOrEmpty())
                                    dependencyNames.Add(item.ToString());
                            }
                            continue;
                        }
        
                        string text = value.ToString();
                        if (!text.NullOrEmpty())
                            dependencyNames.Add(text);
                    }
        
                    if (dependencyNames.Count == 0)
                        return string.Empty;
        
                    return string.Join(", ", dependencyNames.Distinct(StringComparer.OrdinalIgnoreCase));
                }
        
        private static string GetWorkshopUrl(ModMetaData mod)
                {
                    // Workshop 링크는 전용 메타데이터 또는 게시물 ID로만 만든다.
                    // ModMetaData.Url은 제작자 웹사이트이므로 절대 Workshop 링크로 사용하지 않는다.
                    return GetSteamWorkshopPageUrl(mod);
                }

        private static string GetWorkshopMetadataUrl(ModMetaData mod)
                {
                    if (mod == null)
                        return string.Empty;

                    string[] propertyNames =
                    {
                        "WorkshopUri",
                        "WorkshopUrl",
                        "WorkshopPage",
                        "SteamWorkshopUrl"
                    };

                    for (int i = 0; i < propertyNames.Length; i++)
                    {
                        object value = ReadMetadataValue(mod, propertyNames[i]);
                        string text = value == null ? string.Empty : value.ToString();
                        if (text.NullOrEmpty())
                            continue;

                        Uri uri;
                        if (!Uri.TryCreate(text.Trim(), UriKind.Absolute, out uri))
                            continue;

                        bool steamWebPage =
                            (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) &&
                            string.Equals(uri.Host, "steamcommunity.com", StringComparison.OrdinalIgnoreCase) &&
                            (uri.AbsolutePath.StartsWith("/sharedfiles/filedetails", StringComparison.OrdinalIgnoreCase) ||
                             uri.AbsolutePath.StartsWith("/workshop/filedetails", StringComparison.OrdinalIgnoreCase));

                        bool steamDeepLink =
                            string.Equals(uri.Scheme, "steam", StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(uri.Host, "url", StringComparison.OrdinalIgnoreCase) &&
                            uri.AbsolutePath.StartsWith("/CommunityFilePage/", StringComparison.OrdinalIgnoreCase);

                        if (steamWebPage || steamDeepLink)
                            return text.Trim();
                    }

                    return string.Empty;
                }

        private static string GetSteamWorkshopPageUrl(ModMetaData mod)
                {
                    if (mod == null)
                        return string.Empty;

                    ulong workshopId = GetWorkshopItemId(mod);
                    if (workshopId > 0UL)
                        return "https://steamcommunity.com/sharedfiles/filedetails/?id=" + workshopId;

                    return GetWorkshopMetadataUrl(mod);
                }
        
        private int DrawWorkshopGallery(
                    Rect inner,
                    ref float y,
                    IReadOnlyList<WorkshopPreviewGallery.GalleryImage> images,
                    bool pointerInsideViewport)
                {
                    if (images == null || images.Count == 0)
                        return -1;
        
                    const float cellWidth = 106f;
                    const float galleryHeight = 76f;
                    float contentWidth = Mathf.Max(inner.width, images.Count * cellWidth);
                    float horizontalScrollbarHeight = contentWidth > inner.width
                        ? ManagerUiMetrics.HorizontalScrollbarHeight
                        : 0f;
                    Rect galleryRect = new Rect(inner.x, y, inner.width,
                        galleryHeight + horizontalScrollbarHeight);
                    Rect viewRect = new Rect(0f, 0f, contentWidth, galleryHeight);
                    Widgets.BeginScrollView(galleryRect, ref workshopGalleryScroll, viewRect);
                    int hoveredIndex = -1;
                    for (int i = 0; i < images.Count; i++)
                    {
                        Rect imageRect = new Rect(i * cellWidth, 0f, cellWidth - 6f,
                            galleryHeight - 4f);
                        bool hovered = pointerInsideViewport && Mouse.IsOver(imageRect);
                        if (hovered)
                        {
                            hoveredIndex = i;
                            Widgets.DrawBoxSolid(imageRect, new Color(0.32f, 0.27f, 0.18f, 1f));
                        }
                        Texture2D texture = hovered
                            ? WorkshopPreviewGallery.GetTexture(images[i], Time.realtimeSinceStartup)
                            : WorkshopPreviewGallery.GetStillTexture(images[i]);
                        if (texture != null)
                            GUI.DrawTexture(imageRect, texture, ScaleMode.ScaleToFit);
                        if (hovered)
                            Widgets.DrawBox(imageRect);
                    }
                    Widgets.EndScrollView();
                    y += galleryRect.height + 6f;
                    return hoveredIndex;
                }
        
        /// <summary>
        /// ModMetaData 또는 내부 Workshop 메타데이터에서 마지막 업데이트 시각을 읽는다.
        /// 게임 버전별 필드 차이를 고려해 Reflection으로 후보 이름을 순서대로 확인한다.
        /// </summary>
        private static DateTime GetModLastUpdatedUtc(ModMetaData mod)
        {
            if (mod == null)
                return DateTime.MinValue;

            string[] candidateNames =
            {
                "LastUpdated", "UpdatedAt", "TimeUpdated", "DateUpdated",
                "LastUpdate", "UpdateDate", "LastModified", "WorkshopUpdatedAt",
                "TimeUpdatedUtc", "LastUpdatedUtc"
            };

            for (int i = 0; i < candidateNames.Length; i++)
            {
                object value = ReadMetadataValue(mod, candidateNames[i]);
                DateTime parsed;
                if (TryConvertUpdateTime(value, out parsed))
                    return parsed;
            }

            // 일부 버전에서는 업데이트 정보가 중첩된 Workshop 상세 객체에 보관된다.
            string[] containerNames =
            {
                "PublishedFileDetails", "WorkshopDetails", "WorkshopItem",
                "PublishedFile", "SteamItem"
            };
            for (int i = 0; i < containerNames.Length; i++)
            {
                object container = ReadMetadataValue(mod, containerNames[i]);
                if (container == null)
                    continue;

                for (int j = 0; j < candidateNames.Length; j++)
                {
                    object value = ReadMetadataValue(container, candidateNames[j]);
                    DateTime parsed;
                    if (TryConvertUpdateTime(value, out parsed))
                        return parsed;
                }
            }

            // RimWorld ModMetaData 자체에는 Workshop 게시물의 갱신 시각이 노출되지 않는다.
            // 따라서 별도 날짜 정보가 없으면 설치 폴더의 최종 수정 시각을 보조 기준으로 사용한다.
            try
            {
                if (mod.RootDir != null && mod.RootDir.Exists)
                    return mod.RootDir.LastWriteTimeUtc;
            }
            catch (Exception)
            {
                // 접근할 수 없는 폴더는 날짜 미확인으로 취급한다.
            }

            return DateTime.MinValue;
        }

        private static bool TryConvertUpdateTime(object value, out DateTime utc)
        {
            utc = DateTime.MinValue;
            if (value == null)
                return false;

            if (value is DateTime)
            {
                DateTime dateTime = (DateTime)value;
                utc = dateTime.Kind == DateTimeKind.Utc
                    ? dateTime
                    : dateTime.ToUniversalTime();
                return utc > DateTime.MinValue;
            }

            if (value is DateTimeOffset)
            {
                utc = ((DateTimeOffset)value).UtcDateTime;
                return true;
            }

            string text = value.ToString();
            if (text.NullOrEmpty())
                return false;

            DateTime date;
            if (DateTime.TryParse(text, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal |
                System.Globalization.DateTimeStyles.AdjustToUniversal, out date))
            {
                utc = date;
                return true;
            }

            double timestamp;
            if (!double.TryParse(text, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out timestamp))
                return false;

            try
            {
                // Steam 시간 값은 Unix 초 또는 밀리초로 제공될 수 있다.
                utc = timestamp >= 1000000000000d
                    ? DateTimeOffset.FromUnixTimeMilliseconds((long)timestamp).UtcDateTime
                    : DateTimeOffset.FromUnixTimeSeconds((long)timestamp).UtcDateTime;
                return true;
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }
        }

        private static object ReadMetadataValue(object mod, string name)
                {
                    if (mod == null || name.NullOrEmpty())
                        return null;
        
                    try
                    {
                        const BindingFlags flags =
                            BindingFlags.Instance |
                            BindingFlags.Public |
                            BindingFlags.NonPublic;
        
                        Type type = mod.GetType();
                        PropertyInfo property = type.GetProperties(flags)
                            .FirstOrDefault(candidate =>
                                string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase) &&
                                candidate.GetIndexParameters().Length == 0 &&
                                candidate.GetGetMethod(true) != null);
                        if (property != null)
                            return property.GetValue(mod, null);
        
                        FieldInfo field = type.GetField(name, flags | BindingFlags.IgnoreCase);
                        return field != null ? field.GetValue(mod) : null;
                    }
                    catch (Exception)
                    {
                        // 게임 버전이나 모드별 메타데이터 구현 차이로 Reflection이 실패해도
                        // 모드 관리자 화면 전체가 중단되지 않도록 해당 값만 사용할 수 없는 것으로 처리한다.
                        return null;
                    }
                }
        
        private static void OpenUrl(string url)
                {
                    if (url.NullOrEmpty())
                        return;
        
                    try
                    {
                        Process.Start(new ProcessStartInfo(url)
                        {
                            UseShellExecute = true
                        });
                    }
                    catch (Exception)
                    {
                        Messages.Message(ManagerTranslation.Get("LMM_0011"), MessageTypeDefOf.RejectInput);
                    }
                }
    }
}
