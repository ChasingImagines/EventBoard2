using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace Yasin.EventBoard2.Editor
{
    /// <summary>
    /// Field for channel references: a searchable list of matching channels, a button to locate the
    /// assigned one and a button to create a new one in place.
    /// </summary>
    /// <remarks>Uses IMGUI because it works in both UI Toolkit and custom IMGUI inspectors.</remarks>
    [CustomPropertyDrawer(typeof(ChannelBase), true)]
    internal sealed class ChannelDrawer : PropertyDrawer
    {
        private const float ButtonWidth = 22f;

        private static readonly Color s_missingTint = new Color(1f, 0.5f, 0.5f);

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            Type fieldType = ChannelTypes.FieldElementType(fieldInfo.FieldType);
            var channel = property.objectReferenceValue as ChannelBase;

            label = EditorGUI.BeginProperty(position, label, property);
            if (channel != null && channel.Description.Length > 0)
                label.tooltip = channel.Description;

            Rect content = EditorGUI.PrefixLabel(position, label);
            int indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;

            var createRect = new Rect(content.xMax - ButtonWidth, content.y, ButtonWidth, content.height);
            var locateRect = new Rect(createRect.x - ButtonWidth, content.y, ButtonWidth, content.height);
            var fieldRect = new Rect(content.x, content.y, locateRect.x - content.x - 2f, content.height);

            HandleDrop(fieldRect, property, fieldType);

            Color background = GUI.backgroundColor;
            if (IsMissing(property))
                GUI.backgroundColor = s_missingTint;

            if (EditorGUI.DropdownButton(fieldRect, FieldText(property, channel, fieldType), FocusType.Keyboard))
                new ChannelDropdown(fieldType, selected => Assign(property, selected)).Show(fieldRect);

            GUI.backgroundColor = background;

            using (new EditorGUI.DisabledScope(channel == null))
            {
                if (GUI.Button(locateRect, new GUIContent("\u2299", "Show in Project"), EditorStyles.miniButtonLeft))
                    EditorGUIUtility.PingObject(channel);
            }

            if (GUI.Button(createRect, new GUIContent("+", "Create a new channel and assign it"), EditorStyles.miniButtonRight))
            {
                PopupWindow.Show(createRect, new CreateChannelPopup(
                    fieldType, SuggestName(property.displayName), created => Assign(property, created)));
            }

            EditorGUI.indentLevel = indent;
            EditorGUI.EndProperty();
        }

        /// <summary>"Health Channel" becomes "Health".</summary>
        internal static string SuggestName(string fieldLabel)
        {
            string name = fieldLabel.Replace(" ", string.Empty);
            const string suffix = "Channel";
            if (name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.Ordinal))
                name = name.Substring(0, name.Length - suffix.Length);
            return name.StartsWith("Element", StringComparison.Ordinal) ? "NewChannel" : name;
        }

        /// <summary>Distinguishes a reference to a deleted channel from an empty field.</summary>
        private static bool IsMissing(SerializedProperty property) =>
            !property.hasMultipleDifferentValues
            && property.objectReferenceValue == null
            && property.objectReferenceInstanceIDValue != 0;

        private static GUIContent FieldText(SerializedProperty property, ChannelBase channel, Type fieldType)
        {
            if (property.hasMultipleDifferentValues)
                return new GUIContent("\u2014");

            string type = ChannelTypes.Label(fieldType);
            if (channel == null)
                return new GUIContent(IsMissing(property) ? $"Missing ({type})" : $"None ({type})");

            string text = ChannelAssets.DisplayName(channel);
            if (Application.isPlaying && channel.ValueType != null)
                text += $"  =  {channel.DescribeValue()}";
            return new GUIContent(text);
        }

        private static void HandleDrop(Rect rect, SerializedProperty property, Type fieldType)
        {
            Event current = Event.current;
            if (!GUI.enabled || !rect.Contains(current.mousePosition))
                return;
            if (current.type != EventType.DragUpdated && current.type != EventType.DragPerform)
                return;

            UnityEngine.Object dragged = DragAndDrop.objectReferences.FirstOrDefault(fieldType.IsInstanceOfType);
            if (dragged == null)
                return;

            DragAndDrop.visualMode = DragAndDropVisualMode.Link;
            if (current.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                property.objectReferenceValue = dragged;
            }
            current.Use();
        }

        private static void Assign(SerializedProperty property, ChannelBase channel)
        {
            // The property passed to OnGUI may be disposed by the time a popup closes.
            var serialized = new SerializedObject(property.serializedObject.targetObjects);
            SerializedProperty target = serialized.FindProperty(property.propertyPath);
            if (target == null)
                return;

            target.objectReferenceValue = channel;
            serialized.ApplyModifiedProperties();
        }

        private sealed class ChannelDropdown : AdvancedDropdown
        {
            private readonly Type _fieldType;
            private readonly Action<ChannelBase> _onSelected;

            public ChannelDropdown(Type fieldType, Action<ChannelBase> onSelected) : base(new AdvancedDropdownState())
            {
                _fieldType = fieldType;
                _onSelected = onSelected;
                minimumSize = new Vector2(260f, 280f);
            }

            protected override AdvancedDropdownItem BuildRoot()
            {
                var root = new AdvancedDropdownItem($"Channels ({ChannelTypes.Label(_fieldType)})");
                root.AddChild(new ChannelItem("None", null));

                foreach (ChannelGroup group in ChannelAssets.Groups)
                {
                    List<ChannelBase> matches = ChannelAssets.ChannelsOf(group).Where(_fieldType.IsInstanceOfType).ToList();
                    if (matches.Count == 0)
                        continue;

                    var folder = new AdvancedDropdownItem(group.name);
                    foreach (ChannelBase channel in matches)
                        folder.AddChild(new ChannelItem(channel.name, channel));
                    root.AddChild(folder);
                }
                return root;
            }

            protected override void ItemSelected(AdvancedDropdownItem item)
            {
                if (item is ChannelItem selected)
                    _onSelected(selected.Channel);
            }

            private sealed class ChannelItem : AdvancedDropdownItem
            {
                public readonly ChannelBase Channel;

                public ChannelItem(string label, ChannelBase channel) : base(label) => Channel = channel;
            }
        }
    }
}
