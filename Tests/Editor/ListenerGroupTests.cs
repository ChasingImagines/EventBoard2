using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Yasin.EventBoard2.Editor;
using Object = UnityEngine.Object;

namespace Yasin.EventBoard2.Tests
{
    internal sealed class ListenerGroupTests
    {
        [Serializable]
        private sealed class Slot
        {
            public SignalChannel alarm;
        }

        private class Enemy : MonoBehaviour
        {
            public Slot[] slots;

            public void OnAlarm() { }
        }

        private sealed class Quest : ScriptableObject
        {
            public SignalChannel alarm;

            public void OnAlarm() { }
        }

        private sealed class Boss : Enemy { }

        private SignalChannel _alarm;
        private GameObject _root;

        [SetUp]
        public void SetUp()
        {
            _alarm = ScriptableObject.CreateInstance<SignalChannel>();
            _root = new GameObject("Enemies");
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_root);
            Object.DestroyImmediate(_alarm);
        }

        private T Spawn<T>(string name) where T : Enemy
        {
            var enemy = new GameObject(name).AddComponent<T>();
            enemy.transform.SetParent(_root.transform);
            _alarm.Subscribe(enemy.OnAlarm);
            return enemy;
        }

        private List<ListenerGroup> Groups()
        {
            var listeners = new List<ListenerInfo>();
            _alarm.CopyListenersTo(listeners);
            return ListenerGroup.From(listeners);
        }

        [Test]
        public void Clones_FormOneGroupPerComponentAndMethod()
        {
            for (int i = 0; i < 50; i++)
                Spawn<Enemy>("Goblin(Clone)");
            Boss boss = Spawn<Boss>("Boss");

            List<ListenerGroup> groups = Groups();

            Assert.That(groups.Select(group => (group.Name, group.Owners.Count)),
                Is.EqualTo(new[] { ("Enemy.OnAlarm", 50), ("Boss.OnAlarm", 1) }));
            Assert.That(groups[1].Owners[0], Is.SameAs(boss));
        }

        [Test]
        public void Path_NamesSceneAndParents()
        {
            Enemy enemy = Spawn<Enemy>("Goblin(Clone)");
            Assert.That(ListenerGroup.PathOf(enemy), Is.EqualTo($"{_root.scene.name}/Enemies/Goblin(Clone)"));

            Object.DestroyImmediate(enemy.gameObject);
            Assert.That(ListenerGroup.PathOf(enemy), Is.EqualTo("(destroyed)"));
            Assert.That(ListenerGroup.PathOf(null), Is.EqualTo("(no Unity object)"));
        }

        [Test]
        public void HoldersWithoutSubscription_AreFound()
        {
            Enemy listening = Spawn<Enemy>("Listening");
            Enemy silent = Spawn<Enemy>("Silent");
            Spawn<Enemy>("Unrelated");
            listening.slots = silent.slots = new[] { new Slot { alarm = _alarm } };
            _alarm.Unsubscribe(silent.OnAlarm);
            silent.gameObject.SetActive(false);

            var listeners = new List<ListenerInfo>();
            _alarm.CopyListenersTo(listeners);
            List<Object> users = ChannelHolders.Of(_alarm);

            Assert.That(users, Is.EquivalentTo(new[] { listening, silent }));
            ListenerGroup group = ListenerGroup.NotListening(users, listeners).Single();
            Assert.That(group.Name, Is.EqualTo("Enemy"));
            Assert.That(ListenerGroup.PathOf(group.Owners.Single()), Does.EndWith("Enemies/Silent (disabled)"));
        }

        [Test]
        public void ScriptableObjects_AreShownLikeComponents()
        {
            var quest = ScriptableObject.CreateInstance<Quest>();
            quest.name = "Rescue";
            quest.alarm = _alarm;
            try
            {
                Assert.That(ChannelHolders.Of(_alarm), Is.EqualTo(new Object[] { quest }));

                _alarm.Subscribe(quest.OnAlarm);
                ListenerGroup group = Groups().Single();
                Assert.That(group.Name, Is.EqualTo("Quest.OnAlarm"));
                Assert.That(ListenerGroup.PathOf(group.Owners.Single()), Is.EqualTo("Rescue (created at runtime)"));
            }
            finally
            {
                Object.DestroyImmediate(quest);
            }
        }

        [Test]
        public void Name_HidesCompilerGeneratedNames()
        {
            int captured = 0;
            Action lambda = () => captured++;
            Assert.That(ListenerGroup.Describe(lambda.Method, null),
                Is.EqualTo("ListenerGroupTests.Name_HidesCompilerGeneratedNames (lambda)"));
        }
    }
}
