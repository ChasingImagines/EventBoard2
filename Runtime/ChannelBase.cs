using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Yasin.EventBoard2
{
    /// <summary>
    /// Common base of <see cref="SignalChannel"/> and <see cref="Channel{T}"/>.
    /// Channels are main-thread only, like the rest of the Unity API.
    /// </summary>
    public abstract class ChannelBase : ScriptableObject
    {
        [SerializeField, HideInInspector] private string id = string.Empty;
        [SerializeField, TextArea(1, 4)] private string description = string.Empty;

        private protected ChannelBase() { }

        /// <summary>Stable identifier used by saved snapshots. Unaffected by renaming or moving the channel.</summary>
        public string Id => id;

        public string Description => description;

        /// <summary>Type of the carried value, or null for a <see cref="SignalChannel"/>.</summary>
        public abstract Type ValueType { get; }

        public abstract int ListenerCount { get; }

        /// <summary>Whether the value is part of <see cref="Board.ExportJson"/>.</summary>
        public virtual bool IsSaved => false;

        /// <summary>True once a value has been written since startup or the last reset.</summary>
        public virtual bool HasValue => false;

        /// <summary>Returns to the default value. Subscriptions are kept.</summary>
        public virtual void ResetValue(bool notify = false) { }

        internal abstract bool HasListener(int listenerId);
        internal abstract void RemoveListener(int listenerId);
        internal abstract void CopyListenersTo(List<ListenerInfo> target);
        private protected abstract void ClearListeners();

        internal virtual bool CanBeSaved => false;
        internal virtual string DescribeValue() => string.Empty;
        internal virtual string SerializeValue(IValueSerializer serializer) => null;
        internal virtual string SerializeDefaultValue(IValueSerializer serializer) => null;
        internal virtual bool TryRestoreValue(IValueSerializer serializer, string data) => false;
        internal virtual void NotifyCurrentValue() { }

        /// <summary>Raises this channel with the default value of another channel of the same type.</summary>
        internal abstract void RaiseDefaultOf(ChannelBase source);

        /// <summary>Drops listeners, value and statistics so that nothing leaks between play sessions.</summary>
        internal void ResetRuntimeState()
        {
            ClearListeners();
            ResetValue();
#if UNITY_EDITOR
            RaiseCount = 0;
#endif
        }

#if UNITY_EDITOR
        internal int RaiseCount { get; private set; }
        internal float LastRaiseTime { get; private set; }
#endif

        /// <summary>Editor-only statistics; calls are compiled out of player builds.</summary>
        [Conditional("UNITY_EDITOR")]
        private protected void RecordRaise()
        {
#if UNITY_EDITOR
            RaiseCount++;
            LastRaiseTime = Time.realtimeSinceStartup;
#endif
        }

        protected virtual void OnEnable() => Board.Register(this);

        protected virtual void OnDisable() => Board.Unregister(this);
    }
}
