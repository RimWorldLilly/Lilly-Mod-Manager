using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Xml;
using Verse;

namespace Lilly.IntegratedModManager
{
    /// <summary>
    /// Installed mod content classifier. Results are cached by package ID and mod root.
    /// </summary>
    internal static class ModContentFilter
    {
        private sealed class ContentFlags
        {
            public bool Harmony;
            public bool XmlPatch;
            public bool Defs;
        }

        private static readonly Dictionary<string, ContentFlags> Cache =
            new Dictionary<string, ContentFlags>(StringComparer.OrdinalIgnoreCase);

        public static bool HasHarmonyPatch(ModMetaData mod) { return GetFlags(mod).Harmony; }
        public static bool HasXmlPatch(ModMetaData mod) { return GetFlags(mod).XmlPatch; }
        public static bool AddsDefs(ModMetaData mod) { return GetFlags(mod).Defs; }

        private static ContentFlags GetFlags(ModMetaData mod)
        {
            if (mod == null) return new ContentFlags();
            string root = GetModRoot(mod);
            if (root.NullOrEmpty() || !Directory.Exists(root)) return new ContentFlags();

            string key = (mod.PackageId ?? mod.FolderName ?? mod.Name ?? root) + "|" + root;
            ContentFlags flags;
            if (Cache.TryGetValue(key, out flags)) return flags;

            flags = Scan(root);
            Cache[key] = flags;
            return flags;
        }

        private static string GetModRoot(ModMetaData mod)
        {
            const BindingFlags binding = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            string[] names = { "RootDir", "RootDirectory", "ContentFolderPath", "FolderPath", "ModRootDir" };
            Type type = mod.GetType();
            for (int i = 0; i < names.Length; i++)
            {
                try
                {
                    PropertyInfo property = type.GetProperty(names[i], binding);
                    object value = property != null && property.GetIndexParameters().Length == 0
                        ? property.GetValue(mod, null) : null;
                    if (value == null)
                    {
                        FieldInfo field = type.GetField(names[i], binding | BindingFlags.IgnoreCase);
                        if (field != null) value = field.GetValue(mod);
                    }
                    string path = value as string;
                    DirectoryInfo directory = value as DirectoryInfo;
                    if (directory != null) path = directory.FullName;
                    if (!path.NullOrEmpty() && Directory.Exists(path)) return path;
                }
                catch { }
            }
            return null;
        }

        private static ContentFlags Scan(string root)
        {
            ContentFlags result = new ContentFlags();
            try
            {
                string[] sourceFiles = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories);
                for (int i = 0; i < sourceFiles.Length && !result.Harmony; i++)
                {
                    string text = File.ReadAllText(sourceFiles[i]);
                    result.Harmony = ContainsHarmonyPatchCode(text);
                }
            }
            catch { }

            // Source가 없는 Workshop 배포 모드도 분류할 수 있도록 DLL 내부 문자열도 검사한다.
            if (!result.Harmony)
            {
                try
                {
                    string[] dllFiles = Directory.GetFiles(root, "*.dll", SearchOption.AllDirectories);
                    for (int i = 0; i < dllFiles.Length && !result.Harmony; i++)
                    {
                        byte[] bytes = File.ReadAllBytes(dllFiles[i]);
                        string text = Encoding.ASCII.GetString(bytes);
                        result.Harmony = ContainsHarmonyPatchCode(text);
                    }
                }
                catch { }
            }

            try
            {
                // 1.7 등 버전별 로드 폴더 안에 있는 Patches/Defs도 함께 검사한다.
                string[] patchDirectories = Directory.GetDirectories(root, "Patches", SearchOption.AllDirectories);
                for (int d = 0; d < patchDirectories.Length && !result.XmlPatch; d++)
                {
                    string[] xmlFiles = Directory.GetFiles(patchDirectories[d], "*.xml", SearchOption.AllDirectories);
                    for (int i = 0; i < xmlFiles.Length && !result.XmlPatch; i++)
                        result.XmlPatch = ContainsPatchOperation(xmlFiles[i]);
                }
            }
            catch { }

            try
            {
                string[] defDirectories = Directory.GetDirectories(root, "Defs", SearchOption.AllDirectories);
                for (int d = 0; d < defDirectories.Length && !result.Defs; d++)
                {
                    string[] xmlFiles = Directory.GetFiles(defDirectories[d], "*.xml", SearchOption.AllDirectories);
                    for (int i = 0; i < xmlFiles.Length && !result.Defs; i++)
                        result.Defs = ContainsDefDefinition(xmlFiles[i]);
                }
            }
            catch { }
            return result;
        }

        private static bool ContainsHarmonyPatchCode(string text)
        {
            if (text == null) return false;
            return text.IndexOf("HarmonyPatch", StringComparison.Ordinal) >= 0 ||
                text.IndexOf("Harmony.Patch(", StringComparison.Ordinal) >= 0 ||
                text.IndexOf(".PatchAll(", StringComparison.Ordinal) >= 0 ||
                text.IndexOf(".PatchCategory(", StringComparison.Ordinal) >= 0 ||
                text.IndexOf("CreateClassProcessor(", StringComparison.Ordinal) >= 0;
        }

        private static bool ContainsPatchOperation(string path)
        {
            try
            {
                XmlDocument document = new XmlDocument();
                document.XmlResolver = null;
                document.Load(path);
                XmlNodeList nodes = document.SelectNodes("//*[starts-with(local-name(), 'Operation')]");
                if (nodes == null) return false;
                foreach (XmlNode node in nodes)
                {
                    XmlAttribute classAttribute = node.Attributes?["Class"];
                    if (classAttribute != null &&
                        classAttribute.Value.IndexOf("PatchOperation", StringComparison.Ordinal) >= 0)
                        return true;
                }
            }
            catch { }
            return false;
        }

        private static bool ContainsDefDefinition(string path)
        {
            try
            {
                XmlDocument document = new XmlDocument();
                document.XmlResolver = null;
                document.Load(path);
                XmlElement root = document.DocumentElement;
                if (root == null) return false;
                foreach (XmlNode node in root.ChildNodes)
                {
                    if (node.NodeType != XmlNodeType.Element) continue;
                    string name = node.LocalName;
                    if (name.EndsWith("Def", StringComparison.Ordinal) ||
                        name.EndsWith("Defs", StringComparison.Ordinal))
                        return true;
                }
            }
            catch { }
            return false;
        }
    }
}
