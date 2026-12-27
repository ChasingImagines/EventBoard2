using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Yasin.EventBoard2
{
    /// <summary>
    /// Serializer for types JsonUtility cannot handle, such as dictionaries, nullables and properties.
    /// Enable it with <c>Board.Serializer = new NewtonsoftValueSerializer();</c> before importing or exporting.
    /// </summary>
    public sealed class NewtonsoftValueSerializer : IValueSerializer
    {
        private readonly JsonSerializerSettings _settings;

        public NewtonsoftValueSerializer(JsonSerializerSettings settings = null) =>
            _settings = settings ?? CreateDefaultSettings();

        public static JsonSerializerSettings CreateDefaultSettings() => new JsonSerializerSettings
        {
            Culture = CultureInfo.InvariantCulture,
            Converters = new List<JsonConverter>
            {
                new UnityStructConverter<Vector2>(),
                new UnityStructConverter<Vector3>(),
                new UnityStructConverter<Vector4>(),
                new UnityStructConverter<Vector2Int>(),
                new UnityStructConverter<Vector3Int>(),
                new UnityStructConverter<Quaternion>(),
                new UnityStructConverter<Color>(),
                new UnityStructConverter<Color32>(),
                new UnityStructConverter<Rect>(),
                new UnityStructConverter<Bounds>()
            }
        };

        public string Serialize<T>(T value) => JsonConvert.SerializeObject(value, _settings);

        public bool TryDeserialize<T>(string data, out T value)
        {
            value = default;
            if (string.IsNullOrEmpty(data))
                return false;

            try
            {
                value = JsonConvert.DeserializeObject<T>(data, _settings);
                return true;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        /// <summary>
        /// Hands Unity structs to JsonUtility. Newtonsoft would follow properties such as Vector3.normalized endlessly.
        /// </summary>
        private sealed class UnityStructConverter<T> : JsonConverter<T> where T : struct
        {
            private const string Prefix = "{\"value\":";

            [Serializable]
            private struct Box
            {
                public T value;
            }

            public override void WriteJson(JsonWriter writer, T value, JsonSerializer serializer)
            {
                string boxed = JsonUtility.ToJson(new Box { value = value });
                writer.WriteRawValue(boxed.Substring(Prefix.Length, boxed.Length - Prefix.Length - 1));
            }

            public override T ReadJson(JsonReader reader, Type objectType, T existingValue, bool hasExistingValue, JsonSerializer serializer)
            {
                string json = JToken.Load(reader).ToString(Formatting.None);
                return JsonUtility.FromJson<Box>(Prefix + json + "}").value;
            }
        }
    }
}
