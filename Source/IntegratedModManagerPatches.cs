using System;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using HarmonyLib;
using Verse;

namespace Lilly.IntegratedModManager
{
    [StaticConstructorOnStartup]
    internal static class IntegratedModManagerStartup
    {
        static IntegratedModManagerStartup()
        {
            new Harmony("Lilly.IntegratedModManager")
                .PatchAll(Assembly.GetExecutingAssembly());
        }

        // 메인 메뉴의 별도 모드 관리자 버튼에서 호출한다.
        internal static void OpenModManager()
        {
            // 관리자 화면을 열기 전에 설치/구독 모드 목록을 갱신한다.
            RefreshModList();
            Find.WindowStack.Add(new IntegratedModManagerPage());
        }

        // 림월드의 설치된 모드 목록 갱신
        internal static bool RefreshModList()
        {
            bool refreshed = false;

            try
            {
                const BindingFlags flags =
                    BindingFlags.Static |
                    BindingFlags.Public |
                    BindingFlags.NonPublic;

                // 1. 창작마당 구독 모드 목록 갱신
                Type workshopItemsType =
                    typeof(ModLister).Assembly.GetType(
                        "Verse.Steam.WorkshopItems");

                MethodInfo rebuildWorkshopMethod =
                    workshopItemsType == null
                        ? null
                        : Array.Find(
                            workshopItemsType.GetMethods(flags),
                            method => method.Name == "RebuildItemsList" &&
                                method.GetParameters().Length == 0);

                if (rebuildWorkshopMethod != null)
                {
                    rebuildWorkshopMethod.Invoke(null, null);
                    refreshed = true;
                }

                // 2. 림월드의 실제 설치 모드 목록 갱신
                MethodInfo rebuildModMethod =
                    Array.Find(
                        typeof(ModLister).GetMethods(flags),
                        method => method.Name == "RebuildModList" &&
                            method.GetParameters().Length == 0);

                if (rebuildModMethod != null)
                {
                    rebuildModMethod.Invoke(null, null);
                    refreshed = true;
                }

                if (!refreshed)
                {
                    Log.Warning(
                        "[Lilly Mod Manager] 모드 목록 갱신 함수를 찾지 못했습니다.");
                }

                return refreshed;
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[Lilly Mod Manager] 모드 목록 갱신 실패: " +
                    exception);

                return false;
            }
        }
    }


    // XML 메타데이터를 읽는 동안 현재 모드를 추적한다.
    // DirectXmlToObject가 예외를 로그로만 남기는 경우에도 원본 About.xml을 식별할 수 있다.
    internal static class ModMetaDataTraceContext
    {
        [ThreadStatic]
        private static ModMetaData current;

        internal static ModMetaData Current
        {
            get { return current; }
            set { current = value; }
        }

        internal static string Describe()
        {
            if (current == null)
                return "현재 모드 정보: 확인할 수 없음";

            return "모드: " + ReadMember(current, "Name") +
                " | PackageId: " + ReadMember(current, "PackageId") +
                " | 경로: " + ReadMember(current, "RootDir");
        }

        private static string ReadMember(object instance, string memberName)
        {
            try
            {
                Type type = instance.GetType();
                PropertyInfo property = AccessTools.Property(type, memberName);
                if (property != null)
                {
                    object value = property.GetValue(instance, null);
                    if (value != null)
                        return value.ToString();
                }

                FieldInfo field = AccessTools.Field(type, memberName);
                if (field != null)
                {
                    object value = field.GetValue(instance);
                    if (value != null)
                        return value.ToString();
                }
            }
            catch
            {
                // 진단 정보 조회 실패가 원래 XML 파싱 흐름에 영향을 주지 않도록 한다.
            }

            return "(알 수 없음)";
        }
    }

    // ModMetaData.Init 실행 범위에서 현재 처리 중인 모드를 추적한다.
    [HarmonyPatch]
    internal static class ModMetaData_Init_TraceContext_Patch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            const BindingFlags flags =
                BindingFlags.Instance |
                BindingFlags.Public |
                BindingFlags.NonPublic;

            foreach (MethodInfo method in typeof(ModMetaData).GetMethods(flags))
            {
                if (method.Name == "Init")
                    yield return method;
            }
        }

        private static void Prefix(
            ModMetaData __instance,
            out ModMetaData __state)
        {
            __state = ModMetaDataTraceContext.Current;
            ModMetaDataTraceContext.Current = __instance;
        }

        private static Exception Finalizer(
            Exception __exception,
            ModMetaData __state)
        {
            ModMetaDataTraceContext.Current = __state;
            return __exception;
        }
    }

    // 특정 XML 문자열 역직렬화 오류만 Error에서 Warning으로 낮춘다.
    // 다른 Error 로그는 원래 동작과 등급을 그대로 유지한다.
    [HarmonyPatch]
    internal static class Log_Error_XmlStringDeserialization_Patch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            const BindingFlags flags =
                BindingFlags.Static |
                BindingFlags.Public |
                BindingFlags.NonPublic;

            foreach (MethodInfo method in typeof(Log).GetMethods(flags))
            {
                if (method.Name != "Error")
                    continue;

                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length > 0 &&
                    parameters[0].ParameterType == typeof(string))
                    yield return method;
            }
        }

        private static bool Prefix(object[] __args)
        {
            if (__args == null || __args.Length == 0)
                return true;

            string message = __args[0] as string;
            if (message == null ||
                (message.IndexOf(
                    "Cannot dynamically create an instance of type 'System.String'",
                    StringComparison.Ordinal) < 0 &&
                 message.IndexOf(
                    "Uninitialized Strings cannot be created",
                    StringComparison.Ordinal) < 0))
                return true;

            Log.Warning(
                "[Lilly Mod Manager] XML 문자열 역직렬화 경고. " +
                ModMetaDataTraceContext.Describe() +
                Environment.NewLine +
                "원본 예외 및 호출 스택:" +
                Environment.NewLine +
                message);

            // 이 특정 오류만 원본 Error 로그 출력을 대체한다.
            return false;
        }
    }

    // 메인 메뉴 및 게임 중 메뉴의 오른쪽 링크 열에 모드 관리자 버튼을 그린다.
    // 바닐라 왼쪽 메뉴의 Mods 항목과 기존 버튼 동작은 수정하지 않는다.
    [HarmonyPatch(typeof(RimWorld.MainMenuDrawer), "DoMainMenuControls")]
    internal static class MainMenuDrawer_DoMainMenuControls_ModManager_Patch
    {
        private const float LanguageButtonTopPadding = 10f;
        private const float LanguageButtonHeight = 50f;
        // 메인 메뉴에서는 언어 선택 버튼과 분리된 독립 영역을 확보한다.
        private const float MainMenuButtonSpacing = 28f;
        private const float MainMenuButtonHeight = 50f;
        private const float MainMenuButtonPanelPadding = 5f;
        private const float InGameButtonSpacing = 8f;
        private const float InGameButtonHeight = 42f;

        // RimWorld 1.7 MainMenuDrawer의 비공개 static 레이아웃 필드.
        private static readonly FieldInfo WebBackgroundYMaxField =
            AccessTools.Field(
                typeof(RimWorld.MainMenuDrawer),
                "webBackgroundYMax");

        private static readonly FieldInfo WebRectField =
            AccessTools.Field(
                typeof(RimWorld.MainMenuDrawer),
                "webRect");

        private static void Postfix(UnityEngine.Rect __0)
        {
            if (WebBackgroundYMaxField == null)
                return;

            object yMaxValue = WebBackgroundYMaxField.GetValue(null);
            if (!(yMaxValue is float))
                return;

            string managerLabel = ManagerTranslation.Get("LMM_0228");
            if (managerLabel.NullOrEmpty() || managerLabel == "LMM_0228")
                managerLabel = "Mod Manager";

            float webBackgroundYMax = (float)yMaxValue;
            UnityEngine.Rect buttonRect;

            if (Current.ProgramState == ProgramState.Entry)
            {
                // 메인 메뉴: 링크 목록의 실제 높이와 언어 선택 버튼 아래에
                // 별도 패널 공간을 두어 다른 모드가 언어 버튼 바로 아래에
                // 추가하는 버튼과 겹칠 가능성을 줄인다.
                float linkBottom = webBackgroundYMax;
                float languageBottom = linkBottom +
                    LanguageButtonTopPadding + LanguageButtonHeight;
                buttonRect = new UnityEngine.Rect(
                    __0.x + 187f,
                    __0.y + languageBottom + MainMenuButtonSpacing,
                    145f,
                    MainMenuButtonHeight);

                // 별도 영역을 배경으로 구분한다. 위치는 고정 화면 좌표가 아니라
                // 바닐라 링크 목록의 실제 렌더링 높이를 기준으로 계산한다.
                Widgets.DrawWindowBackground(
                    buttonRect.ExpandedBy(MainMenuButtonPanelPadding));
            }
            else if (Current.ProgramState == ProgramState.Playing)
            {
                // 게임 중 메뉴: 언어 선택 버튼이 없으므로 오른쪽 링크 목록 아래에 표시한다.
                if (WebRectField == null)
                    return;

                object webRectValue = WebRectField.GetValue(null);
                if (!(webRectValue is UnityEngine.Rect))
                    return;

                UnityEngine.Rect webRect = (UnityEngine.Rect)webRectValue;
                buttonRect = new UnityEngine.Rect(
                    __0.x + webRect.x,
                    __0.y + webBackgroundYMax + InGameButtonSpacing,
                    webRect.width,
                    InGameButtonHeight);
            }
            else
            {
                return;
            }

            if (Widgets.ButtonText(
                buttonRect,
                managerLabel,
                true,
                true,
                true,
                null))
            {
                IntegratedModManagerStartup.OpenModManager();
            }
        }
    }
}
