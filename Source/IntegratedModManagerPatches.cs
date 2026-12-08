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

    // 메인 메뉴 오른쪽 링크 열의 언어 선택 버튼 아래에 모드 관리자 버튼을 그린다.
    // 바닐라 메인 메뉴의 Mods 항목 목록과 기존 버튼 동작은 수정하지 않는다.
    [HarmonyPatch(typeof(RimWorld.MainMenuDrawer), "DoMainMenuControls")]
    internal static class MainMenuDrawer_DoMainMenuControls_ModManager_Patch
    {
        private const float WebColumnX = 187f;
        private const float WebColumnWidth = 145f;
        private const float LanguageButtonTopPadding = 10f;
        private const float LanguageButtonHeight = 50f;
        private const float ButtonSpacing = 7f;

        // RimWorld 1.7 MainMenuDrawer의 언어 선택 버튼 위치 계산에 사용되는 비공개 필드.
        private static readonly FieldInfo WebBackgroundYMaxField =
            AccessTools.Field(
                typeof(RimWorld.MainMenuDrawer),
                "webBackgroundYMax");

        private static void Postfix(UnityEngine.Rect __0)
        {
            if (Current.ProgramState != ProgramState.Entry ||
                WebBackgroundYMaxField == null)
            {
                return;
            }

            object fieldValue = WebBackgroundYMaxField.GetValue(null);
            if (!(fieldValue is float))
                return;

            string managerLabel = ManagerTranslation.Get("LMM_0228");
            if (managerLabel.NullOrEmpty() || managerLabel == "LMM_0228")
                managerLabel = "Mod Manager";

            // 바닐라 언어 선택 버튼은 webBackgroundYMax + 10 위치에서
            // 50px 높이로 그려지므로 그 아래에 7px 간격을 두고 배치한다.
            float languageButtonY =
                __0.y +
                (float)fieldValue +
                LanguageButtonTopPadding;

            UnityEngine.Rect buttonRect = new UnityEngine.Rect(
                __0.x + WebColumnX,
                languageButtonY + LanguageButtonHeight + ButtonSpacing,
                WebColumnWidth,
                LanguageButtonHeight);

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
