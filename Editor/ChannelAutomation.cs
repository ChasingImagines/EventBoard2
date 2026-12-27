using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Yasin.EventBoard2.Editor
{
    /// <summary>
    /// Text-based access to channels for scripts, command-line tools and AI agents.
    /// </summary>
    /// <remarks>
    /// Channels are addressed as "Group/Channel". If two groups share a name, use the asset path instead,
    /// such as "Assets/Events/Player.asset/Health". Values are JSON: 100, true, "text", {"x":1,"y":2}.
    /// Defaults of asset types such as GameObject are asset paths. Invalid input throws
    /// <see cref="ArgumentException"/> with a message that says how to correct it.
    /// </remarks>
    public static class ChannelAutomation
    {
        public const string DefaultFolder = "Assets/EventBoard";

        [Serializable]
        public sealed class ChannelInfo
        {
            public string channel;
            public string type;
            /// <summary>Current value as JSON. Equals the default until something is raised. Null for signals.</summary>
            public string value;
            public string defaultValue;
            public bool saved;
            public string description;
            public int listeners;
            public string asset;
        }

        [Serializable]
        public sealed class ListenerSummary
        {
            /// <summary>Class and method, such as "Enemy.OnAlarm", or only the class if it does not listen.</summary>
            public string listener;
            /// <summary>False for objects that hold the channel in a field but have not subscribed.</summary>
            public bool listening;
            public int count;
            /// <summary>Scene and hierarchy path, or asset path, of every object in the group.</summary>
            public List<string> objects;
        }

        /// <summary>All channels whose "Group/Channel" name or description contains the search text.</summary>
        public static List<ChannelInfo> List(string search = null) => ChannelAssets.Groups
            .SelectMany(ChannelAssets.ChannelsOf)
            .Where(channel => string.IsNullOrEmpty(search)
                              || Contains(ChannelAssets.DisplayName(channel), search)
                              || Contains(channel.Description, search))
            .Select(Describe)
            .ToList();

        /// <summary>Names accepted as the type of a new channel, such as "signal" or "int".</summary>
        public static List<string> Types() => ChannelTypes.All.Select(ChannelTypes.Label).ToList();

        /// <summary>Creates a channel, and its group if there is none with that name.</summary>
        /// <param name="channel">"Group/Channel".</param>
        /// <param name="type">One of <see cref="Types"/>.</param>
        /// <param name="folder">Where to save the group if it has to be created.</param>
        public static ChannelInfo Create(string channel, string type, string defaultValue = null, bool saved = false,
            string description = null, string folder = DefaultFolder)
        {
            (string groupName, string channelName) = SplitName(channel);
            Type channelType = FindType(type);
            CheckSettings(channelType, defaultValue, saved);

            ChannelGroup group = FindGroup(groupName);
            if (group != null && group.channels.Any(existing => existing != null && existing.name == channelName))
                throw new ArgumentException($"'{channel}' already exists. Update it instead.");
            if (group == null)
                group = CreateGroup(groupName, folder);

            ChannelBase created = ChannelAssets.AddChannel(group, channelType, channelName);
            if (created == null)
                throw new ArgumentException($"{channelType.Name} must be in a file named {channelType.Name}.cs.");

            Apply(created, defaultValue, saved, description);
            return Describe(created);
        }

        /// <summary>Changes the given settings and leaves those that are null as they are.</summary>
        public static ChannelInfo Update(string channel, string defaultValue = null, bool? saved = null, string description = null)
        {
            ChannelBase target = Find(channel);
            CheckSettings(target.GetType(), defaultValue, saved == true);
            Apply(target, defaultValue, saved, description);
            return Describe(target);
        }

        /// <summary>Renames a channel within its group. References and save files keep working.</summary>
        public static ChannelInfo Rename(string channel, string newName)
        {
            ChannelBase target = Find(channel);
            CheckChannelName(newName);
            if (ChannelAssets.GroupOf(target).channels.Any(other => other != null && other != target && other.name == newName))
                throw new ArgumentException($"The group already has a channel named '{newName}'.");

            ChannelAssets.RenameChannel(target, newName);
            return Describe(target);
        }

        /// <summary>Deletes a channel. Check <see cref="FindReferences"/> first; fields that use it become missing.</summary>
        public static void Delete(string channel) => ChannelAssets.RemoveChannel(Find(channel));

        /// <summary>Who is connected to a channel in play mode: its listeners, then components and ScriptableObjects that hold it without listening.</summary>
        public static List<ListenerSummary> Listeners(string channel)
        {
            ChannelBase target = Find(channel);
            if (!Application.isPlaying)
                throw new ArgumentException("Listeners exist only in play mode. To see which files use the channel, search its references.");

            var listeners = new List<ListenerInfo>();
            target.CopyListenersTo(listeners);

            ListenerSummary Summarize(ListenerGroup group, bool listening) => new ListenerSummary
            {
                listener = group.Name,
                listening = listening,
                count = group.Owners.Count,
                objects = group.Owners.Select(ListenerGroup.PathOf).ToList()
            };
            return ListenerGroup.From(listeners).Select(group => Summarize(group, true))
                .Concat(ListenerGroup.NotListening(ChannelHolders.Of(target), listeners).Select(group => Summarize(group, false)))
                .ToList();
        }

        /// <summary>Raises a channel in play mode.</summary>
        /// <param name="value">The value as JSON; leave out for signals.</param>
        public static ChannelInfo Raise(string channel, string value = null)
        {
            ChannelBase target = Find(channel);
            if (!Application.isPlaying)
                throw new ArgumentException("Channels can only be raised in play mode. To change the initial value, update the default.");

            if (target.ValueType == null)
            {
                if (value != null)
                    throw new ArgumentException($"'{channel}' is a signal and takes no value.");
                target.RaiseDefaultOf(null);
                return Describe(target);
            }

            if (value == null)
                throw new ArgumentException($"'{channel}' needs a value of type {ChannelTypes.Label(target.GetType())}.");

            CheckSettings(target.GetType(), value, false);
            var draft = (ChannelBase)ScriptableObject.CreateInstance(target.GetType());
            try
            {
                SetDefault(draft, value);
                target.RaiseDefaultOf(draft);
            }
            finally
            {
                Object.DestroyImmediate(draft);
            }
            return Describe(target);
        }

        /// <summary>Assigns a channel to a field of a component in an open scene. The scene is not saved.</summary>
        /// <param name="gameObject">Name or hierarchy path, such as "Canvas/HealthBar".</param>
        /// <param name="component">Class name of the component.</param>
        /// <param name="field">Serialized field name, such as "health" or "slots.Array.data[0]".</param>
        public static void Assign(string gameObject, string component, string field, string channel)
        {
            ChannelBase value = Find(channel);
            GameObject target = GameObject.Find(gameObject);
            if (target == null)
                throw new ArgumentException($"No active GameObject '{gameObject}' in the open scenes.");

            Component owner = target.GetComponents<Component>().FirstOrDefault(candidate => candidate != null
                && (candidate.GetType().Name == component || candidate.GetType().FullName == component));
            if (owner == null)
                throw new ArgumentException($"'{gameObject}' has no component '{component}'.");

            var serialized = new SerializedObject(owner);
            SerializedProperty property = serialized.FindProperty(field);
            Type fieldType = property == null ? null : FieldTypeAt(owner.GetType(), property.propertyPath);
            if (fieldType == null || !typeof(ChannelBase).IsAssignableFrom(fieldType))
                throw new ArgumentException($"{component} has no serialized channel field '{field}'.");

            // Unity does not reject a reference of the wrong type when the field's type is generic.
            if (!fieldType.IsInstanceOfType(value))
                throw new ArgumentException($"'{channel}' is of type {ChannelTypes.Label(value.GetType())}, but {component}.{field} needs {ChannelTypes.Label(fieldType)}.");

            property.objectReferenceValue = value;
            serialized.ApplyModifiedProperties();
        }

        /// <summary>Declared type at a property path such as "slots.Array.data[0].channel", or null.</summary>
        private static Type FieldTypeAt(Type type, string propertyPath)
        {
            foreach (string part in propertyPath.Replace(".Array.data[", "[").Split('.'))
            {
                string name = part.Split('[')[0];
                FieldInfo field = null;
                for (Type declaring = type; declaring != null && field == null; declaring = declaring.BaseType)
                    field = declaring.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field == null)
                    return null;

                type = part.Length == name.Length ? field.FieldType : ChannelTypes.FieldElementType(field.FieldType);
            }
            return type;
        }

        /// <summary>Paths of the saved scenes, prefabs and assets that use a channel.</summary>
        public static List<string> FindReferences(string channel)
        {
            ChannelBase target = Find(channel);
            ReferenceScanner.Report report = ReferenceScanner.ScanProject();
            return report != null
                ? report.Usages[target].ToList()
                : throw new OperationCanceledException("The search was cancelled.");
        }

        internal static ChannelInfo Describe(ChannelBase channel) => new ChannelInfo
        {
            channel = ChannelAssets.DisplayName(channel),
            type = ChannelTypes.Label(channel.GetType()),
            value = ToJson(channel, channel.SerializeValue(JsonUtilityValueSerializer.Instance), channel.DescribeValue()),
            defaultValue = ToJson(channel, channel.SerializeDefaultValue(JsonUtilityValueSerializer.Instance),
                AssetPathOfDefault(channel)),
            saved = channel.IsSaved,
            description = channel.Description,
            listeners = channel.ListenerCount,
            asset = AssetDatabase.GetAssetPath(channel)
        };

        /// <summary>Unwraps the serializer's box. Unity objects have no useful JSON and use the given text.</summary>
        private static string ToJson(ChannelBase channel, string boxed, string objectText)
        {
            if (channel.ValueType == null)
                return null;
            if (HoldsUnityObject(channel.GetType()))
                return objectText;
            if (boxed.StartsWith("{\"isNull\":true", StringComparison.Ordinal))
                return "null";

            const string key = "\"value\":";
            int start = boxed.IndexOf(key, StringComparison.Ordinal);
            return start < 0 ? null : boxed.Substring(start + key.Length, boxed.Length - start - key.Length - 1);
        }

        private static string AssetPathOfDefault(ChannelBase channel)
        {
            if (!HoldsUnityObject(channel.GetType()))
                return null;

            Object asset = new SerializedObject(channel).FindProperty("defaultValue").objectReferenceValue;
            return asset != null ? AssetDatabase.GetAssetPath(asset) : "null";
        }

        internal static void Apply(ChannelBase channel, string defaultValue, bool? saved, string description)
        {
            Undo.RecordObject(channel, "Edit Channel");
            if (defaultValue != null)
                SetDefault(channel, defaultValue);

            var serialized = new SerializedObject(channel);
            if (saved.HasValue && serialized.FindProperty("saved") is SerializedProperty savedProperty)
                savedProperty.boolValue = saved.Value;
            if (description != null)
                serialized.FindProperty("description").stringValue = description;
            serialized.ApplyModifiedProperties();

            EditorUtility.SetDirty(channel);
            ChannelAssets.Save(ChannelAssets.GroupOf(channel));
        }

        private static void SetDefault(ChannelBase channel, string value)
        {
            Type valueType = channel.ValueType;
            if (HoldsUnityObject(channel.GetType()))
            {
                var serialized = new SerializedObject(channel);
                serialized.FindProperty("defaultValue").objectReferenceValue = LoadAsset(value, valueType);
                serialized.ApplyModifiedPropertiesWithoutUndo();
                return;
            }

            JsonUtility.FromJsonOverwrite($"{{\"defaultValue\":{NormalizeJson(value, valueType)}}}", channel);
        }

        /// <summary>Validates everything up front so that a failed call never leaves a half-configured channel.</summary>
        internal static void CheckSettings(Type channelType, string value, bool saved)
        {
            Type valueType = ChannelTypes.ValueTypeOf(channelType);
            bool holdsUnityObject = HoldsUnityObject(channelType);

            if (saved && (valueType == null || holdsUnityObject))
                throw new ArgumentException($"A {ChannelTypes.Label(channelType)} channel cannot be saved.");
            if (value == null)
                return;
            if (valueType == null)
                throw new ArgumentException("A signal has no value.");
            if (holdsUnityObject)
                LoadAsset(value, valueType);
            else
                NormalizeJson(value, valueType);
        }

        // JsonUtility silently ignores values of the wrong kind, so common mistakes are caught here.
        internal static string NormalizeJson(string value, Type type)
        {
            string text = value.Trim();
            bool isValid;

            if (type == typeof(string))
            {
                // Shells strip quotes easily, so plain text is accepted as well.
                if (!(text.Length >= 2 && text[0] == '"' && text[text.Length - 1] == '"'))
                    return QuoteJson(value);
                isValid = true;
            }
            else if (type == typeof(int))
                isValid = int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _);
            else if (type == typeof(float))
                isValid = float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float number)
                          && !float.IsNaN(number) && !float.IsInfinity(number);
            else if (type == typeof(bool))
                isValid = text == "true" || text == "false";
            else if (type.IsPrimitive || type.IsEnum)
                isValid = long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _);
            else if (type.IsArray || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>)))
                isValid = text.StartsWith("[", StringComparison.Ordinal);
            else
                isValid = text.StartsWith("{", StringComparison.Ordinal);

            if (isValid)
            {
                try
                {
                    JsonUtility.FromJson<Empty>($"{{\"value\":{text}}}");
                    return text;
                }
                catch (ArgumentException)
                {
                    // Reported below with an example.
                }
            }

            throw new ArgumentException($"'{value}' is not a valid {type.Name}. Expected JSON such as {Example(type)}.");
        }

        [Serializable]
        private sealed class Empty { }

        [Serializable]
        private sealed class Text
        {
            public string value;
        }

        private static string QuoteJson(string text)
        {
            string json = JsonUtility.ToJson(new Text { value = text });
            return json.Substring("{\"value\":".Length, json.Length - "{\"value\":".Length - 1);
        }

        private static string Example(Type type)
        {
            if (type == typeof(string))
                return "\"text\"";
            if (type == typeof(bool))
                return "true";
            if (type == typeof(float))
                return "1.5";
            if (type.IsPrimitive || type.IsEnum)
                return "1";
            if (type.IsArray || type.IsGenericType)
                return "[]";
            return JsonUtility.ToJson(Activator.CreateInstance(type));
        }

        private static Object LoadAsset(string path, Type type)
        {
            if (path == "null")
                return null;

            Object asset = AssetDatabase.LoadAssetAtPath(path, type);
            return asset != null
                ? asset
                : throw new ArgumentException($"No {type.Name} at '{path}'. Expected an asset path or null.");
        }

        private static bool HoldsUnityObject(Type channelType) =>
            typeof(Object).IsAssignableFrom(ChannelTypes.ValueTypeOf(channelType) ?? typeof(void));

        private static ChannelBase Find(string channel)
        {
            List<ChannelBase> all = ChannelAssets.Groups.SelectMany(ChannelAssets.ChannelsOf).ToList();
            List<ChannelBase> matches = all
                .Where(candidate => ChannelAssets.DisplayName(candidate) == channel
                                    || $"{AssetDatabase.GetAssetPath(candidate)}/{candidate.name}" == channel)
                .ToList();

            if (matches.Count == 1)
                return matches[0];
            if (matches.Count > 1)
                throw new ArgumentException($"'{channel}' is ambiguous. Use one of: " + string.Join(", ",
                    matches.Select(match => $"{AssetDatabase.GetAssetPath(match)}/{match.name}")));

            throw new ArgumentException($"No channel '{channel}'. " + (all.Count == 0
                ? "The project has no channels yet."
                : $"Existing: {string.Join(", ", all.Take(20).Select(ChannelAssets.DisplayName))}{(all.Count > 20 ? ", \u2026" : "")}"));
        }

        internal static ChannelGroup FindGroup(string group)
        {
            List<ChannelGroup> matches = ChannelAssets.Groups
                .Where(candidate => candidate.name == group || AssetDatabase.GetAssetPath(candidate) == group)
                .ToList();

            return matches.Count <= 1
                ? matches.FirstOrDefault()
                : throw new ArgumentException($"Several groups are named '{group}'. Use one of these as the group: "
                                              + string.Join(", ", matches.Select(AssetDatabase.GetAssetPath)));
        }

        private static ChannelGroup CreateGroup(string name, string folder)
        {
            CheckNewGroup(name, folder);
            string[] parts = FolderParts(folder);
            string current = parts[0];
            foreach (string part in parts.Skip(1))
            {
                if (!AssetDatabase.IsValidFolder($"{current}/{part}"))
                    AssetDatabase.CreateFolder(current, part);
                current += $"/{part}";
            }
            return ChannelAssets.CreateGroup($"{current}/{name}.asset");
        }

        internal static void CheckNewGroup(string name, string folder)
        {
            if (name.Contains("/"))
                throw new ArgumentException($"No channel group at '{name}'.");
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new ArgumentException($"'{name}' cannot be used as a file name.");

            string[] parts = FolderParts(folder);
            if (parts[0] != "Assets" || parts.Any(part => part.Length == 0 || part == "." || part == ".."))
                throw new ArgumentException($"The folder must be inside Assets, not '{folder}'.");
        }

        private static string[] FolderParts(string folder) =>
            (folder ?? DefaultFolder).Replace('\\', '/').TrimEnd('/').Split('/');

        internal static Type FindType(string type)
        {
            Type match = ChannelTypes.All.FirstOrDefault(candidate =>
                string.Equals(ChannelTypes.Label(candidate), type, StringComparison.OrdinalIgnoreCase)
                || string.Equals(candidate.Name, type, StringComparison.OrdinalIgnoreCase));

            return match ?? throw new ArgumentException(
                $"No channel type '{type}'. Available: {string.Join(", ", Types())}. " +
                "For another type, add a file such as QuestChannel.cs with " +
                "'public sealed class QuestChannel : Yasin.EventBoard2.Channel<Quest> { }' and recompile.");
        }

        internal static (string group, string channel) SplitName(string name)
        {
            int slash = (name ?? string.Empty).LastIndexOf('/');
            if (slash <= 0)
                throw new ArgumentException($"Expected 'Group/Channel', not '{name}'.");

            string channel = name.Substring(slash + 1);
            CheckChannelName(channel);
            return (name.Substring(0, slash), channel);
        }

        private static void CheckChannelName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name != name.Trim() || name.Contains("/"))
                throw new ArgumentException($"'{name}' is not a valid channel name.");
        }

        private static bool Contains(string text, string search) =>
            text.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
