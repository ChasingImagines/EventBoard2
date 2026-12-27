using System;
using System.Collections.Generic;
using UnityEngine;

namespace Yasin.EventBoard2
{
    /// <summary>
    /// An event that remembers its last value.
    /// </summary>
    /// <remarks>
    /// To support a new type, derive an empty class in a file of the same name:
    /// <code>public sealed class QuestChannel : Channel&lt;Quest&gt; { }</code>
    /// Fields may be declared as <c>Channel&lt;Quest&gt;</c> or as the concrete class.
    /// </remarks>
    public abstract class Channel<T> : ChannelBase
    {
        private static readonly bool s_canBeSaved = !typeof(UnityEngine.Object).IsAssignableFrom(typeof(T));

        [SerializeField, Tooltip("Value until something is raised.")]
        private T defaultValue;

        [SerializeField, Tooltip("Include the value in Board.ExportJson().")]
        private bool saved;

        [NonSerialized] private readonly Dispatcher<T> _dispatcher = new Dispatcher<T>();
        [NonSerialized] private T _value;
        [NonSerialized] private bool _hasValue;

        protected Channel() { }

        protected Channel(T defaultValue) => this.defaultValue = defaultValue;

        /// <summary>The last written value, or the default value if nothing has been written yet.</summary>
        public T Value => _hasValue ? _value : defaultValue;

        public T DefaultValue => defaultValue;

        public sealed override Type ValueType => typeof(T);
        public sealed override bool HasValue => _hasValue;
        public sealed override bool IsSaved => saved && s_canBeSaved;
        public sealed override int ListenerCount => _dispatcher.ListenerCount;

        /// <summary>
        /// Stores the value and notifies every listener, even if the value is unchanged.
        /// </summary>
        /// <remarks>
        /// When called from one of this channel's own listeners, <see cref="Value"/> updates immediately
        /// and the notification follows once all listeners have received the current one.
        /// </remarks>
        public void Raise(T value)
        {
            _value = value;
            _hasValue = true;
            RecordRaise();
            _dispatcher.Dispatch(value, this);
        }

        /// <summary>Raises only if the value differs from the current one. Returns whether it did.</summary>
        public bool Set(T value)
        {
            if (EqualityComparer<T>.Default.Equals(Value, value))
                return false;

            Raise(value);
            return true;
        }

        /// <summary>Stores the value without notifying anyone.</summary>
        public void SetSilently(T value)
        {
            _value = value;
            _hasValue = true;
        }

        public sealed override void ResetValue(bool notify = false)
        {
            _value = default;
            _hasValue = false;
            if (notify)
                NotifyCurrentValue();
        }

        /// <param name="callback">Called with the new value.</param>
        /// <param name="owner">
        /// The subscription ends when this object is destroyed. Defaults to the object the callback
        /// belongs to; pass it explicitly for lambdas that capture local variables.
        /// </param>
        /// <param name="replay">Also call back right away with the current value.</param>
        public Subscription Subscribe(Action<T> callback, UnityEngine.Object owner = null, bool replay = false)
        {
            if (callback == null)
                throw new ArgumentNullException(nameof(callback));

            var subscription = new Subscription(this, _dispatcher.Add(callback, null, owner));
            if (replay)
                callback(Value);
            return subscription;
        }

        /// <summary>Subscribes a callback that does not need the value.</summary>
        /// <inheritdoc cref="Subscribe(Action{T}, UnityEngine.Object, bool)"/>
        public Subscription Subscribe(Action callback, UnityEngine.Object owner = null, bool replay = false)
        {
            if (callback == null)
                throw new ArgumentNullException(nameof(callback));

            var subscription = new Subscription(this, _dispatcher.Add(null, callback, owner));
            if (replay)
                callback();
            return subscription;
        }

        public void Unsubscribe(Action<T> callback) => _dispatcher.Remove(callback);

        public void Unsubscribe(Action callback) => _dispatcher.Remove(callback);

        internal sealed override bool CanBeSaved => s_canBeSaved;
        internal sealed override bool HasListener(int listenerId) => _dispatcher.Contains(listenerId);
        internal sealed override void RemoveListener(int listenerId) => _dispatcher.Remove(listenerId);
        internal sealed override void CopyListenersTo(List<ListenerInfo> target) => _dispatcher.CopyListenersTo(target);
        private protected sealed override void ClearListeners() => _dispatcher.Clear();

        internal sealed override void NotifyCurrentValue()
        {
            RecordRaise();
            _dispatcher.Dispatch(Value, this);
        }

        internal sealed override void RaiseDefaultOf(ChannelBase source) => Raise(((Channel<T>)source).defaultValue);

        internal sealed override string DescribeValue()
        {
            T value = Value;
            return value == null ? "null" : value.ToString();
        }

        internal sealed override string SerializeValue(IValueSerializer serializer) => serializer.Serialize(Value);

        internal sealed override string SerializeDefaultValue(IValueSerializer serializer) => serializer.Serialize(defaultValue);

        internal sealed override bool TryRestoreValue(IValueSerializer serializer, string data)
        {
            if (!serializer.TryDeserialize(data, out T value))
                return false;

            SetSilently(value);
            return true;
        }
    }
}
