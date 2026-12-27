using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Yasin.EventBoard2.Editor
{
    /// <summary>Finds loaded components and ScriptableObjects that hold a channel in a serialized field.</summary>
    internal static class ChannelHolders
    {
        // Reading an object is slow, so types that cannot hold a channel are skipped.
        private static readonly Dictionary<Type, bool> s_canHoldChannel = new Dictionary<Type, bool>();

        /// <summary>Components in the open scenes, including disabled ones, followed by ScriptableObjects in memory.</summary>
        public static List<Object> Of(ChannelBase channel) => Object
            .FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID)
            .Concat<Object>(Resources.FindObjectsOfTypeAll<ScriptableObject>().Where(asset => !IsOwnObject(asset)))
            .Where(candidate => CanHoldChannel(candidate.GetType()) && Holds(candidate, channel))
            .ToList();

        /// <summary>Groups contain every channel, and windows and inspectors only display them.</summary>
        private static bool IsOwnObject(ScriptableObject asset) =>
            asset is ChannelGroup || asset is ChannelBase || asset is EditorWindow || asset is UnityEditor.Editor;

        private static bool Holds(Object holder, ChannelBase channel)
        {
            var visited = new HashSet<long>();
            using (var serialized = new SerializedObject(holder))
            {
                SerializedProperty property = serialized.GetIterator();
                bool enterChildren = true;
                while (property.Next(enterChildren))
                {
                    if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue == channel)
                        return true;

                    // Managed references can form cycles.
                    enterChildren = property.propertyType == SerializedPropertyType.Generic
                        || (property.propertyType == SerializedPropertyType.ManagedReference && visited.Add(property.managedReferenceId));
                }
            }
            return false;
        }

        private static bool CanHoldChannel(Type type)
        {
            if (!s_canHoldChannel.TryGetValue(type, out bool result))
                s_canHoldChannel[type] = result = CanHoldChannel(type, new HashSet<Type>());
            return result;
        }

        private static bool CanHoldChannel(Type type, HashSet<Type> visited)
        {
            if (!visited.Add(type))
                return false;

            for (Type current = type; current != null && current != typeof(MonoBehaviour) && current != typeof(ScriptableObject) && current != typeof(object); current = current.BaseType)
            {
                foreach (FieldInfo field in current.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    Type held = ChannelTypes.FieldElementType(field.FieldType);
                    if (typeof(ChannelBase).IsAssignableFrom(held) || field.IsDefined(typeof(SerializeReference)))
                        return true;
                    if (held.IsSerializable && !held.IsPrimitive && !held.IsEnum && held != typeof(string)
                        && !typeof(Object).IsAssignableFrom(held) && CanHoldChannel(held, visited))
                        return true;
                }
            }
            return false;
        }
    }
}
