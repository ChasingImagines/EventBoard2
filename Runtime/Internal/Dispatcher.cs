using System;
using System.Collections.Generic;
using UnityEngine;

namespace Yasin.EventBoard2
{
    /// <summary>Describes a listener to editor tools.</summary>
    internal readonly struct ListenerInfo
    {
        public readonly Delegate Callback;
        public readonly UnityEngine.Object Owner;

        public ListenerInfo(Delegate callback, UnityEngine.Object owner)
        {
            Callback = callback;
            Owner = owner;
        }
    }

    /// <summary>
    /// Ordered listener list that tolerates subscribing, unsubscribing and raising from inside a callback.
    /// </summary>
    /// <remarks>
    /// Listeners are stored in ascending id order. Removal leaves a tombstone, so it never shifts
    /// the array under a running dispatch; tombstones are compacted once they outnumber live listeners.
    /// </remarks>
    internal sealed class Dispatcher<T>
    {
        /// <summary>Raises queued by listeners that one outer raise may process before it is treated as a loop.</summary>
        internal const int MaxQueuedRaises = 256;

        private struct Listener
        {
            public int Id;
            public Action<T> Typed;
            public Action Plain;
            public UnityEngine.Object Owner;
            public bool HasOwner;

            public bool IsRemoved => Typed == null && Plain == null;
        }

        private Listener[] _listeners = Array.Empty<Listener>();
        private int _count;
        private int _removed;
        private int _lastId;
        private bool _dispatching;
        private Queue<T> _queue;

        public int ListenerCount => _count - _removed;

        public int Add(Action<T> typed, Action plain, UnityEngine.Object owner)
        {
            // Resolved once here so that dispatch only needs a flag and a liveness check.
            if (owner is null)
                owner = (typed != null ? typed.Target : plain.Target) as UnityEngine.Object;

            if (_count == _listeners.Length)
                Array.Resize(ref _listeners, Math.Max(4, _count * 2));

            _listeners[_count++] = new Listener
            {
                Id = ++_lastId,
                Typed = typed,
                Plain = plain,
                Owner = owner,
                HasOwner = !(owner is null)
            };
            return _lastId;
        }

        public bool Contains(int id) => IndexOf(id) >= 0;

        public bool Remove(int id)
        {
            int index = IndexOf(id);
            if (index < 0)
                return false;

            RemoveAt(index);
            return true;
        }

        /// <summary>Removes the most recent subscription of the given callback.</summary>
        public bool Remove(Delegate callback)
        {
            for (int i = _count - 1; i >= 0; i--)
            {
                ref Listener listener = ref _listeners[i];
                Delegate candidate = (Delegate)listener.Typed ?? listener.Plain;
                if (candidate != null && candidate.Equals(callback))
                {
                    RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        public void Clear()
        {
            _queue?.Clear();

            for (int i = 0; i < _count; i++)
            {
                if (!_listeners[i].IsRemoved)
                    MarkRemoved(i);
            }

            if (!_dispatching)
                Compact();
        }

        public void Dispatch(T value, UnityEngine.Object context)
        {
            if (_dispatching)
            {
                // Finishing the current value first gives every listener the same order,
                // so none of them ends up holding an outdated value.
                (_queue ??= new Queue<T>()).Enqueue(value);
                return;
            }

            if (_count == 0)
                return;

            _dispatching = true;
            try
            {
                InvokeAll(value, context);

                for (int processed = 0; _queue != null && _queue.Count > 0; processed++)
                {
                    if (processed == MaxQueuedRaises)
                    {
                        Debug.LogError(
                            $"[EventBoard] '{context.name}' was raised {MaxQueuedRaises} times by its own listeners. " +
                            "This looks like an endless loop, so the remaining raises were dropped.", context);
                        break;
                    }

                    InvokeAll(_queue.Dequeue(), context);
                }
            }
            finally
            {
                _dispatching = false;
                _queue?.Clear();
                if (_removed > 0)
                    Compact();
            }
        }

        public void CopyListenersTo(List<ListenerInfo> target)
        {
            target.Clear();
            for (int i = 0; i < _count; i++)
            {
                Listener listener = _listeners[i];
                if (!listener.IsRemoved)
                    target.Add(new ListenerInfo((Delegate)listener.Typed ?? listener.Plain, listener.Owner));
            }
        }

        private void InvokeAll(T value, UnityEngine.Object context)
        {
            // Listeners added by a callback start with the next raise.
            int end = _count;
            int i = 0;

            // The try block wraps the loop rather than each call; after an exception the loop resumes.
            while (i < end)
            {
                try
                {
                    for (; i < end; i++)
                    {
                        ref Listener listener = ref _listeners[i];
                        if (listener.IsRemoved)
                            continue;

                        if (listener.HasOwner && listener.Owner == null)
                            MarkRemoved(i);
                        else if (listener.Typed != null)
                            listener.Typed(value);
                        else
                            listener.Plain();
                    }
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception, context);
                    i++;
                }
            }
        }

        private int IndexOf(int id)
        {
            int low = 0;
            int high = _count - 1;
            while (low <= high)
            {
                int middle = (low + high) >> 1;
                int candidate = _listeners[middle].Id;
                if (candidate == id)
                    return _listeners[middle].IsRemoved ? -1 : middle;

                if (candidate < id)
                    low = middle + 1;
                else
                    high = middle - 1;
            }
            return -1;
        }

        private void RemoveAt(int index)
        {
            MarkRemoved(index);
            if (!_dispatching && _removed * 2 > _count)
                Compact();
        }

        private void MarkRemoved(int index)
        {
            _listeners[index] = new Listener { Id = _listeners[index].Id };
            _removed++;
        }

        private void Compact()
        {
            int write = 0;
            for (int read = 0; read < _count; read++)
            {
                if (_listeners[read].IsRemoved)
                    continue;

                if (write != read)
                    _listeners[write] = _listeners[read];
                write++;
            }

            Array.Clear(_listeners, write, _count - write);
            _count = write;
            _removed = 0;
        }
    }
}
