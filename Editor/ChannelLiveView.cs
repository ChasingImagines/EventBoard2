using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Yasin.EventBoard2.Editor
{
    /// <summary>Play mode details of one channel: current value, manual raise, and which objects are connected.</summary>
    internal sealed class ChannelLiveView : VisualElement
    {
        private const double ScanInterval = 1.0;
        private const float RowHeight = 22f;
        private const float Indent = 16f;
        private const string ArrowName = "arrow";

        /// <summary>Readable on both editor themes.</summary>
        internal static Color WarningColor => EditorGUIUtility.isProSkin ? new Color(1f, 0.76f, 0.3f) : new Color(0.6f, 0.35f, 0f);

        private static readonly Color s_hoverColor = new Color(0.5f, 0.5f, 0.5f, 0.2f);

        private readonly ChannelBase _channel;
        private readonly Label _status = new Label();
        private readonly VisualElement _connections = new VisualElement();
        private readonly HashSet<string> _expanded = new HashSet<string>();
        private List<Object> _holders = new List<Object>();
        private double _nextScan;
        private string _shown;

        // Holds the value to raise. Editing a real channel of the same type supports every serializable value.
        private ChannelBase _draft;

        public ChannelLiveView(ChannelBase channel)
        {
            _channel = channel;
            _status.style.marginBottom = 4f;
            Add(_status);

            if (Application.isPlaying)
                AddRaiseControls();
            Add(_connections);

            Refresh();
            schedule.Execute(Refresh).Every(200);
            RegisterCallback<DetachFromPanelEvent>(_ => Object.DestroyImmediate(_draft));
        }

        private void AddRaiseControls()
        {
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, marginBottom = 4f } };

            if (_channel.ValueType != null)
            {
                _draft = (ChannelBase)ScriptableObject.CreateInstance(_channel.GetType());
                // Not HideAndDontSave, which would also make the field read-only.
                _draft.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSave;

                var draft = new SerializedObject(_draft);
                SerializedProperty source = new SerializedObject(_channel).FindProperty("defaultValue");
                if (source != null)
                {
                    draft.CopyFromSerializedProperty(source);
                    draft.ApplyModifiedPropertiesWithoutUndo();

                    var field = new PropertyField(draft.FindProperty("defaultValue"), "New value") { style = { flexGrow = 1f } };
                    field.Bind(draft);
                    row.Add(field);
                }
            }

            row.Add(new Button(() => _channel.RaiseDefaultOf(_draft)) { text = "Raise" });
            Add(row);
        }

        private void Refresh()
        {
            if (_channel == null)
                return;

            _status.text = !Application.isPlaying
                ? "Enter play mode to see values and listeners."
                : _channel.ValueType != null
                    ? $"Value: {_channel.DescribeValue()}{(_channel.HasValue ? string.Empty : " (default)")}"
                    : $"Raised {_channel.RaiseCount} times";

            var listeners = new List<ListenerInfo>();
            _channel.CopyListenersTo(listeners);
            if (EditorApplication.timeSinceStartup >= _nextScan)
            {
                _holders = ChannelHolders.Of(_channel);
                _nextScan = EditorApplication.timeSinceStartup + ScanInterval;
            }

            List<ListenerGroup> listening = ListenerGroup.From(listeners);
            List<ListenerGroup> notListening = ListenerGroup.NotListening(_holders, listeners);
            string content = string.Join("\n", listening.Concat(notListening)
                .Select(group => $"{group.Name}:{string.Join("|", group.Owners.Select(ListenerGroup.PathOf))}"));
            if (content == _shown)
                return;

            _shown = content;
            _connections.Clear();
            if (Application.isPlaying)
            {
                AddSection($"Listeners ({listeners.Count})", listening, "Nobody is listening. Raising this channel has no effect.");
                AddSection("Connected but not listening", notListening, null,
                    "These objects hold the channel in a field but have not subscribed. That is normal if they only raise or read it.");
            }
            else
            {
                AddSection("Connected objects", notListening, "No object in the open scenes and no loaded asset holds this channel.");
            }
        }

        private void AddSection(string title, List<ListenerGroup> groups, string emptyText, string hint = null)
        {
            if (groups.Count == 0 && emptyText == null)
                return;

            _connections.Add(new Label(title)
            {
                tooltip = hint,
                style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 8f, marginBottom = 2f }
            });
            if (groups.Count == 0)
                _connections.Add(new Label(emptyText) { style = { color = WarningColor, paddingLeft = Indent } });
            foreach (ListenerGroup group in groups)
                AddGroup(title, group);
        }

        private void AddGroup(string section, ListenerGroup group)
        {
            if (group.Owners.Count == 1)
            {
                Object owner = group.Owners[0];
                _connections.Add(CreateRow(string.Empty, group.Name, ListenerGroup.PathOf(owner), () => Select(owner), group.FindScript()));
                return;
            }

            // Rows are created on demand, because a group can hold hundreds of clones.
            string key = $"{section.Split('(')[0]}/{group.Name}";
            var members = new VisualElement();
            VisualElement header = null;

            void ShowMembers()
            {
                bool isExpanded = _expanded.Contains(key);
                header.Q<Label>(ArrowName).text = isExpanded ? "\u25bc" : "\u25b6";
                members.Clear();
                if (isExpanded)
                    group.Owners.ForEach(owner => members.Add(CreateRow(string.Empty, string.Empty, ListenerGroup.PathOf(owner), () => Select(owner), null)));
            }

            header = CreateRow(string.Empty, group.Name, $"\u00d7{group.Owners.Count}", () =>
            {
                if (!_expanded.Remove(key))
                    _expanded.Add(key);
                ShowMembers();
            }, group.FindScript());
            ShowMembers();
            _connections.Add(header);
            _connections.Add(members);
        }

        private static VisualElement CreateRow(string arrow, string name, string place, Action click, MonoScript script)
        {
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, height = RowHeight } };
            row.Add(new Label(arrow) { name = ArrowName, style = { width = Indent, fontSize = 9f } });
            row.Add(new Label(name) { tooltip = name, style = { width = Length.Percent(35f), overflow = Overflow.Hidden, textOverflow = TextOverflow.Ellipsis } });
            row.Add(new Label(place) { tooltip = place, style = { flexGrow = 1f, flexShrink = 1f, flexBasis = 0f, overflow = Overflow.Hidden, textOverflow = TextOverflow.Ellipsis } });
            if (script != null)
                row.Add(new Button(() => AssetDatabase.OpenAsset(script)) { text = "Script", tooltip = "Open the script" });

            row.AddManipulator(new Clickable(click));
            row.RegisterCallback<MouseEnterEvent>(_ => row.style.backgroundColor = s_hoverColor);
            row.RegisterCallback<MouseLeaveEvent>(_ => row.style.backgroundColor = StyleKeyword.Null);
            return row;
        }

        private static void Select(Object owner)
        {
            if (owner == null)
                return;

            GameObject gameObject = ListenerGroup.GameObjectOf(owner);
            Object target = gameObject != null ? gameObject : owner;
            Selection.activeObject = target;
            EditorGUIUtility.PingObject(target);
        }
    }
}
