using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Yasin.EventBoard2.Editor
{
    /// <summary>All asset operations on channel groups. Every change made here supports Undo.</summary>
    internal static class ChannelAssets
    {
        private static List<ChannelGroup> s_groups;
        private static HashSet<ChannelGroup> s_batch;

        /// <summary>Raised after groups or channels were added, removed or renamed.</summary>
        public static event Action Changed;

        /// <summary>All groups in the project, sorted by name.</summary>
        public static IReadOnlyList<ChannelGroup> Groups
        {
            get
            {
                if (s_groups == null || s_groups.Any(group => group == null))
                {
                    s_groups = AssetDatabase.FindAssets($"t:{nameof(ChannelGroup)}")
                        .Select(AssetDatabase.GUIDToAssetPath)
                        .Distinct()
                        .Select(AssetDatabase.LoadAssetAtPath<ChannelGroup>)
                        .Where(group => group != null)
                        .OrderBy(group => group.name, StringComparer.OrdinalIgnoreCase)
                        .ToList();
                }
                return s_groups;
            }
        }

        public static IEnumerable<ChannelBase> ChannelsOf(ChannelGroup group) => group.channels
            .Where(channel => channel != null)
            .OrderBy(channel => channel.name, StringComparer.OrdinalIgnoreCase);

        public static ChannelGroup GroupOf(ChannelBase channel) =>
            AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GetAssetPath(channel)) as ChannelGroup;

        public static string DisplayName(ChannelBase channel)
        {
            ChannelGroup group = GroupOf(channel);
            return group != null ? $"{group.name}/{channel.name}" : channel.name;
        }

        public static void NotifyChanged()
        {
            s_groups = null;
            if (s_batch == null)
                Changed?.Invoke();
        }

        /// <summary>Runs many changes as one: files are saved once and a single Undo step reverts the channels.</summary>
        public static void Batch(Action changes)
        {
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            s_batch = new HashSet<ChannelGroup>();
            try
            {
                changes();
            }
            finally
            {
                HashSet<ChannelGroup> changed = s_batch;
                s_batch = null;
                foreach (ChannelGroup group in changed)
                    AssetDatabase.SaveAssetIfDirty(group);
                Undo.CollapseUndoOperations(undoGroup);
                NotifyChanged();
            }
        }

        /// <summary>Asks for a location and creates a group there. Returns null if cancelled.</summary>
        public static ChannelGroup CreateGroupWithDialog()
        {
            string path = EditorUtility.SaveFilePanelInProject(
                "Create Channel Group", "NewChannels", "asset", "Choose where to save the channel group.");
            return string.IsNullOrEmpty(path) ? null : CreateGroup(path);
        }

        public static ChannelGroup CreateGroup(string path)
        {
            var group = ScriptableObject.CreateInstance<ChannelGroup>();
            AssetDatabase.CreateAsset(group, AssetDatabase.GenerateUniqueAssetPath(path));
            Repair(group);
            NotifyChanged();
            return group;
        }

        public static ChannelBase AddChannel(ChannelGroup group, Type channelType, string channelName)
        {
            var channel = (ChannelBase)ScriptableObject.CreateInstance(channelType);
            if (MonoScript.FromScriptableObject(channel) == null)
            {
                Object.DestroyImmediate(channel);
                Debug.LogError($"[EventBoard] {channelType.Name} must be in a file named {channelType.Name}.cs, otherwise Unity cannot save it.");
                return null;
            }

            channel.name = UniqueName(group, channelName, null);
            AssignNewId(channel);

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Add Channel");
            Undo.RegisterCompleteObjectUndo(group, "Add Channel");
            AssetDatabase.AddObjectToAsset(channel, group);
            Undo.RegisterCreatedObjectUndo(channel, "Add Channel");
            group.channels.Add(channel);
            Save(group);
            return channel;
        }

        public static void RenameChannel(ChannelBase channel, string newName)
        {
            ChannelGroup group = GroupOf(channel);
            string uniqueName = UniqueName(group, newName, channel);
            if (uniqueName == channel.name)
                return;

            Undo.RecordObject(channel, "Rename Channel");
            channel.name = uniqueName;
            EditorUtility.SetDirty(channel);
            Save(group);
        }

        public static void RemoveChannel(ChannelBase channel)
        {
            ChannelGroup group = GroupOf(channel);
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Delete Channel");
            Undo.RegisterCompleteObjectUndo(group, "Delete Channel");
            group.channels.Remove(channel);
            Undo.DestroyObjectImmediate(channel);
            Save(group);
        }

        /// <summary>
        /// Makes the channel list match the sub-assets and gives channels of a duplicated file their own ids.
        /// Returns whether anything had to change.
        /// </summary>
        public static bool Repair(ChannelGroup group)
        {
            string path = AssetDatabase.GetAssetPath(group);
            string guid = AssetDatabase.AssetPathToGUID(path);
            if (string.IsNullOrEmpty(guid))
                return false;

            bool isCopy = group.assetGuid.Length > 0 && group.assetGuid != guid;
            bool changed = group.assetGuid != guid;
            group.assetGuid = guid;

            List<ChannelBase> actual = AssetDatabase.LoadAllAssetsAtPath(path).OfType<ChannelBase>().ToList();
            if (group.channels.Count != actual.Count || !actual.All(group.channels.Contains))
            {
                group.channels = group.channels.Where(actual.Contains).Union(actual).ToList();
                changed = true;
            }

            var ids = new HashSet<string>();
            foreach (ChannelBase channel in actual)
            {
                if (!isCopy && channel.Id.Length > 0 && ids.Add(channel.Id))
                    continue;

                AssignNewId(channel);
                ids.Add(channel.Id);
                EditorUtility.SetDirty(channel);
                changed = true;
            }

            if (changed)
            {
                EditorUtility.SetDirty(group);
                AssetDatabase.SaveAssetIfDirty(group);
            }
            return changed;
        }

        private static void AssignNewId(ChannelBase channel)
        {
            var serialized = new SerializedObject(channel);
            serialized.FindProperty("id").stringValue = Guid.NewGuid().ToString("N");
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static string UniqueName(ChannelGroup group, string requested, ChannelBase self)
        {
            string trimmed = (requested ?? string.Empty).Trim().Replace('/', '-');
            string[] taken = group.channels
                .Where(channel => channel != null && channel != self)
                .Select(channel => channel.name)
                .ToArray();
            return ObjectNames.GetUniqueName(taken, trimmed.Length > 0 ? trimmed : "NewChannel");
        }

        public static void Save(ChannelGroup group)
        {
            EditorUtility.SetDirty(group);
            if (s_batch != null)
            {
                s_batch.Add(group);
                return;
            }

            AssetDatabase.SaveAssetIfDirty(group);
            NotifyChanged();
        }

        private sealed class Postprocessor : AssetPostprocessor
        {
            private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
            {
                string[] groupPaths = imported
                    .Where(path => path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)
                                   && AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(ChannelGroup))
                    .ToArray();

                if (groupPaths.Length == 0 && moved.Length == 0 && deleted.Length == 0)
                    return;

                // Assets must not be saved while an import is still in progress.
                EditorApplication.delayCall += () =>
                {
                    foreach (string path in groupPaths)
                    {
                        var group = AssetDatabase.LoadAssetAtPath<ChannelGroup>(path);
                        if (group != null)
                            Repair(group);
                    }
                    NotifyChanged();
                };
            }
        }

        [InitializeOnLoadMethod]
        private static void Initialize()
        {
            Undo.undoRedoPerformed += NotifyChanged;
            EditorApplication.playModeStateChanged += change =>
            {
                // Without domain reload, values from the last session would otherwise stay visible in edit mode.
                if (change == PlayModeStateChange.EnteredEditMode)
                    Board.ResetRuntimeState();
            };
        }
    }
}
