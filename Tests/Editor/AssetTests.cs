using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Yasin.EventBoard2.Editor;

namespace Yasin.EventBoard2.Tests
{
    internal sealed class AssetTests
    {
        private string _folder;

        [SetUp]
        public void SetUp()
        {
            string name = "EventBoard2Tests_" + System.Guid.NewGuid().ToString("N");
            _folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", name));
        }

        [TearDown]
        public void TearDown() => AssetDatabase.DeleteAsset(_folder);

        private ChannelGroup CreateGroup(string name = "Player") => ChannelAssets.CreateGroup($"{_folder}/{name}.asset");

        [Test]
        public void EveryBuiltInChannelTypeSurvivesReload()
        {
            ChannelGroup group = CreateGroup();
            foreach (System.Type type in ChannelTypes.All)
                Assert.That(ChannelAssets.AddChannel(group, type, type.Name), Is.Not.Null, type.Name);

            string path = AssetDatabase.GetAssetPath(group);
            foreach (ChannelBase channel in group.channels.ToArray())
                Resources.UnloadAsset(channel);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            Assert.That(AssetDatabase.LoadAllAssetsAtPath(path).OfType<ChannelBase>().Select(channel => channel.GetType()),
                Is.EquivalentTo(ChannelTypes.All));
        }

        [Test]
        public void Names_AreUniqueWithinGroup()
        {
            ChannelGroup group = CreateGroup();
            ChannelBase first = ChannelAssets.AddChannel(group, typeof(IntChannel), "Health");
            ChannelBase second = ChannelAssets.AddChannel(group, typeof(IntChannel), " Health ");
            Assert.That(second.name, Is.Not.EqualTo(first.name));

            ChannelAssets.RenameChannel(second, "Mana");
            Assert.That(ChannelAssets.DisplayName(second), Is.EqualTo("Player/Mana"));
        }

        [Test]
        public void DuplicatedGroup_GetsNewIds()
        {
            ChannelGroup group = CreateGroup();
            string id = ChannelAssets.AddChannel(group, typeof(IntChannel), "Health").Id;
            AssetDatabase.CopyAsset($"{_folder}/Player.asset", $"{_folder}/Copy.asset");

            var copy = AssetDatabase.LoadAssetAtPath<ChannelGroup>($"{_folder}/Copy.asset");
            Assert.That(ChannelAssets.Repair(copy), Is.True);
            Assert.That(ChannelAssets.Repair(copy), Is.False);
            Assert.That(copy.channels.Single().Id, Is.Not.EqualTo(id));
            Assert.That(group.channels.Single().Id, Is.EqualTo(id));
        }

        [Test]
        public void RemoveChannel_CanBeUndone()
        {
            ChannelGroup group = CreateGroup();
            ChannelBase channel = ChannelAssets.AddChannel(group, typeof(IntChannel), "Health");
            string id = channel.Id;

            ChannelAssets.RemoveChannel(channel);
            Assert.That(group.channels, Is.Empty);

            Undo.PerformUndo();
            Assert.That(group.channels.Single().Id, Is.EqualTo(id));
        }

        [Test]
        public void Scanner_FindsUsedUnusedAndMissingChannels()
        {
            ChannelGroup group = CreateGroup();
            ChannelBase used = ChannelAssets.AddChannel(group, typeof(IntChannel), "Used");
            ChannelBase unused = ChannelAssets.AddChannel(group, typeof(IntChannel), "Unused");
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(group));
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(used, out string _, out long fileId);

            string valid = $"{_folder}/valid.prefab.txt";
            string broken = $"{_folder}/broken.prefab.txt";
            File.WriteAllText(valid, $"%YAML 1.1\n  health: {{fileID: {fileId}, guid: {guid},\n    type: 2}}\n");
            File.WriteAllText(broken, $"%YAML 1.1\n  health: {{fileID: 123,\n    guid: {guid}, type: 2}}\n");

            ReferenceScanner.Report report = ReferenceScanner.Scan(new[] { valid, broken });

            Assert.That(report.Usages[used], Is.EqualTo(new[] { valid }));
            Assert.That(report.Usages[unused], Is.Empty);
            Assert.That(report.FilesWithMissingChannels, Is.EqualTo(new[] { broken }));
        }

        [UnityTest]
        public IEnumerator PlayModeWithoutDomainReload_LeavesNoStateBehind()
        {
            bool optionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            EnterPlayModeOptions options = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            try
            {
                var channel = (IntChannel)ChannelAssets.AddChannel(CreateGroup(), typeof(IntChannel), "Health");
                channel.Raise(1);

                yield return new EnterPlayMode(false);
                Assert.That(channel.Value, Is.Zero, "state from edit mode");
                channel.Subscribe(() => { });
                channel.Raise(2);

                yield return new ExitPlayMode();
                Assert.That(channel.Value, Is.Zero, "state from play mode");
                Assert.That(channel.ListenerCount, Is.Zero);
            }
            finally
            {
                EditorSettings.enterPlayModeOptions = options;
                EditorSettings.enterPlayModeOptionsEnabled = optionsEnabled;
            }
        }

        [Test]
        public void Inspectors_CanBeCreatedForEveryChannelType()
        {
            ChannelGroup group = CreateGroup();
            foreach (System.Type type in ChannelTypes.All)
                ChannelAssets.AddChannel(group, type, type.Name);

            foreach (Object target in group.channels.Cast<Object>().Append(group))
            {
                UnityEditor.Editor editor = UnityEditor.Editor.CreateEditor(target);
                Assert.That(editor.CreateInspectorGUI().childCount, Is.GreaterThan(0), target.name);
                Object.DestroyImmediate(editor);
            }
        }

        [Test]
        public void ListenerDescription_HidesCompilerGeneratedNames()
        {
            int captured = 0;
            System.Action lambda = () => captured++;
            Assert.That(ChannelLiveView.DescribeMethod(lambda.Method),
                Is.EqualTo("AssetTests.ListenerDescription_HidesCompilerGeneratedNames (lambda)"));
        }

        [TestCase("Health Channel", "Health")]
        [TestCase("On Player Died", "OnPlayerDied")]
        [TestCase("Channel", "Channel")]
        [TestCase("Element 0", "NewChannel")]
        public void SuggestName_UsesFieldLabel(string label, string expected) =>
            Assert.That(ChannelDrawer.SuggestName(label), Is.EqualTo(expected));
    }
}
