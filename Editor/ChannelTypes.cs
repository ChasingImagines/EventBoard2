using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace Yasin.EventBoard2.Editor
{
    /// <summary>Discovers concrete channel classes, including ones defined by the project.</summary>
    internal static class ChannelTypes
    {
        private static readonly Dictionary<Type, string> s_keywords = new Dictionary<Type, string>
        {
            { typeof(int), "int" },
            { typeof(float), "float" },
            { typeof(bool), "bool" },
            { typeof(string), "string" }
        };

        private static List<Type> s_all;

        /// <summary>Signal first, then alphabetical.</summary>
        public static IReadOnlyList<Type> All => s_all ??= TypeCache.GetTypesDerivedFrom<ChannelBase>()
            .Where(type => !type.IsAbstract && !type.IsGenericTypeDefinition)
            .OrderBy(type => type == typeof(SignalChannel) ? 0 : 1)
            .ThenBy(Label, StringComparer.OrdinalIgnoreCase)
            .ToList();

        /// <summary>Concrete classes that can be assigned to a field of the given type.</summary>
        public static List<Type> AssignableTo(Type fieldType) => All.Where(fieldType.IsAssignableFrom).ToList();

        /// <summary>Short name of what a channel (or channel field) carries, e.g. "int".</summary>
        public static string Label(Type channelType)
        {
            if (channelType == typeof(SignalChannel))
                return "signal";

            Type valueType = ValueTypeOf(channelType);
            if (valueType == null)
                return "any";

            return s_keywords.TryGetValue(valueType, out string keyword) ? keyword : ClassName(valueType);
        }

        public static Type ValueTypeOf(Type channelType)
        {
            for (Type type = channelType; type != null; type = type.BaseType)
            {
                if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Channel<>))
                    return type.GetGenericArguments()[0];
            }
            return null;
        }

        /// <summary>Element type for arrays and lists, otherwise the type itself.</summary>
        public static Type FieldElementType(Type fieldType)
        {
            if (fieldType.IsArray)
                return fieldType.GetElementType();

            return fieldType.IsGenericType && fieldType.GetGenericTypeDefinition() == typeof(List<>)
                ? fieldType.GetGenericArguments()[0]
                : fieldType;
        }

        private static string ClassName(Type type)
        {
            if (!type.IsGenericType)
                return type.Name;

            string name = type.Name.Substring(0, type.Name.IndexOf('`'));
            return $"{name}<{string.Join(", ", type.GetGenericArguments().Select(ClassName))}>";
        }
    }
}
