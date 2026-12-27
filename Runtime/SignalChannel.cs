using System;
using System.Collections.Generic;

namespace Yasin.EventBoard2
{
    /// <summary>An event without a value.</summary>
    public sealed class SignalChannel : ChannelBase
    {
        private readonly struct Nothing { }

        [NonSerialized] private readonly Dispatcher<Nothing> _dispatcher = new Dispatcher<Nothing>();

        public override Type ValueType => null;
        public override int ListenerCount => _dispatcher.ListenerCount;

        public void Raise()
        {
            RecordRaise();
            _dispatcher.Dispatch(default, this);
        }

        /// <param name="callback">Called on every raise.</param>
        /// <param name="owner">
        /// The subscription ends when this object is destroyed. Defaults to the object the callback
        /// belongs to; pass it explicitly for lambdas that capture local variables.
        /// </param>
        public Subscription Subscribe(Action callback, UnityEngine.Object owner = null)
        {
            if (callback == null)
                throw new ArgumentNullException(nameof(callback));

            return new Subscription(this, _dispatcher.Add(null, callback, owner));
        }

        public void Unsubscribe(Action callback) => _dispatcher.Remove(callback);

        internal override bool HasListener(int listenerId) => _dispatcher.Contains(listenerId);
        internal override void RemoveListener(int listenerId) => _dispatcher.Remove(listenerId);
        internal override void CopyListenersTo(List<ListenerInfo> target) => _dispatcher.CopyListenersTo(target);
        internal override void RaiseDefaultOf(ChannelBase source) => Raise();
        private protected override void ClearListeners() => _dispatcher.Clear();
    }
}
