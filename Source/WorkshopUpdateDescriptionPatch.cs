using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace Lilly.IntegratedModManager
{
    /// <summary>
    /// RimWorld 1.7 only assigns the Workshop description when creating a new item.
    /// Existing item updates skip SetItemDescription, so explicitly apply the mod's
    /// current About.xml description before SubmitItemUpdate is called.
    /// </summary>
    [HarmonyPatch]
    internal static class WorkshopUpdateDescriptionPatch
    {
        private const BindingFlags StaticFlags =
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private const BindingFlags InstanceFlags =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static MethodBase TargetMethod()
        {
            Type workshopType = typeof(ModMetaData).Assembly.GetType("Verse.Steam.Workshop");
            if (workshopType == null)
                return null;

            MethodInfo[] methods = workshopType.GetMethods(StaticFlags);
            for (int i = 0; i < methods.Length; i++)
            {
                if (methods[i].Name != "SetWorkshopItemDataFrom")
                    continue;

                ParameterInfo[] parameters = methods[i].GetParameters();
                if (parameters.Length == 3 &&
                    parameters[2].ParameterType == typeof(bool))
                    return methods[i];
            }

            return null;
        }

        // This method runs after RimWorld sets the title, tags, preview, and content.
        // For updates (creating == false), set the description before the caller submits
        // the same UGC update handle to Steam.
        private static void Postfix(object[] __args)
        {
            if (__args == null || __args.Length < 3 ||
                !(__args[2] is bool creating) || creating)
                return;

            object updateHandle = __args[0];
            object workshopHook = __args[1];
            if (updateHandle == null || workshopHook == null)
                return;

            try
            {
                PropertyInfo descriptionProperty = workshopHook.GetType().GetProperty(
                    "Description", InstanceFlags);
                if (descriptionProperty == null)
                {
                    Log.Error("[Lilly Mod Manager] Workshop description property was not found.");
                    return;
                }

                string description = descriptionProperty.GetValue(workshopHook, null) as string
                    ?? string.Empty;

                Type steamUgcType = FindSteamUgcType();
                if (steamUgcType == null)
                {
                    Log.Error("[Lilly Mod Manager] SteamUGC type was not found while updating Workshop description.");
                    return;
                }

                MethodInfo setDescriptionMethod = FindSetDescriptionMethod(
                    steamUgcType, updateHandle);
                if (setDescriptionMethod == null)
                {
                    Log.Error("[Lilly Mod Manager] SteamUGC.SetItemDescription method was not found.");
                    return;
                }

                object result = setDescriptionMethod.Invoke(
                    null, new object[] { updateHandle, description });

                if (result is bool succeeded && !succeeded)
                {
                    Log.Error("[Lilly Mod Manager] Steam rejected SetItemDescription for the Workshop update.");
                    return;
                }

                if (Prefs.LogVerbose)
                {
                    Log.Message(
                        "[Lilly Mod Manager] Applied the current mod description to the Workshop update (" +
                        description.Length + " characters).");
                }
            }
            catch (Exception exception)
            {
                Log.Error(
                    "[Lilly Mod Manager] Failed to apply the Workshop description during update: " +
                    exception);
            }
        }

        private static Type FindSteamUgcType()
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type type = assemblies[i].GetType("Steamworks.SteamUGC", false);
                if (type != null)
                    return type;
            }

            return null;
        }

        private static MethodInfo FindSetDescriptionMethod(Type steamUgcType, object updateHandle)
        {
            MethodInfo[] methods = steamUgcType.GetMethods(StaticFlags);
            for (int i = 0; i < methods.Length; i++)
            {
                if (methods[i].Name != "SetItemDescription")
                    continue;

                ParameterInfo[] parameters = methods[i].GetParameters();
                if (parameters.Length == 2 &&
                    parameters[0].ParameterType.IsInstanceOfType(updateHandle) &&
                    parameters[1].ParameterType == typeof(string))
                    return methods[i];
            }

            return null;
        }
    }
}
