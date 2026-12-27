using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Yasin.EventBoard2.Editor
{
    /// <summary>Objects that use a channel in the same way, such as clones of a prefab that run the same method.</summary>
    internal sealed class ListenerGroup
    {
        /// <summary>Class and method, such as "Enemy.OnAlarm". Only the class if it does not listen.</summary>
        public readonly string Name;
        public readonly List<Object> Owners;

        private ListenerGroup(string name, IEnumerable<Object> owners)
        {
            Name = name;
            Owners = owners.ToList();
        }

        public static List<ListenerGroup> From(IEnumerable<ListenerInfo> listeners) => listeners
            .GroupBy(listener => Describe(listener.Callback.Method, listener.Owner), listener => listener.Owner)
            .Select(group => new ListenerGroup(group.Key, group))
            .ToList();

        /// <summary>Objects that hold the channel but are not among its listeners.</summary>
        public static List<ListenerGroup> NotListening(IEnumerable<Object> holders, IEnumerable<ListenerInfo> listeners)
        {
            var listening = new HashSet<Object>(listeners.Select(listener => listener.Owner).Where(owner => !(owner is null)));
            return holders
                .Where(holder => holder != null && !listening.Contains(holder))
                .GroupBy(holder => holder.GetType().Name)
                .Select(group => new ListenerGroup(group.Key, group))
                .ToList();
        }

        /// <summary>Script to open for this group, or null if the owner is not a component or asset.</summary>
        public MonoScript FindScript()
        {
            Object owner = Owners.FirstOrDefault(candidate => candidate != null);
            return owner is MonoBehaviour behaviour ? MonoScript.FromMonoBehaviour(behaviour)
                : owner is ScriptableObject asset ? MonoScript.FromScriptableObject(asset)
                : null;
        }

        /// <summary>Scene and hierarchy path, such as "Level1/Enemies/Goblin(Clone)", marked if disabled, or the asset path.</summary>
        public static string PathOf(Object owner)
        {
            if (owner is null)
                return "(no Unity object)";
            if (owner == null)
                return "(destroyed)";

            GameObject gameObject = GameObjectOf(owner);
            if (gameObject == null)
            {
                string assetPath = AssetDatabase.GetAssetPath(owner);
                if (assetPath.Length == 0)
                    return $"{owner.name} (created at runtime)";
                return AssetDatabase.IsMainAsset(owner) ? assetPath : $"{assetPath}/{owner.name}";
            }

            string path = gameObject.name;
            for (Transform parent = gameObject.transform.parent; parent != null; parent = parent.parent)
                path = $"{parent.name}/{path}";

            bool isDisabled = owner is Behaviour behaviour ? !behaviour.isActiveAndEnabled : !gameObject.activeInHierarchy;
            return $"{gameObject.scene.name}/{path}{(isDisabled ? " (disabled)" : string.Empty)}";
        }

        public static GameObject GameObjectOf(Object owner) =>
            owner is Component component ? component.gameObject : owner as GameObject;

        /// <summary>Turns compiler-generated names such as "&lt;&gt;c.&lt;Start&gt;b__0" into "Player.Start (lambda)".</summary>
        internal static string Describe(MethodInfo method, Object owner)
        {
            Type type = method.DeclaringType;
            while (type?.DeclaringType != null && type.Name.StartsWith("<", StringComparison.Ordinal))
                type = type.DeclaringType;

            // An inherited method is listed under the component that is actually on the object.
            if (!(owner is null) && type != null && type.IsInstanceOfType(owner))
                type = owner.GetType();

            string name = method.Name;
            int end = name.IndexOf('>');
            if (name.StartsWith("<", StringComparison.Ordinal) && end > 1)
                name = $"{name.Substring(1, end - 1)} (lambda)";
            return $"{type?.Name}.{name}";
        }
    }
}
