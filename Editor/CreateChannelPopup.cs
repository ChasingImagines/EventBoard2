using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Yasin.EventBoard2.Editor
{
    /// <summary>Small form for creating a channel without leaving the Inspector.</summary>
    internal sealed class CreateChannelPopup : PopupWindowContent
    {
        private const string NameControl = "EventBoard2.ChannelName";
        private const string LastGroupKey = "EventBoard2.LastGroup";

        private readonly Type _fieldType;
        private readonly List<Type> _types;
        private readonly Action<ChannelBase> _onCreated;

        private string _name;
        private int _typeIndex;
        private int _groupIndex;
        private bool _focused;

        public CreateChannelPopup(Type fieldType, string suggestedName, Action<ChannelBase> onCreated)
        {
            _fieldType = fieldType;
            _types = ChannelTypes.AssignableTo(fieldType);
            _name = suggestedName;
            _onCreated = onCreated;

            string lastGroup = SessionState.GetString(LastGroupKey, string.Empty);
            _groupIndex = Math.Max(0, ChannelAssets.Groups.ToList().FindIndex(group => group.name == lastGroup));
        }

        public override Vector2 GetWindowSize() => new Vector2(320f, _types.Count == 0 ? 110f : 104f);

        public override void OnGUI(Rect rect)
        {
            if (_types.Count == 0)
            {
                DrawMissingClass();
                return;
            }

            Event current = Event.current;
            bool confirmed = current.type == EventType.KeyDown
                             && (current.keyCode == KeyCode.Return || current.keyCode == KeyCode.KeypadEnter);

            EditorGUIUtility.labelWidth = 60f;
            EditorGUILayout.Space(4f);

            GUI.SetNextControlName(NameControl);
            _name = EditorGUILayout.TextField("Name", _name);
            _typeIndex = EditorGUILayout.Popup("Type", _typeIndex, _types.Select(ChannelTypes.Label).ToArray());

            // The final entry creates a new group.
            IReadOnlyList<ChannelGroup> groups = ChannelAssets.Groups;
            string[] options = groups.Select(group => group.name).Append("New group\u2026").ToArray();
            _groupIndex = EditorGUILayout.Popup("Group", Mathf.Min(_groupIndex, groups.Count), options);

            if (!_focused)
            {
                _focused = true;
                EditorGUI.FocusTextInControl(NameControl);
            }

            if (GUILayout.Button("Create") || confirmed)
            {
                Create(_groupIndex < groups.Count ? groups[_groupIndex] : null);
                GUIUtility.ExitGUI();
            }
        }

        private void Create(ChannelGroup group)
        {
            editorWindow.Close();

            if (group == null)
                group = ChannelAssets.CreateGroupWithDialog();
            if (group == null)
                return;

            SessionState.SetString(LastGroupKey, group.name);
            ChannelBase channel = ChannelAssets.AddChannel(group, _types[_typeIndex], _name);
            if (channel != null)
                _onCreated(channel);
        }

        private void DrawMissingClass()
        {
            string type = ChannelTypes.Label(_fieldType);
            string code = $"public sealed class {type}Channel : Yasin.EventBoard2.Channel<{type}> {{ }}";
            EditorGUILayout.HelpBox($"No channel class exists for {type} yet. Add this to a file named {type}Channel.cs:", MessageType.Info);
            EditorGUILayout.SelectableLabel(code, EditorStyles.textField, GUILayout.Height(18f));
            if (GUILayout.Button("Copy"))
                EditorGUIUtility.systemCopyBuffer = code;
        }
    }
}
