using System;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Yasin.EventBoard2.Editor
{
    [CustomEditor(typeof(ChannelBase), true)]
    internal sealed class ChannelEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            AddFields(root, serializedObject);
            root.Add(new ChannelLiveView((ChannelBase)target) { style = { marginTop = 8f } });
            return root;
        }

        /// <summary>Adds the editable fields of a channel, leaving out those that do not apply to its type.</summary>
        internal static void AddFields(VisualElement parent, SerializedObject channel)
        {
            AddField(parent, channel, "defaultValue");
            if (((ChannelBase)channel.targetObject).CanBeSaved)
                AddField(parent, channel, "saved");
            AddField(parent, channel, "description");
        }

        private static void AddField(VisualElement parent, SerializedObject channel, string propertyName)
        {
            // Null for signals, and for value types Unity cannot serialize.
            SerializedProperty property = channel.FindProperty(propertyName);
            if (property == null)
                return;

            var field = new PropertyField(property);
            field.Bind(channel);
            parent.Add(field);
        }
    }

    [CustomEditor(typeof(ChannelGroup))]
    internal sealed class ChannelGroupEditor : UnityEditor.Editor
    {
        private VisualElement _list;
        private string _search = string.Empty;

        private ChannelGroup Group => (ChannelGroup)target;

        private void OnEnable() => ChannelAssets.Changed += Rebuild;

        private void OnDisable() => ChannelAssets.Changed -= Rebuild;

        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            root.Add(CreateAddRow());

            var search = new ToolbarSearchField { style = { width = StyleKeyword.Auto, marginTop = 4f, marginBottom = 4f } };
            search.RegisterValueChangedCallback(change =>
            {
                _search = change.newValue;
                Rebuild();
            });
            root.Add(search);

            _list = new VisualElement();
            root.Add(_list);

            Rebuild();
            return root;
        }

        private VisualElement CreateAddRow()
        {
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            var name = new TextField { value = "NewChannel", style = { flexGrow = 1f, flexShrink = 1f } };
            var type = new PopupField<Type>(ChannelTypes.All.ToList(), 0, ChannelTypes.Label, ChannelTypes.Label)
            {
                style = { width = 110f }
            };
            row.Add(name);
            row.Add(type);
            row.Add(new Button(() => ChannelAssets.AddChannel(Group, type.value, name.value)) { text = "Add" });
            return row;
        }

        private void Rebuild()
        {
            if (_list == null || target == null)
                return;

            _list.Clear();

            foreach (ChannelBase channel in ChannelAssets.ChannelsOf(Group))
            {
                if (channel.name.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0)
                    _list.Add(CreateCard(channel));
            }

            if (_list.childCount == 0)
                _list.Add(new Label(_search.Length > 0 ? "No matching channels." : "No channels yet."));
        }

        private static VisualElement CreateCard(ChannelBase channel)
        {
            var card = new HelpBox { style = { flexDirection = FlexDirection.Column, alignItems = Align.Stretch, marginBottom = 4f } };
            card.Clear();

            var header = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
            var name = new TextField
            {
                value = channel.name,
                isDelayed = true,
                style = { flexGrow = 1f, flexShrink = 1f, unityFontStyleAndWeight = FontStyle.Bold }
            };
            name.RegisterValueChangedCallback(change => ChannelAssets.RenameChannel(channel, change.newValue));

            header.Add(name);
            header.Add(new Label(ChannelTypes.Label(channel.GetType())) { style = { marginLeft = 6f, marginRight = 6f } });
            header.Add(new Button(() => ConfirmRemove(channel)) { text = "Delete" });
            card.Add(header);

            ChannelEditor.AddFields(card, new SerializedObject(channel));
            return card;
        }

        private static void ConfirmRemove(ChannelBase channel)
        {
            bool confirmed = EditorUtility.DisplayDialog(
                "Delete channel",
                $"Delete '{channel.name}'? Fields that use it will show as missing. The References tab in the EventBoard window lists them.",
                "Delete", "Cancel");
            if (confirmed)
                ChannelAssets.RemoveChannel(channel);
        }
    }
}
