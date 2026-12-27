using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Yasin.EventBoard2.Editor
{
    /// <summary>Play mode details of one channel: current value, manual raise and listeners.</summary>
    internal sealed class ChannelLiveView : VisualElement
    {
        private readonly ChannelBase _channel;
        private readonly Label _status = new Label();
        private readonly VisualElement _listeners = new VisualElement();
        private readonly List<ListenerInfo> _current = new List<ListenerInfo>();
        private readonly List<ListenerInfo> _shown = new List<ListenerInfo>();

        // Holds the value to raise. Editing a real channel of the same type supports every serializable value.
        private ChannelBase _draft;

        public ChannelLiveView(ChannelBase channel)
        {
            _channel = channel;
            _status.style.marginBottom = 4f;
            Add(_status);

            if (Application.isPlaying)
                AddRaiseControls();
            Add(_listeners);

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

                    var field = new PropertyField(draft.FindProperty("defaultValue"), "Value") { style = { flexGrow = 1f } };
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

            _channel.CopyListenersTo(_current);
            if (Matches(_current, _shown))
                return;

            _shown.Clear();
            _shown.AddRange(_current);
            _listeners.Clear();
            foreach (ListenerInfo listener in _shown)
                _listeners.Add(CreateListenerRow(listener));
        }

        private static bool Matches(List<ListenerInfo> a, List<ListenerInfo> b)
        {
            if (a.Count != b.Count)
                return false;

            for (int i = 0; i < a.Count; i++)
            {
                if (!ReferenceEquals(a[i].Callback, b[i].Callback))
                    return false;
            }
            return true;
        }

        private static VisualElement CreateListenerRow(ListenerInfo listener)
        {
            string method = DescribeMethod(listener.Callback.Method);
            Object owner = listener.Owner;
            if (owner == null)
                return new Label(method);

            return new Button(() =>
            {
                Selection.activeObject = owner;
                EditorGUIUtility.PingObject(owner);
            })
            {
                text = $"{owner.name}  \u2192  {method}",
                style = { unityTextAlign = TextAnchor.MiddleLeft }
            };
        }

        /// <summary>Turns compiler-generated names such as "&lt;&gt;c.&lt;Start&gt;b__0" into "Player.Start (lambda)".</summary>
        internal static string DescribeMethod(MethodInfo method)
        {
            Type type = method.DeclaringType;
            while (type?.DeclaringType != null && type.Name.StartsWith("<", StringComparison.Ordinal))
                type = type.DeclaringType;

            string name = method.Name;
            int end = name.IndexOf('>');
            if (name.StartsWith("<", StringComparison.Ordinal) && end > 1)
                name = $"{name.Substring(1, end - 1)} (lambda)";
            return $"{type?.Name}.{name}";
        }
    }
}
