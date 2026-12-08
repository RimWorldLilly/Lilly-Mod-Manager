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

    // 바닐라 메인 메뉴의 Mods 항목 바로 아래에 관리자 진입 버튼을 추가한다.
    // 기존 바닐라 Mods 항목의 클릭 동작은 변경하지 않는다.
    [HarmonyPatch]
    internal static class OptionListingUtility_DrawOptionListing_ModManager_Patch
    {
        private static readonly BindingFlags InstanceFlags =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly FieldInfo OptionLabelField =
            typeof(ListableOption).GetField("label", InstanceFlags) ??
            typeof(ListableOption).GetField("Label", InstanceFlags);

        private static readonly PropertyInfo OptionLabelProperty =
            typeof(ListableOption).GetProperty("label", InstanceFlags) ??
            typeof(ListableOption).GetProperty("Label", InstanceFlags);

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(
                typeof(OptionListingUtility),
                "DrawOptionListing",
                new[] { typeof(UnityEngine.Rect), typeof(List<ListableOption>) });
        }

        private static void Prefix(List<ListableOption> __0)
        {
            // 메인 메뉴 외의 옵션 목록에는 영향을 주지 않는다.
            if (Current.ProgramState != ProgramState.Entry || __0 == null)
                return;

            string vanillaModsLabel = "Mods".Translate().ToString();
            string managerLabel = ManagerTranslation.Get("LMM_0228");

            int modsIndex = -1;
            for (int i = 0; i < __0.Count; i++)
            {
                if (string.Equals(
                    GetOptionLabel(__0[i]),
                    vanillaModsLabel,
                    StringComparison.OrdinalIgnoreCase))
                {
                    modsIndex = i;
                    break;
                }
            }

            if (modsIndex < 0)
                return;

            // 같은 목록에 이미 추가되어 있다면 중복 삽입하지 않는다.
            for (int i = 0; i < __0.Count; i++)
            {
                if (string.Equals(
                    GetOptionLabel(__0[i]),
                    managerLabel,
                    StringComparison.OrdinalIgnoreCase))
                    return;
            }

            __0.Insert(
                modsIndex + 1,
                new ListableOption(
                    managerLabel,
                    IntegratedModManagerStartup.OpenModManager,
                    null));
        }

        private static string GetOptionLabel(ListableOption option)
        {
            if (option == null)
                return null;

            object labelValue = OptionLabelField != null
                ? OptionLabelField.GetValue(option)
                : null;

            if (labelValue == null && OptionLabelProperty != null)
                labelValue = OptionLabelProperty.GetValue(option, null);

            return labelValue == null ? null : labelValue.ToString();
        }
    }
}
