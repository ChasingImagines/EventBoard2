using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using Yasin.EventBoard2.Editor;

namespace Yasin.EventBoard2.Tests
{
    internal sealed class TableTests
    {
        private string _group;
        private string _folder;

        [SetUp]
        public void SetUp()
        {
            _group = "Test" + Guid.NewGuid().ToString("N");
            _folder = $"Assets/{_group}";
        }

        [TearDown]
        public void TearDown() => AssetDatabase.DeleteAsset(_folder);

        private List<ChannelTable.Change> Import(string csv, bool dryRun = false) =>
            ChannelTable.Import(csv.Replace("G/", _group + "/"), dryRun, _folder);

        private ChannelAutomation.ChannelInfo Get(string name) =>
            ChannelAutomation.List(_group).Single(channel => channel.channel == $"{_group}/{name}");

        [Test]
        public void Import_CreatesChannelsAndGroup()
        {
            Import("channel,type,default,saved,description\n" +
                   "G/Health,int,100,true,\"Current health, never negative\"\n" +
                   "G/Spawn,Vector2,\"{\"\"x\"\":1.0,\"\"y\"\":2.0}\",,\n" +
                   "G/Died,signal,,,\n");

            Assert.That((Get("Health").defaultValue, Get("Health").saved, Get("Health").description),
                Is.EqualTo(("100", true, "Current health, never negative")));
            Assert.That(Get("Spawn").defaultValue, Is.EqualTo("{\"x\":1.0,\"y\":2.0}"));
            Assert.That(Get("Died").type, Is.EqualTo("signal"));
        }

        [Test]
        public void ExportedTable_ImportsWithoutChanges()
        {
            Import("channel,type,default,description\nG/A,string,plain,\nG/B,string,\"\"\"quoted\"\"\",\"line\nbreak; \"\"x\"\"\"\n" +
                   "G/C,string,,\nG/D,float,0.1,\nG/E,Color,,\nG/F,GameObject,,\nG/G,signal,,ığüşöç");
            string csv = ChannelTable.Export(_group);

            Assert.That(ChannelTable.Import(csv, folder: _folder), Is.Empty);
            Assert.That(ChannelTable.Import("\uFEFF" + csv.Replace("\n", "\r\n").Replace("line\r\n", "line\n"), folder: _folder), Is.Empty);
        }

        [Test]
        public void MissingColumns_StayUnchanged()
        {
            Import("channel,type,default,saved\nG/Health,int,100,true");
            List<ChannelTable.Change> changes = Import("channel;description\nG/Health;Lives");

            Assert.That(changes.Single().action, Is.EqualTo("update"));
            Assert.That((Get("Health").defaultValue, Get("Health").saved, Get("Health").description), Is.EqualTo(("100", true, "Lives")));
        }

        [Test]
        public void Ids_AllowRenamingAndSwapping()
        {
            Import("channel,type,default\nG/A,int,1\nG/B,int,2");
            string csv = ChannelTable.Export(_group)
                .Replace($"{_group}/A", "#").Replace($"{_group}/B", $"{_group}/A").Replace("#", $"{_group}/B");

            List<ChannelTable.Change> changes = ChannelTable.Import(csv, folder: _folder);

            Assert.That(changes.Select(change => change.action), Is.All.EqualTo("rename"));
            Assert.That((Get("A").defaultValue, Get("B").defaultValue), Is.EqualTo(("2", "1")));
        }

        [Test]
        public void InvalidRows_AreAllReportedAndNothingChanges()
        {
            Import("channel,type,default\nG/Health,int,100");
            var error = Assert.Throws<ArgumentException>(() => Import(
                "channel,type,default,id\n" +
                "G/New,int,5,\n" +
                "G/Bad,int,abc,\n" +
                "G/Health,float,,\n" +
                "G/Same,int,,\n" +
                "G/Same,int,,\n" +
                "G/Unknown,int,,ffffffff\n" +
                "G/Short,int\n"));

            foreach (int line in new[] { 3, 4, 6, 7, 8 })
                Assert.That(error.Message, Does.Contain($"Line {line}:"));
            Assert.That(error.Message, Does.Not.Contain("Line 2:"));
            Assert.That(ChannelAutomation.List(_group), Has.Count.EqualTo(1));
        }

        [TestCase("")]
        [TestCase("name,type\nG/A,int")]
        [TestCase("type\nint")]
        [TestCase("channel,type\n\"G/A,int")]
        public void MalformedTables_AreRejected(string csv) => Assert.Throws<ArgumentException>(() => Import(csv));

        [Test]
        public void DryRun_ChangesNothing()
        {
            Assert.That(Import("channel,type\nG/Health,int", dryRun: true).Single().action, Is.EqualTo("create"));
            Assert.That(AssetDatabase.IsValidFolder(_folder), Is.False);
        }

        [Test]
        public void Import_IsOneUndoStep()
        {
            Import("channel,type,default\nG/A,int,1\nG/B,int,2");
            Import("channel,type,default\nG/A,int,10\nG/B,int,20\nG/C,int,30");
            Undo.PerformUndo();

            Assert.That(ChannelAutomation.List(_group).Select(channel => channel.defaultValue), Is.EqualTo(new[] { "1", "2" }));
        }

        [Test]
        public void Import_HandlesManyChannels()
        {
            string csv = "channel,type,default\n" + string.Join("\n", Enumerable.Range(0, 300).Select(i => $"G/C{i},int,{i}"));
            Assert.That(Import(csv), Has.Count.EqualTo(300));
            Assert.That(ChannelTable.Import(ChannelTable.Export(_group), folder: _folder), Is.Empty);
        }
    }
}
