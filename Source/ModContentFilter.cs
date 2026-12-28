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
    /// Installed mod content classifier. Each filter is scanned independently and cached
    /// by package ID and mod root so requesting one category never scans unrelated content.
    /// </summary>
    internal static class ModContentFilter
    {
        private sealed class ContentFlags
        {
            public bool Harmony;
            public bool HarmonyScanned;
            public bool XmlPatch;
            public bool XmlPatchScanned;
            public bool Defs;
            public bool DefsScanned;
        }

        private static readonly Dictionary<string, ContentFlags> Cache =
            new Dictionary<string, ContentFlags>(StringComparer.OrdinalIgnoreCase);

        public static bool HasHarmonyPatch(ModMetaData mod)
        {
            string root;
            ContentFlags flags = GetFlags(mod, out root);
            if (flags == null)
                return false;

            if (!flags.HarmonyScanned)
            {
                flags.Harmony = ScanHarmony(root);
                flags.HarmonyScanned = true;
            }

            return flags.Harmony;
        }

        public static bool HasXmlPatch(ModMetaData mod)
        {
            string root;
            ContentFlags flags = GetFlags(mod, out root);
            if (flags == null)
                return false;

            if (!flags.XmlPatchScanned)
            {
                flags.XmlPatch = ScanXmlPatches(root);
                flags.XmlPatchScanned = true;
            }

            return flags.XmlPatch;
        }

        public static bool AddsDefs(ModMetaData mod)
        {
            string root;
            ContentFlags flags = GetFlags(mod, out root);
            if (flags == null)
                return false;

            if (!flags.DefsScanned)
            {
                flags.Defs = ScanDefs(root);
                flags.DefsScanned = true;
            }

            return flags.Defs;
        }

        private static ContentFlags GetFlags(ModMetaData mod, out string root)
        {
            root = null;
            if (mod == null)
                return null;

            root = GetModRoot(mod);
            if (root.NullOrEmpty() || !Directory.Exists(root))
                return null;

            string key = (mod.PackageId ?? mod.FolderName ?? mod.Name ?? root) + "|" + root;
            ContentFlags flags;
            if (!Cache.TryGetValue(key, out flags))
            {
                flags = new ContentFlags();
                Cache[key] = flags;
            }

            return flags;
        }

        private static string GetModRoot(ModMetaData mod)
        {
            const BindingFlags binding =
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            string[] names =
            {
                "RootDir",
                "RootDirectory",
                "ContentFolderPath",
                "FolderPath",
                "ModRootDir"
            };

            Type type = mod.GetType();
            for (int i = 0; i < names.Length; i++)
            {
                try
                {
                    PropertyInfo property = type.GetProperty(names[i], binding);
                    object value = property != null && property.GetIndexParameters().Length == 0
                        ? property.GetValue(mod, null)
                        : null;
                    if (value == null)
                    {
                        FieldInfo field = type.GetField(
                            names[i],
                            binding | BindingFlags.IgnoreCase);
                        if (field != null)
                            value = field.GetValue(mod);
                    }

                    string path = value as string;
                    DirectoryInfo directory = value as DirectoryInfo;
                    if (directory != null)
                        path = directory.FullName;
                    if (!path.NullOrEmpty() && Directory.Exists(path))
                        return path;
                }
                catch
                {
                    // Try the next known metadata member.
                }
            }

            return null;
        }

        private static bool ScanHarmony(string root)
        {
            try
            {
                foreach (string sourceFile in Directory.EnumerateFiles(
                    root, "*.cs", SearchOption.AllDirectories))
                {
                    try
                    {
                        if (ContainsHarmonyPatchCode(File.ReadAllText(sourceFile)))
                            return true;
                    }
                    catch
                    {
                        // An unreadable source file does not prevent checking the rest.
                    }
                }
            }
            catch
            {
                // Source may be absent in Workshop-only deployments.
            }

            // Source-less Workshop packages can still be classified from their assemblies.
            try
            {
                foreach (string dllFile in Directory.EnumerateFiles(
                    root, "*.dll", SearchOption.AllDirectories))
                {
                    try
                    {
                        byte[] bytes = File.ReadAllBytes(dllFile);
                        if (ContainsHarmonyPatchCode(Encoding.ASCII.GetString(bytes)))
                            return true;
                    }
                    catch
                    {
                        // Skip unreadable assemblies and continue searching.
                    }
                }
            }
            catch
            {
                // No accessible assemblies.
            }

            return false;
        }

        private static bool ScanXmlPatches(string root)
        {
            try
            {
                foreach (string patchDirectory in Directory.EnumerateDirectories(
                    root, "Patches", SearchOption.AllDirectories))
                {
                    try
                    {
                        foreach (string xmlFile in Directory.EnumerateFiles(
                            patchDirectory, "*.xml", SearchOption.AllDirectories))
                        {
                            if (ContainsPatchOperation(xmlFile))
                                return true;
                        }
                    }
                    catch
                    {
                        // Continue with other Patches directories.
                    }
                }
            }
            catch
            {
                // No accessible Patches directories.
            }

            return false;
        }

        private static bool ScanDefs(string root)
        {
            try
            {
                // Enumerate lazily. Stop as soon as the first real Def definition is found;
                // do not build arrays of every Defs folder or XML file in a large mod.
                foreach (string defDirectory in Directory.EnumerateDirectories(
                    root, "Defs", SearchOption.AllDirectories))
                {
                    try
                    {
                        foreach (string xmlFile in Directory.EnumerateFiles(
                            defDirectory, "*.xml", SearchOption.AllDirectories))
                        {
                            if (ContainsDefDefinition(xmlFile))
                                return true;
                        }
                    }
                    catch
                    {
                        // Continue with other Defs directories.
                    }
                }
            }
            catch
            {
                // No accessible Defs directories.
            }

            return false;
        }

        private static bool ContainsHarmonyPatchCode(string text)
        {
            if (text == null)
                return false;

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
                XmlNodeList nodes = document.SelectNodes(
                    "//*[starts-with(local-name(), 'Operation')]");
                if (nodes == null)
                    return false;

                foreach (XmlNode node in nodes)
                {
                    XmlAttribute classAttribute = node.Attributes?["Class"];
                    if (classAttribute != null &&
                        classAttribute.Value.IndexOf(
                            "PatchOperation",
                            StringComparison.Ordinal) >= 0)
                        return true;
                }
            }
            catch
            {
                // Ignore malformed XML in this file and continue with the next one.
            }

            return false;
        }

        private static bool ContainsDefDefinition(string path)
        {
            try
            {
                var settings = new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null,
                    IgnoreComments = true,
                    IgnoreWhitespace = true
                };

                using (XmlReader reader = XmlReader.Create(path, settings))
                {
                    if (reader.MoveToContent() != XmlNodeType.Element)
                        return false;

                    int rootDepth = reader.Depth;
                    if (reader.IsEmptyElement || !reader.Read())
                        return false;

                    // Inspect only direct children of the XML root. The old implementation
                    // loaded the complete document into an XmlDocument before checking them.
                    // Skip unrelated subtrees and return immediately for the first Def/Defs.
                    while (!reader.EOF)
                    {
                        if (reader.NodeType == XmlNodeType.Element &&
                            reader.Depth == rootDepth + 1)
                        {
                            string name = reader.LocalName;
                            if (name.EndsWith("Def", StringComparison.Ordinal) ||
                                name.EndsWith("Defs", StringComparison.Ordinal))
                                return true;

                            reader.Skip();
                            continue;
                        }

                        if (reader.NodeType == XmlNodeType.EndElement &&
                            reader.Depth == rootDepth)
                            break;

                        if (!reader.Read())
                            break;
                    }
                }
            }
            catch
            {
                // Ignore malformed XML in this file and continue with the next one.
            }

            return false;
        }
    }
}
