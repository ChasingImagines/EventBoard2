using System;
using System.Collections.Generic;

namespace Yasin.EventBoard2
{
    /// <summary>
    /// Handle to exactly one subscription. Disposing it twice, or after the channel was reset, does nothing.
    /// </summary>
    public readonly struct Subscription : IDisposable
    {
        private readonly ChannelBase _channel;
        private readonly int _listenerId;

        internal Subscription(ChannelBase channel, int listenerId)
        {
            _channel = channel;
            _listenerId = listenerId;
        }

        public bool IsActive => !(_channel is null) && _channel.HasListener(_listenerId);

        public void Dispose()
        {
            if (!(_channel is null))
                _channel.RemoveListener(_listenerId);
        }

        public void AddTo(SubscriptionBag bag) => bag.Add(this);
    }

    /// <summary>Collects subscriptions so that they can be ended together. Reusable after disposal.</summary>
    public sealed class SubscriptionBag : IDisposable
    {
        private readonly List<Subscription> _subscriptions = new List<Subscription>();

        public void Add(Subscription subscription) => _subscriptions.Add(subscription);

        public void Dispose()
        {
            foreach (Subscription subscription in _subscriptions)
                subscription.Dispose();
            _subscriptions.Clear();
        }
    }
}
