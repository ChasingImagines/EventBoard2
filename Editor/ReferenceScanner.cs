using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Yasin.EventBoard2.Editor
{
    /// <summary>
    /// Finds channel references by reading saved YAML files, so closed scenes are covered and nothing has to be loaded.
    /// Requires the default "Force Text" asset serialization.
    /// </summary>
    internal static class ReferenceScanner
    {
        internal sealed class Report
        {
            /// <summary>Every channel in the project with the paths of the files that use it.</summary>
            public readonly Dictionary<ChannelBase, SortedSet<string>> Usages = new Dictionary<ChannelBase, SortedSet<string>>();

            /// <summary>Files that reference a channel which no longer exists.</summary>
            public readonly SortedSet<string> FilesWithMissingChannels = new SortedSet<string>(StringComparer.Ordinal);
        }

        // Unity wraps long lines, so the two parts may be separated by a line break.
        private static readonly Regex s_reference = new Regex(
            @"fileID:\s(-?\d+),\s+guid:\s([0-9a-f]{32})", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly HashSet<string> s_extensions =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".unity", ".prefab", ".asset" };

        /// <summary>Returns null if the user cancels.</summary>
        public static Report ScanProject()
        {
            string[] files = Directory.EnumerateFiles("Assets", "*", SearchOption.AllDirectories)
                .Where(path => s_extensions.Contains(Path.GetExtension(path)))
                .Select(path => path.Replace('\\', '/'))
                .ToArray();

            try
            {
                // Short searches finish without flashing a progress bar.
                Stopwatch elapsed = Stopwatch.StartNew();
                return Scan(files, (done, path) => elapsed.ElapsedMilliseconds > 500
                    && EditorUtility.DisplayCancelableProgressBar(
                        "Searching channel references", path, (float)done / files.Length));
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        internal static Report Scan(IReadOnlyList<string> files, Func<int, string, bool> reportProgress = null)
        {
            var report = new Report();
            var groups = new Dictionary<string, Dictionary<long, ChannelBase>>(StringComparer.Ordinal);

            foreach (ChannelGroup group in ChannelAssets.Groups)
            {
                var channels = new Dictionary<long, ChannelBase>();
                foreach (ChannelBase channel in ChannelAssets.ChannelsOf(group))
                {
                    report.Usages[channel] = new SortedSet<string>(StringComparer.Ordinal);
                    if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(channel, out string _, out long fileId))
                        channels[fileId] = channel;
                }

                // The group asset itself stays a valid target.
                if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(group, out string guid, out long groupId))
                {
                    channels[groupId] = null;
                    groups[guid] = channels;
                }
            }

            for (int i = 0; i < files.Count; i++)
            {
                if (i % 50 == 0 && reportProgress != null && reportProgress(i, files[i]))
                    return null;

                if (!IsYaml(files[i]))
                    continue;

                foreach ((string guid, long fileId) in ParseReferences(File.ReadAllText(files[i])))
                {
                    if (!groups.TryGetValue(guid, out Dictionary<long, ChannelBase> channels))
                        continue;

                    if (!channels.TryGetValue(fileId, out ChannelBase channel))
                        report.FilesWithMissingChannels.Add(files[i]);
                    else if (channel != null)
                        report.Usages[channel].Add(files[i]);
                }
            }
            return report;
        }

        internal static IEnumerable<(string guid, long fileId)> ParseReferences(string yaml)
        {
            for (Match match = s_reference.Match(yaml); match.Success; match = match.NextMatch())
            {
                if (long.TryParse(match.Groups[1].Value, out long fileId))
                    yield return (match.Groups[2].Value, fileId);
            }
        }

        /// <summary>Components in open scenes with a channel field that is empty or points to a deleted channel.</summary>
        public static List<(Component component, string propertyPath)> FindUnassignedInOpenScenes()
        {
            var results = new List<(Component, string)>();
            var fieldTypes = new HashSet<string>(ChannelTypes.All.Select(type => $"PPtr<${type.Name}>"))
            {
                $"PPtr<${typeof(Channel<>).Name}>",
                $"PPtr<${nameof(ChannelBase)}>"
            };

            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded)
                    continue;

                foreach (MonoBehaviour behaviour in scene.GetRootGameObjects()
                             .SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true)))
                {
                    if (behaviour == null) // Missing script
                        continue;

                    using var serialized = new SerializedObject(behaviour);
                    SerializedProperty property = serialized.GetIterator();
                    bool enterChildren = true;
                    while (property.Next(enterChildren))
                    {
                        enterChildren = property.propertyType != SerializedPropertyType.String;
                        if (property.propertyType == SerializedPropertyType.ObjectReference
                            && property.objectReferenceValue == null
                            && fieldTypes.Contains(property.type))
                        {
                            results.Add((behaviour, property.propertyPath));
                        }
                    }
                }
            }
            return results;
        }

        private static bool IsYaml(string path)
        {
            using FileStream stream = File.OpenRead(path);
            return stream.ReadByte() == '%' && stream.ReadByte() == 'Y';
        }
    }
}
