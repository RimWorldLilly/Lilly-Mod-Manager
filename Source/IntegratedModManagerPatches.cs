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

    // Pawn Editor가 같은 메인 메뉴 레이아웃을 제공하는지 확인한다.
    // 함께 설치된 경우 두 모드가 MainMenuDrawer/OptionListingUtility를 중복 변경하지 않게 한다.
    internal static class MainMenuHarmonyCompatibility
    {
        internal static bool HasPawnEditorPrefix(
            MethodBase originalMethod,
            string methodName)
        {
            if (originalMethod == null)
                return false;

            var patchInfo = Harmony.GetPatchInfo(originalMethod);
            return patchInfo != null &&
                patchInfo.Prefixes != null &&
                patchInfo.Prefixes.Any(patch =>
                    patch.PatchMethod != null &&
                    patch.PatchMethod.Name == methodName &&
                    patch.PatchMethod.DeclaringType != null &&
                    patch.PatchMethod.DeclaringType.FullName ==
                        "PawnEditor.PawnEditorTitleSandbox");
        }
    }

    // 메인 메뉴 옵션 영역을 확장한다. Pawn Editor가 설치되어 있으면 그쪽의 동일한
    // 확장 처리를 사용해 두 Prefix가 좌표를 누적 변경하지 않도록 한다.
    [HarmonyPatch(typeof(RimWorld.MainMenuDrawer), "DoMainMenuControls")]
    internal static class MainMenuDrawer_ModManagerMenuLayout_Patch
    {
        private const float MainMenuExtraWidth = 60f;
        private const float MainMenuExtraHeight = 80f;
        private const float MainMenuColumnWidth = 230f;
        private const float InGameButtonSpacing = 8f;
        private const float InGameButtonHeight = 42f;

        private static readonly FieldInfo WebBackgroundYMaxField =
            AccessTools.Field(
                typeof(RimWorld.MainMenuDrawer),
                "webBackgroundYMax");

        private static readonly FieldInfo WebRectField =
            AccessTools.Field(
                typeof(RimWorld.MainMenuDrawer),
                "webRect");

        [HarmonyPriority(Priority.First)]
        private static void Prefix(
            ref UnityEngine.Rect __0,
            MethodBase __originalMethod)
        {
            if (Current.ProgramState != ProgramState.Entry ||
                Current.Game != null ||
                MainMenuHarmonyCompatibility.HasPawnEditorPrefix(
                    __originalMethod,
                    "ExpandMainMenuControls"))
                return;

            __0.x -= MainMenuExtraWidth;
            __0.width += MainMenuExtraWidth;

            // 위쪽으로 영역을 넓혀 하단의 확장 스트립과 겹치지 않게 한다.
            float extraHeight = UnityEngine.Mathf.Min(
                MainMenuExtraHeight,
                UnityEngine.Mathf.Max(0f, __0.y - 20f));
            __0.y -= extraHeight;
            __0.height += extraHeight;
        }

        // 게임 중에는 타이틀 화면의 Mods 옵션 목록이 없으므로 기존 오른쪽 링크 열 아래에 둔다.
        private static void Postfix(UnityEngine.Rect __0)
        {
            if (Current.ProgramState != ProgramState.Playing ||
                WebBackgroundYMaxField == null ||
                WebRectField == null)
                return;

            object yMaxValue = WebBackgroundYMaxField.GetValue(null);
            if (!(yMaxValue is float))
                return;

            object webRectValue = WebRectField.GetValue(null);
            if (!(webRectValue is UnityEngine.Rect))
                return;

            UnityEngine.Rect webRect = (UnityEngine.Rect)webRectValue;
            UnityEngine.Rect buttonRect = new UnityEngine.Rect(
                __0.x + webRect.x,
                __0.y + (float)yMaxValue + InGameButtonSpacing,
                webRect.width,
                InGameButtonHeight);

            string managerLabel = ManagerTranslation.Get("LMM_0228");
            if (managerLabel.NullOrEmpty() || managerLabel == "LMM_0228")
                managerLabel = "Mod Manager";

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

    // 타이틀 화면의 기본 옵션 목록에 Mod Manager를 Mods 바로 앞에 삽입하고,
    // Pawn Editor가 없을 때는 동일한 230px/30px/5px/스크롤 레이아웃을 직접 그린다.
    [HarmonyPatch(typeof(OptionListingUtility), nameof(OptionListingUtility.DrawOptionListing))]
    internal static class OptionListingUtility_ModManagerTitleMenu_Patch
    {
        private const float MainMenuColumnWidth = 230f;
        private const float MainMenuButtonHeight = 30f;
        private const float MainMenuOptionSpacing = 5f;

        private static UnityEngine.Vector2 mainMenuScrollPosition;

        [HarmonyPriority(Priority.First)]
        private static bool Prefix(
            UnityEngine.Rect rect,
            List<ListableOption> optList,
            ref float __result,
            MethodBase __originalMethod)
        {
            if (Current.ProgramState != ProgramState.Entry ||
                Current.Game != null ||
                optList.NullOrEmpty() ||
                !optList.Any(option =>
                    option?.label == "NewColony".Translate().ToString()))
                return true;

            string managerLabel = ManagerTranslation.Get("LMM_0228");
            if (managerLabel.NullOrEmpty() || managerLabel == "LMM_0228")
                managerLabel = "Mod Manager";

            string modsLabel = "Mods".Translate().ToString();
            int modsIndex = optList.FindIndex(option =>
                option != null && option.label == modsLabel);

            // 다른 메뉴/모드가 기본 Mods 항목을 제공하지 않는 경우 원본 동작을 보존한다.
            if (modsIndex < 0)
                return true;

            int managerIndex = optList.FindIndex(option =>
                option != null && option.label == managerLabel);

            if (managerIndex < 0)
            {
                optList.Insert(
                    modsIndex,
                    new ListableOption(
                        managerLabel,
                        IntegratedModManagerStartup.OpenModManager));
            }
            else if (managerIndex > modsIndex)
            {
                ListableOption managerOption = optList[managerIndex];
                optList.RemoveAt(managerIndex);
                optList.Insert(modsIndex, managerOption);
            }

            // Pawn Editor가 활성 상태면 두 모드의 옵션을 포함한 목록을 그쪽 스크롤 뷰에 맡긴다.
            if (MainMenuHarmonyCompatibility.HasPawnEditorPrefix(
                __originalMethod,
                "DrawMainMenuOptions"))
                return true;

            rect.width = MainMenuColumnWidth;
            UpdateWebLinksColumn();

            // 스크롤바가 생겨도 버튼 텍스트 폭이 바뀌지 않도록 오른쪽 여백을 확보한다.
            float buttonWidth = UnityEngine.Mathf.Max(100f, rect.width - 20f);
            float contentHeight = 0f;
            int optionCount = 0;

            foreach (ListableOption option in optList)
            {
                if (option == null)
                    continue;

                float labelHeight = Text.CalcHeight(
                    option.label ?? string.Empty,
                    buttonWidth);
                contentHeight +=
                    UnityEngine.Mathf.Max(MainMenuButtonHeight, labelHeight) +
                    MainMenuOptionSpacing;
                optionCount++;
            }

            if (optionCount > 0)
                contentHeight -= MainMenuOptionSpacing;

            UnityEngine.Rect viewRect = new UnityEngine.Rect(
                0f,
                0f,
                buttonWidth,
                UnityEngine.Mathf.Max(rect.height, contentHeight));

            Widgets.BeginScrollView(
                rect,
                ref mainMenuScrollPosition,
                viewRect,
                true);

            float y = 0f;
            foreach (ListableOption option in optList)
            {
                if (option == null)
                    continue;

                float previousMinHeight = option.minHeight;
                float optionHeight;
                try
                {
                    option.minHeight = MainMenuButtonHeight;
                    optionHeight = option.DrawOption(
                        new UnityEngine.Vector2(0f, y),
                        buttonWidth);
                }
                finally
                {
                    option.minHeight = previousMinHeight;
                }

                y += optionHeight + MainMenuOptionSpacing;
            }

            Widgets.EndScrollView();
            __result = contentHeight;
            return false;
        }

        private static void UpdateWebLinksColumn()
        {
            // 넓어진 기본 옵션 열과 오른쪽 링크 열이 겹치지 않도록 Pawn Editor와 같은 위치로 이동.
            FieldInfo webRectField = AccessTools.Field(
                typeof(RimWorld.MainMenuDrawer),
                "webRect");
            if (webRectField == null)
                return;

            object webRectValue = webRectField.GetValue(null);
            if (!(webRectValue is UnityEngine.Rect))
                return;

            UnityEngine.Rect webRect = (UnityEngine.Rect)webRectValue;
            webRect.x = MainMenuColumnWidth + 17f;
            webRectField.SetValue(null, webRect);
        }
    }

}