using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Yasin.EventBoard2.Tests
{
    internal sealed class BoardTests
    {
        private readonly List<Object> _created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object created in _created)
                Object.DestroyImmediate(created);
            _created.Clear();
            Board.ResetRuntimeState();
        }

        private T Create<T>(string id, bool saved = true) where T : ChannelBase
        {
            var channel = ScriptableObject.CreateInstance<T>();
            channel.name = id;
            _created.Add(channel);
            Configure(channel, id, saved);
            return channel;
        }

        private static void Configure(ChannelBase channel, string id, bool saved)
        {
            var serialized = new SerializedObject(channel);
            serialized.FindProperty("id").stringValue = id;
            serialized.FindProperty("saved").boolValue = saved;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        [Test]
        public void ExportImport_RestoresOnlySavedChannels()
        {
            var gold = Create<IntChannel>("gold");
            var temporary = Create<IntChannel>("temporary", saved: false);
            gold.Raise(10);
            temporary.Raise(20);
            string json = Board.ExportJson();

            gold.Raise(0);
            temporary.Raise(0);
            Assert.That(Board.ImportJson(json), Is.True);

            Assert.That(gold.Value, Is.EqualTo(10));
            Assert.That(temporary.Value, Is.Zero);
        }

        [Test]
        public void ExportImport_WorksWithCommaDecimalCulture()
        {
            CultureInfo previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
                var speed = Create<FloatChannel>("speed");
                var position = Create<Vector3Channel>("position");
                var pair = Create<IntPairChannel>("pair");
                speed.Raise(1.5f);
                position.Raise(new Vector3(0.25f, 2f, -3.5f));
                pair.Raise(new IntPair { a = 1, b = 2 });

                string json = Board.ExportJson();
                Board.ResetValues();
                Board.ImportJson(json);

                Assert.That(speed.Value, Is.EqualTo(1.5f));
                Assert.That(position.Value, Is.EqualTo(new Vector3(0.25f, 2f, -3.5f)));
                Assert.That(pair.Value, Is.EqualTo(new IntPair { a = 1, b = 2 }));
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        [Test]
        public void Import_NotifiesAfterAllChannelsAreRestored()
        {
            var first = Create<IntChannel>("first");
            var second = Create<IntChannel>("second");
            first.Raise(1);
            second.Raise(2);
            string json = Board.ExportJson();
            Board.ResetValues();

            int sumSeenByFirst = 0;
            int sumSeenBySecond = 0;
            first.Subscribe(() => sumSeenByFirst = first.Value + second.Value);
            second.Subscribe(() => sumSeenBySecond = first.Value + second.Value);
            Board.ImportJson(json);

            Assert.That((sumSeenByFirst, sumSeenBySecond), Is.EqualTo((3, 3)));
        }

        [Test]
        public void Import_KeepsValuesOfChannelsThatAreNotLoaded()
        {
            var channel = Create<IntChannel>("late");
            channel.Raise(42);
            string json = Board.ExportJson();
            Object.DestroyImmediate(channel);

            Board.ImportJson(json);
            Assert.That(Board.ExportJson(), Is.EqualTo(json), "must survive another save");

            var loadedLater = Create<IntChannel>("late");
            Board.Unregister(loadedLater);
            Board.Register(loadedLater);
            Assert.That(loadedLater.Value, Is.EqualTo(42));
        }

        [Test]
        public void Import_UnreadableValueFallsBackToDefault()
        {
            var channel = Create<IntChannel>("gold");
            channel.Raise(5);
            LogAssert.Expect(LogType.Warning, new Regex("could not be read"));
            Assert.That(Board.ImportJson("{\"version\":1,\"entries\":[{\"id\":\"gold\",\"value\":\"{broken\"}]}"), Is.True);
            Assert.That(channel.Value, Is.Zero);
        }

        [TestCase("not json")]
        [TestCase("{}")]
        [TestCase("{\"version\":99,\"entries\":[]}")]
        public void Import_InvalidSnapshotChangesNothing(string json)
        {
            var channel = Create<IntChannel>("gold");
            channel.Raise(5);
            LogAssert.Expect(LogType.Warning, new Regex("Snapshot"));
            Assert.That(Board.ImportJson(json), Is.False);
            Assert.That(channel.Value, Is.EqualTo(5));
        }

        [Test]
        public void Export_ReportsDuplicateIds()
        {
            Create<IntChannel>("same").Raise(1);
            Create<IntChannel>("same").Raise(2);
            LogAssert.Expect(LogType.Error, new Regex("used by another"));
            Board.ExportJson();
        }

        [Test]
        public void ResetValues_CanKeepSavedChannels()
        {
            var saved = Create<IntChannel>("saved");
            var temporary = Create<IntChannel>("temporary", saved: false);
            saved.Raise(1);
            temporary.Raise(1);
            Board.ResetValues(keepSaved: true);
            Assert.That((saved.Value, temporary.Value), Is.EqualTo((1, 0)));
        }

#if EVENTBOARD2_NEWTONSOFT
        [Test]
        public void Newtonsoft_HandlesUnityStructsAndDictionaries()
        {
            var serializer = new NewtonsoftValueSerializer();

            void RoundTrip<T>(T value)
            {
                string text = serializer.Serialize(value);
                Assert.That(serializer.TryDeserialize(text, out T result), Is.True, text);
                Assert.That(result, Is.EqualTo(value), text);
            }

            RoundTrip(new Vector2(1.5f, 2f));
            RoundTrip(new Vector3(1.5f, 2f, 3f));
            RoundTrip(new Vector4(1f, 2f, 3f, 4f));
            RoundTrip(new Vector2Int(1, 2));
            RoundTrip(new Vector3Int(1, 2, 3));
            RoundTrip(new Quaternion(0f, 0f, 0f, 1f));
            RoundTrip(new Color(0.5f, 0.25f, 1f, 1f));
            RoundTrip(new Color32(1, 2, 3, 4));
            RoundTrip(new Rect(1f, 2f, 3f, 4f));
            RoundTrip(new Bounds(Vector3.one, Vector3.one * 2f));
            RoundTrip(new Dictionary<string, Vector3> { { "a", Vector3.up } });
            RoundTrip((int?)null);
            Assert.That(serializer.TryDeserialize("{broken", out int _), Is.False);
        }
#endif
    }
}
