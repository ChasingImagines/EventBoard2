using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Yasin.EventBoard2.Editor;
using Object = UnityEngine.Object;

namespace Yasin.EventBoard2.Tests
{
    internal sealed class AutomationTests
    {
        [Serializable]
        private sealed class Slot
        {
            public Channel<string> text;
        }

        private sealed class Holder : MonoBehaviour
        {
            public Slot[] slots;
            public Channel<int> number;
        }

        private string _folder;
        private string _group;

        [SetUp]
        public void SetUp()
        {
            // Unique, so that groups of the surrounding project cannot interfere.
            _group = "Test" + Guid.NewGuid().ToString("N");
            _folder = $"Assets/{_group}";
        }

        [TearDown]
        public void TearDown() => AssetDatabase.DeleteAsset(_folder);

        private ChannelAutomation.ChannelInfo Create(string name, string type, string value = null, bool saved = false) =>
            ChannelAutomation.Create($"{_group}/{name}", type, value, saved, folder: $"{_folder}/Nested");

        [TestCase("int", "-5", "-5")]
        [TestCase("float", "1.5", "1.5")]
        [TestCase("bool", "true", "true")]
        [TestCase("string", "plain \"text\"", "\"plain \\\"text\\\"\"")]
        [TestCase("string", "\"quoted\"", "\"quoted\"")]
        [TestCase("IntPair", "{\"a\":1,\"b\":2}", "{\"a\":1,\"b\":2}")]
        [TestCase("Vector2", "{\"x\":1.0,\"y\":2.0}", "{\"x\":1.0,\"y\":2.0}")]
        public void Create_StoresDefault(string type, string value, string expected)
        {
            ChannelAutomation.ChannelInfo created = Create("Value", type, value);
            Assert.That(created.defaultValue, Is.EqualTo(expected));
            Assert.That(created.value, Is.EqualTo(expected));
            Assert.That(created.asset, Is.EqualTo($"{_folder}/Nested/{_group}.asset"));
        }

        [TestCase("int", "abc")]
        [TestCase("int", "1.5")]
        [TestCase("float", "1,5")]
        [TestCase("bool", "yes")]
        [TestCase("Vector2", "5")]
        [TestCase("Vector2", "{broken")]
        [TestCase("signal", "1")]
        [TestCase("GameObject", "Assets/none.prefab")]
        [TestCase("nonsense", null)]
        public void Create_InvalidInputLeavesNothingBehind(string type, string value)
        {
            Assert.Throws<ArgumentException>(() => Create("Value", type, value));
            Assert.That(ChannelAutomation.List(_group), Is.Empty);
            Assert.That(AssetDatabase.IsValidFolder(_folder), Is.False);
        }

        [TestCase("NoGroup")]
        [TestCase("Group/")]
        [TestCase("")]
        [TestCase(null)]
        public void Create_RejectsInvalidNames(string name) =>
            Assert.Throws<ArgumentException>(() => ChannelAutomation.Create(name, "int", folder: _folder));

        [TestCase("../Outside")]
        [TestCase("Assets/../Outside")]
        [TestCase("Packages/x")]
        public void Create_RejectsFoldersOutsideAssets(string folder) =>
            Assert.Throws<ArgumentException>(() => ChannelAutomation.Create($"{_group}/Value", "int", folder: folder));

        [Test]
        public void Update_ChangesOnlyGivenSettings()
        {
            Create("Health", "int", "100", saved: true);
            ChannelAutomation.ChannelInfo updated = ChannelAutomation.Update($"{_group}/Health", description: "Lives");
            Assert.That((updated.defaultValue, updated.saved, updated.description), Is.EqualTo(("100", true, "Lives")));

            updated = ChannelAutomation.Update($"{_group}/Health", "50", false);
            Assert.That((updated.defaultValue, updated.saved, updated.description), Is.EqualTo(("50", false, "Lives")));
        }

        [Test]
        public void DuplicateNames_AreRejected()
        {
            Create("Health", "int");
            Create("Mana", "int");
            Assert.Throws<ArgumentException>(() => Create("Health", "int"));
            Assert.Throws<ArgumentException>(() => ChannelAutomation.Rename($"{_group}/Mana", "Health"));
        }

        [Test]
        public void RenameAndDelete()
        {
            Create("Health", "int");
            Assert.That(ChannelAutomation.Rename($"{_group}/Health", "Life").channel, Is.EqualTo($"{_group}/Life"));

            ChannelAutomation.Delete($"{_group}/Life");
            var error = Assert.Throws<ArgumentException>(() => ChannelAutomation.Delete($"{_group}/Life"));
            Assert.That(error.Message, Does.Contain("No channel"));
        }

        [Test]
        public void SavedIsRejectedWhereItHasNoEffect()
        {
            Assert.Throws<ArgumentException>(() => Create("Event", "signal", saved: true));
            Assert.Throws<ArgumentException>(() => Create("Target", "GameObject", saved: true));
        }

        [Test]
        public void Assign_ChecksType()
        {
            Create("Number", "int");
            Create("Text", "string");
            var holder = new GameObject(_group).AddComponent<Holder>();
            try
            {
                ChannelAutomation.Assign(_group, nameof(Holder), "number", $"{_group}/Number");
                Assert.That(holder.number.name, Is.EqualTo("Number"));
                Assert.Throws<ArgumentException>(() => ChannelAutomation.Assign(_group, nameof(Holder), "number", $"{_group}/Text"));
                Assert.Throws<ArgumentException>(() => ChannelAutomation.Assign(_group, nameof(Holder), "other", $"{_group}/Number"));
                Assert.That(holder.number.name, Is.EqualTo("Number"));

                holder.slots = new[] { new Slot() };
                ChannelAutomation.Assign(_group, nameof(Holder), "slots.Array.data[0].text", $"{_group}/Text");
                Assert.That(holder.slots[0].text.name, Is.EqualTo("Text"));
                Assert.Throws<ArgumentException>(() => ChannelAutomation.Assign(_group, nameof(Holder), "slots.Array.data[0].text", $"{_group}/Number"));
            }
            finally
            {
                Object.DestroyImmediate(holder.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator Raise_WorksOnlyInPlayMode()
        {
            Create("Number", "int", "1");
            Create("Event", "signal");
            Assert.Throws<ArgumentException>(() => ChannelAutomation.Raise($"{_group}/Number", "2"));

            bool optionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            EnterPlayModeOptions options = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            try
            {
                yield return new EnterPlayMode(false);
                ChannelAutomation.ChannelInfo raised = ChannelAutomation.Raise($"{_group}/Number", "2");
                Assert.That((raised.value, raised.defaultValue), Is.EqualTo(("2", "1")));
                Assert.DoesNotThrow(() => ChannelAutomation.Raise($"{_group}/Event"));
                Assert.Throws<ArgumentException>(() => ChannelAutomation.Raise($"{_group}/Number"));
                Assert.Throws<ArgumentException>(() => ChannelAutomation.Raise($"{_group}/Event", "2"));
                yield return new ExitPlayMode();
            }
            finally
            {
                EditorSettings.enterPlayModeOptions = options;
                EditorSettings.enterPlayModeOptionsEnabled = optionsEnabled;
            }
        }
    }
}
