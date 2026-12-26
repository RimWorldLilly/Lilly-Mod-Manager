using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using System.Text;
using System.Xml;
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
            string phase = "초기화";
            string previousPhase = ModMetaDataTraceContext.RefreshPhase;

            try
            {
                const BindingFlags flags =
                    BindingFlags.Static |
                    BindingFlags.Public |
                    BindingFlags.NonPublic;

                // 1. 창작마당 구독 모드 목록 갱신
                phase = "Verse.Steam.WorkshopItems.RebuildItemsList";
                ModMetaDataTraceContext.RefreshPhase = phase;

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
                phase = "Verse.ModLister.RebuildModList";
                ModMetaDataTraceContext.RefreshPhase = phase;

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
                        "[Lilly Mod Manager] 모드 목록 갱신 함수를 찾지 못했습니다. " +
                        "WorkshopItems 타입 존재 여부: " +
                        (workshopItemsType != null));
                }

                return refreshed;
            }
            catch (Exception exception)
            {
                Log.Warning(
                    "[Lilly Mod Manager] 모드 목록 갱신 실패." +
                    Environment.NewLine +
                    "실패 단계: " + phase +
                    Environment.NewLine +
                    ModMetaDataTraceContext.Describe() +
                    Environment.NewLine +
                    ModMetaDataTraceContext.DescribeXmlContext() +
                    Environment.NewLine +
                    "예외:" + Environment.NewLine +
                    exception);
                return false;
            }
            finally
            {
                ModMetaDataTraceContext.RefreshPhase = previousPhase;
            }
        }
    }

    // ModMetaData와 XML 역직렬화의 현재 처리 대상을 스레드 단위로 추적한다.
    internal static class ModMetaDataTraceContext
    {
        [ThreadStatic]
        private static ModMetaData current;

        [ThreadStatic]
        private static XmlNode currentXmlNode;

        [ThreadStatic]
        private static string currentXmlTargetType;

        [ThreadStatic]
        private static string currentXmlMethod;

        [ThreadStatic]
        private static string currentRefreshPhase;

        internal static ModMetaData Current
        {
            get { return current; }
            set { current = value; }
        }

        internal static string RefreshPhase
        {
            get { return currentRefreshPhase; }
            set { currentRefreshPhase = value; }
        }

        internal static XmlTraceState PushXmlContext(
            MethodBase method,
            object[] args)
        {
            XmlTraceState state = new XmlTraceState(
                currentXmlNode,
                currentXmlTargetType,
                currentXmlMethod);

            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    XmlNode node = args[i] as XmlNode;
                    if (node != null)
                    {
                        currentXmlNode = node;
                        break;
                    }
                }
            }

            if (method != null)
            {
                currentXmlMethod =
                    (method.DeclaringType == null
                        ? "(알 수 없는 타입)"
                        : method.DeclaringType.FullName) +
                    "." + method.Name;

                if (method.IsGenericMethod)
                {
                    currentXmlTargetType = string.Join(
                        ", ",
                        method.GetGenericArguments().Select(
                            type => type.FullName ?? type.Name));
                }
                else
                {
                    MethodInfo methodInfo = method as MethodInfo;
                    currentXmlTargetType =
                        methodInfo == null || methodInfo.ReturnType == null
                            ? "(비제네릭)"
                            : methodInfo.ReturnType.FullName;
                }
            }

            return state;
        }

        internal static void RestoreXmlContext(XmlTraceState state)
        {
            if (state == null)
                return;

            currentXmlNode = state.PreviousNode;
            currentXmlTargetType = state.PreviousTargetType;
            currentXmlMethod = state.PreviousMethod;
        }

        internal static string Describe()
        {
            string phase = currentRefreshPhase.NullOrEmpty()
                ? "(모드 목록 갱신 단계 외부)"
                : currentRefreshPhase;

            if (current == null)
            {
                return "갱신 단계: " + phase +
                    Environment.NewLine +
                    "현재 모드 정보: 확인할 수 없음";
            }

            string rootDir = ReadMember(current, "RootDir");
            string aboutPath = rootDir == "(알 수 없음)" || rootDir.NullOrEmpty()
                ? "(경로 확인 불가)"
                : rootDir.TrimEnd('/', '\\') + "/About/About.xml";

            return "갱신 단계: " + phase +
                Environment.NewLine +
                "모드: " + ReadMember(current, "Name") +
                Environment.NewLine +
                "PackageId: " + ReadMember(current, "PackageId") +
                Environment.NewLine +
                "모드 폴더: " + rootDir +
                Environment.NewLine +
                "About.xml: " + aboutPath;
        }

        internal static string DescribeXmlContext()
        {
            if (currentXmlNode == null)
            {
                return "XML 변환 정보: 확인할 수 없음";
            }

            string xml;
            try
            {
                xml = currentXmlNode.OuterXml;
                if (xml.NullOrEmpty())
                    xml = currentXmlNode.Value ?? currentXmlNode.InnerText ?? "";
            }
            catch (Exception exception)
            {
                xml = "(XML 내용 추출 실패: " + exception.GetType().Name + ")";
            }

            if (xml.Length > 1600)
                xml = xml.Substring(0, 1600) + "... (생략)";

            return "XML 변환 메서드: " + (currentXmlMethod ?? "(알 수 없음)") +
                Environment.NewLine +
                "변환 대상 타입: " + (currentXmlTargetType ?? "(알 수 없음)") +
                Environment.NewLine +
                "XML 노드 경로: " + GetNodePath(currentXmlNode) +
                Environment.NewLine +
                "XML 노드 내용: " + xml;
        }

        internal static string DescribeLogArguments(object[] args)
        {
            if (args == null || args.Length == 0)
                return "(로그 인자 없음)";

            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < args.Length; i++)
            {
                builder.Append("인자 [");
                builder.Append(i);
                builder.AppendLine("]:");
                AppendArgument(builder, args[i], 0);
            }

            return builder.ToString();
        }

        internal static bool IsStringDeserializationFailure(object[] args)
        {
            string details = DescribeLogArguments(args);
            return details.IndexOf(
                    "Cannot dynamically create an instance of type 'System.String'",
                    StringComparison.Ordinal) >= 0 ||
                details.IndexOf(
                    "Uninitialized Strings cannot be created",
                    StringComparison.Ordinal) >= 0;
        }

        private static void AppendArgument(
            StringBuilder builder,
            object value,
            int depth)
        {
            if (value == null)
            {
                builder.AppendLine("  (null)");
                return;
            }

            Exception exception = value as Exception;
            if (exception != null)
            {
                builder.AppendLine(exception.ToString());
                return;
            }

            string text = value as string;
            if (text != null)
            {
                builder.AppendLine("  " + text);
                return;
            }

            System.Collections.IEnumerable enumerable =
                value as System.Collections.IEnumerable;

            if (enumerable != null && depth < 3)
            {
                int count = 0;
                foreach (object item in enumerable)
                {
                    if (count >= 20)
                    {
                        builder.AppendLine("  ... (나머지 인자 생략)");
                        break;
                    }

                    builder.Append("  항목 [");
                    builder.Append(count);
                    builder.Append("]: ");
                    AppendArgument(builder, item, depth + 1);
                    count++;
                }
                return;
            }

            try
            {
                builder.AppendLine("  " + value);
            }
            catch (Exception formatException)
            {
                builder.AppendLine(
                    "  (ToString 실패: " + formatException.GetType().Name + ")");
            }
        }

        private static string GetNodePath(XmlNode node)
        {
            try
            {
                List<string> names = new List<string>();
                XmlNode currentNode = node;
                while (currentNode != null)
                {
                    if (currentNode.NodeType == XmlNodeType.Element)
                        names.Add(currentNode.Name);
                    currentNode = currentNode.ParentNode;
                }

                names.Reverse();
                return "/" + string.Join("/", names);
            }
            catch
            {
                return "(노드 경로 추출 실패)";
            }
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

    internal sealed class XmlTraceState
    {
        internal readonly XmlNode PreviousNode;
        internal readonly string PreviousTargetType;
        internal readonly string PreviousMethod;

        internal XmlTraceState(
            XmlNode previousNode,
            string previousTargetType,
            string previousMethod)
        {
            PreviousNode = previousNode;
            PreviousTargetType = previousTargetType;
            PreviousMethod = previousMethod;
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
            if (__exception != null)
            {
                Log.Warning(
                    "[Lilly Mod Manager] ModMetaData.Init에서 예외가 전파되었습니다." +
                    Environment.NewLine +
                    ModMetaDataTraceContext.Describe() +
                    Environment.NewLine +
                    ModMetaDataTraceContext.DescribeXmlContext() +
                    Environment.NewLine +
                    __exception);
            }

            ModMetaDataTraceContext.Current = __state;
            return __exception;
        }
    }

    // ObjectFromXml의 재귀 호출마다 현재 XML 노드와 변환 대상 타입을 추적한다.
    [HarmonyPatch]
    internal static class DirectXmlToObject_TraceContext_Patch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            const BindingFlags flags =
                BindingFlags.Static |
                BindingFlags.Public |
                BindingFlags.NonPublic;

            Type xmlType = typeof(ModLister).Assembly.GetType(
                "Verse.DirectXmlToObject");

            if (xmlType == null)
                yield break;

            foreach (MethodInfo method in xmlType.GetMethods(flags))
            {
                if (method.Name == "ObjectFromXml" ||
                    method.Name == "ObjectFromXmlReflection")
                    yield return method;
            }
        }

        private static void Prefix(
            object[] __args,
            MethodBase __originalMethod,
            out XmlTraceState __state)
        {
            __state = ModMetaDataTraceContext.PushXmlContext(
                __originalMethod,
                __args);
        }

        private static Exception Finalizer(
            Exception __exception,
            XmlTraceState __state)
        {
            ModMetaDataTraceContext.RestoreXmlContext(__state);
            return __exception;
        }
    }

    // System.String 역직렬화 실패만 Error에서 Warning으로 낮춘다.
    // 예외가 첫 번째 문자열이 아닌 별도 인자로 전달되는 형식도 검사한다.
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
            if (!ModMetaDataTraceContext.IsStringDeserializationFailure(__args))
                return true;

            Log.Warning(
                "[Lilly Mod Manager] XML 문자열 역직렬화 오류 감지." +
                Environment.NewLine +
                ModMetaDataTraceContext.Describe() +
                Environment.NewLine +
                ModMetaDataTraceContext.DescribeXmlContext() +
                Environment.NewLine +
                "원본 Log.Error 인자:" +
                Environment.NewLine +
                ModMetaDataTraceContext.DescribeLogArguments(__args));

            // 해당 System.String 역직렬화 오류만 원본 Error 로그 출력을 대체한다.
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