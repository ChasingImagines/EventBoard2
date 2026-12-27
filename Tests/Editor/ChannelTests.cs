using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace Yasin.EventBoard2.Tests
{
    internal sealed class ChannelTests
    {
        private readonly List<Object> _created = new List<Object>();
        private IntChannel _channel;

        [SetUp]
        public void SetUp() => _channel = Create<IntChannel>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object created in _created)
                Object.DestroyImmediate(created);
            _created.Clear();
        }

        private T Create<T>() where T : ScriptableObject
        {
            var instance = ScriptableObject.CreateInstance<T>();
            _created.Add(instance);
            return instance;
        }

        [Test]
        public void Raise_StoresValueAndNotifiesInOrder()
        {
            var log = new List<string>();
            _channel.Subscribe(value => log.Add($"a{value}"));
            _channel.Subscribe(() => log.Add("b"));

            _channel.Raise(5);

            Assert.That(_channel.Value, Is.EqualTo(5));
            Assert.That(log, Is.EqualTo(new[] { "a5", "b" }));
        }

        [Test]
        public void Set_NotifiesOnlyOnChange_SetSilentlyNever()
        {
            int calls = 0;
            _channel.Subscribe(() => calls++);

            Assert.That(_channel.Set(0), Is.False, "0 is already the default");
            Assert.That(_channel.Set(1), Is.True);
            Assert.That(_channel.Set(1), Is.False);
            _channel.SetSilently(2);

            Assert.That(calls, Is.EqualTo(1));
            Assert.That(_channel.Value, Is.EqualTo(2));
        }

        [Test]
        public void Replay_DeliversCurrentValueImmediately()
        {
            _channel.Raise(7);
            int received = -1;
            _channel.Subscribe(value => received = value, replay: true);
            Assert.That(received, Is.EqualTo(7));
        }

        [Test]
        public void ResetValue_KeepsSubscriptions()
        {
            int received = -1;
            _channel.Subscribe(value => received = value);
            _channel.Raise(7);

            _channel.ResetValue(notify: true);

            Assert.That(received, Is.Zero);
            Assert.That(_channel.HasValue, Is.False);
        }

        [Test]
        public void NestedRaise_EveryListenerSeesValuesInOrder()
        {
            var second = new List<int>();
            _channel.Subscribe(value => { if (value == 1) _channel.Raise(2); });
            _channel.Subscribe(value => second.Add(value));

            _channel.Raise(1);

            Assert.That(second, Is.EqualTo(new[] { 1, 2 }));
        }

        [Test]
        public void EndlessRaise_IsStoppedAndChannelStaysUsable()
        {
            Subscription loop = _channel.Subscribe(value => _channel.Raise(value + 1));
            LogAssert.Expect(LogType.Error, new Regex("endless loop"));
            _channel.Raise(0);
            loop.Dispose();

            int received = 0;
            _channel.Subscribe(value => received = value);
            _channel.Raise(-5);
            Assert.That(received, Is.EqualTo(-5));
        }

        [Test]
        public void ThrowingListener_DoesNotStopOthers()
        {
            int calls = 0;
            _channel.Subscribe(() => calls++);
            _channel.Subscribe((Action)(() => throw new InvalidOperationException("expected")));
            _channel.Subscribe(() => calls++);

            LogAssert.Expect(LogType.Exception, new Regex("expected"));
            _channel.Raise(1);

            Assert.That(calls, Is.EqualTo(2));
        }

        [Test]
        public void UnsubscribingDuringRaise_TakesEffectImmediately()
        {
            int calls = 0;
            Subscription later = default;
            _channel.Subscribe(() => later.Dispose());
            later = _channel.Subscribe(() => calls++);

            _channel.Raise(1);

            Assert.That(calls, Is.Zero);
            Assert.That(_channel.ListenerCount, Is.EqualTo(1));
        }

        [Test]
        public void SubscribingDuringRaise_StartsWithNextRaise()
        {
            int calls = 0;
            Subscription first = default;
            first = _channel.Subscribe(() =>
            {
                first.Dispose();
                for (int i = 0; i < 20; i++) // Enough to grow the array mid-dispatch
                    _channel.Subscribe(() => calls++);
            });

            _channel.Raise(1);
            Assert.That(calls, Is.Zero);
            _channel.Raise(2);
            Assert.That(calls, Is.EqualTo(20));
        }

        [Test]
        public void Subscription_EndsOnlyItself()
        {
            int calls = 0;
            Action callback = () => calls++;

            Subscription old = _channel.Subscribe(callback);
            old.Dispose();
            Subscription current = _channel.Subscribe(callback);
            old.Dispose();

            Assert.That(current.IsActive, Is.True);
            Assert.That(old.IsActive, Is.False);
            Assert.DoesNotThrow(() => default(Subscription).Dispose());
        }

        [Test]
        public void RandomRemovalOrder_KeepsRemainingListeners()
        {
            const int count = 200;
            var random = new System.Random(1);
            var received = new HashSet<int>();
            var subscriptions = new Dictionary<int, Subscription>();
            for (int i = 0; i < count; i++)
            {
                int index = i;
                subscriptions[i] = _channel.Subscribe(() => received.Add(index));
            }

            for (int i = 0; i < count; i++)
            {
                if (random.Next(3) > 0)
                {
                    subscriptions[i].Dispose();
                    subscriptions.Remove(i);
                }
            }

            _channel.Raise(1);
            Assert.That(received, Is.EquivalentTo(subscriptions.Keys));
            Assert.That(_channel.ListenerCount, Is.EqualTo(subscriptions.Count));
        }

        [Test]
        public void DestroyedOwner_EndsSubscription()
        {
            var owner = new GameObject("owner");
            int calls = 0;
            _channel.Subscribe(() => calls++, owner);
            _channel.Raise(1);
            Object.DestroyImmediate(owner);
            _channel.Raise(2);

            Assert.That(calls, Is.EqualTo(1));
            Assert.That(_channel.ListenerCount, Is.Zero);
        }

        [Test]
        public void Bag_EndsAllSubscriptions()
        {
            var signal = Create<SignalChannel>();
            var bag = new SubscriptionBag();
            int calls = 0;
            _channel.Subscribe(() => calls++).AddTo(bag);
            signal.Subscribe(() => calls++).AddTo(bag);

            bag.Dispose();
            _channel.Raise(1);
            signal.Raise();

            Assert.That(calls, Is.Zero);
        }

        [Test]
        public void HotPath_DoesNotAllocate()
        {
            Action<int> callback = OnValue;
            _channel.Subscribe(callback).Dispose();
            _channel.Subscribe(callback);
            _channel.Raise(0);

            Assert.That(() =>
            {
                _channel.Raise(1);
                _channel.Set(2);
                _sum += _channel.Value;
                _channel.Subscribe(callback).Dispose();
            }, Is.Not.AllocatingGCMemory());
        }

        private static int _sum;

        private static void OnValue(int value) => _sum += value;

        [Test]
        public void ResetRuntimeState_ClearsEverything()
        {
            _channel.Subscribe(OnValue);
            _channel.Raise(3);
            Board.ResetRuntimeState();

            Assert.That(_channel.ListenerCount, Is.Zero);
            Assert.That(_channel.Value, Is.Zero);
        }
    }
}
