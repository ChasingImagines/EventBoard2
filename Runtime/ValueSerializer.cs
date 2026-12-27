using System;
using UnityEngine;

namespace Yasin.EventBoard2
{
    /// <summary>Converts a single channel value to and from text.</summary>
    public interface IValueSerializer
    {
        string Serialize<T>(T value);
        bool TryDeserialize<T>(string data, out T value);
    }

    /// <summary>Default serializer. Supports everything the Unity Inspector can serialize.</summary>
    public sealed class JsonUtilityValueSerializer : IValueSerializer
    {
        public static readonly JsonUtilityValueSerializer Instance = new JsonUtilityValueSerializer();

        // JsonUtility needs an object at the root and cannot express null by itself.
        [Serializable]
        private struct Box<T>
        {
            public bool isNull;
            public T value;
        }

        public string Serialize<T>(T value) =>
            JsonUtility.ToJson(new Box<T> { isNull = value == null, value = value });

        public bool TryDeserialize<T>(string data, out T value)
        {
            value = default;
            if (string.IsNullOrEmpty(data))
                return false;

            try
            {
                Box<T> box = JsonUtility.FromJson<Box<T>>(data);
                value = box.isNull ? default : box.value;
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }
    }
}
