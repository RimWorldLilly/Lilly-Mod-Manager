using System;
using System.Collections.Generic;
using System.Reflection;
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
