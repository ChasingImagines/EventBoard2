using System;
using System.Collections.Generic;
using UnityEngine;

namespace Yasin.EventBoard2
{
    /// <summary>Operations across all loaded channels: resetting, saving and loading.</summary>
    public static class Board
    {
        private const int SnapshotVersion = 1;

        [Serializable]
        private sealed class Snapshot
        {
            public int version;
            public List<Entry> entries = new List<Entry>();
        }

        [Serializable]
        private struct Entry
        {
            public string id;
            public string name; // For people reading the file; never used to match channels.
            public string value;
        }

        // Also keeps channels, and therefore their values, alive when no loaded scene references them.
        private static readonly HashSet<ChannelBase> s_channels = new HashSet<ChannelBase>();

        // Imported values whose channel is not loaded yet.
        private static readonly Dictionary<string, Entry> s_unclaimed = new Dictionary<string, Entry>(StringComparer.Ordinal);

        private static IValueSerializer s_serializer = JsonUtilityValueSerializer.Instance;

        /// <summary>All channels that are currently loaded.</summary>
        public static IReadOnlyCollection<ChannelBase> Channels => s_channels;

        /// <summary>Converts saved values to text. Set to null to return to <see cref="JsonUtilityValueSerializer"/>.</summary>
        public static IValueSerializer Serializer
        {
            get => s_serializer;
            set => s_serializer = value ?? JsonUtilityValueSerializer.Instance;
        }

        /// <summary>Returns channels to their default value and keeps subscriptions.</summary>
        /// <param name="keepSaved">Leave channels marked as saved untouched, e.g. between levels.</param>
        /// <param name="notify">Notify listeners after all channels have been reset.</param>
        public static void ResetValues(bool keepSaved = false, bool notify = false)
        {
            List<ChannelBase> affected = CopyChannels();
            if (keepSaved)
                affected.RemoveAll(channel => channel.IsSaved);
            else
                s_unclaimed.Clear();

            foreach (ChannelBase channel in affected)
                channel.ResetValue();

            if (notify)
                NotifyAll(affected);
        }

        /// <summary>
        /// Writes all saved channels that hold a value to JSON. Channels still at their default are left out,
        /// so that a changed default reaches existing save files.
        /// </summary>
        public static string ExportJson()
        {
            var snapshot = new Snapshot { version = SnapshotVersion };
            var exported = new HashSet<string>(StringComparer.Ordinal);

            foreach (ChannelBase channel in s_channels)
            {
                if (channel == null || !channel.IsSaved || !channel.HasValue)
                    continue;

                if (string.IsNullOrEmpty(channel.Id) || !exported.Add(channel.Id))
                {
                    Debug.LogError(
                        $"[EventBoard] '{channel.name}' was not saved because its id is missing or used by another loaded channel. " +
                        "In Addressables projects, check that the channel group is not duplicated across bundles.", channel);
                    continue;
                }

                snapshot.entries.Add(new Entry
                {
                    id = channel.Id,
                    name = channel.name,
                    value = channel.SerializeValue(s_serializer)
                });
            }

            foreach (Entry entry in s_unclaimed.Values)
            {
                if (exported.Add(entry.id))
                    snapshot.entries.Add(entry);
            }

            snapshot.entries.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
            return JsonUtility.ToJson(snapshot, true);
        }

        /// <summary>
        /// Restores a snapshot created by <see cref="ExportJson"/>. Saved channels it does not mention return to
        /// their default. Values of channels that are not loaded yet are applied as soon as they load.
        /// </summary>
        /// <param name="json">The snapshot.</param>
        /// <param name="notify">Notify listeners, after every channel has been restored.</param>
        /// <returns>False, with nothing changed, if the text is not a valid snapshot.</returns>
        public static bool ImportJson(string json, bool notify = true)
        {
            if (!TryParse(json, out Snapshot snapshot))
                return false;

            s_unclaimed.Clear();
            foreach (Entry entry in snapshot.entries)
            {
                if (!string.IsNullOrEmpty(entry.id))
                    s_unclaimed[entry.id] = entry;
            }

            List<ChannelBase> restored = CopyChannels();
            restored.RemoveAll(channel => !channel.IsSaved);

            foreach (ChannelBase channel in restored)
            {
                channel.ResetValue();
                ClaimImportedValue(channel);
            }

            if (notify)
                NotifyAll(restored);
            return true;
        }

        internal static void Register(ChannelBase channel)
        {
            if (s_channels.Add(channel) && channel.IsSaved)
                ClaimImportedValue(channel);
        }

        internal static void Unregister(ChannelBase channel) => s_channels.Remove(channel);

        /// <summary>Needed when domain reload is disabled, because channel instances then survive between sessions.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetRuntimeState()
        {
            s_unclaimed.Clear();
            s_serializer = JsonUtilityValueSerializer.Instance;
            foreach (ChannelBase channel in CopyChannels())
                channel.ResetRuntimeState();
        }

        private static void ClaimImportedValue(ChannelBase channel)
        {
            if (string.IsNullOrEmpty(channel.Id) || !s_unclaimed.Remove(channel.Id, out Entry entry))
                return;

            if (!channel.TryRestoreValue(s_serializer, entry.value))
                Debug.LogWarning($"[EventBoard] The saved value of '{channel.name}' could not be read. Using its default.", channel);
        }

        private static bool TryParse(string json, out Snapshot snapshot)
        {
            snapshot = null;
            if (string.IsNullOrWhiteSpace(json))
                return false;

            try
            {
                snapshot = JsonUtility.FromJson<Snapshot>(json);
            }
            catch (ArgumentException exception)
            {
                Debug.LogWarning($"[EventBoard] Snapshot is not valid JSON: {exception.Message}");
                return false;
            }

            if (snapshot != null && snapshot.version == SnapshotVersion && snapshot.entries != null)
                return true;

            Debug.LogWarning("[EventBoard] Snapshot has an unknown format or version.");
            return false;
        }

        // Callbacks may load or unload channels, so the set itself must not be enumerated while notifying.
        private static List<ChannelBase> CopyChannels()
        {
            var copy = new List<ChannelBase>(s_channels);
            copy.RemoveAll(channel => channel == null);
            return copy;
        }

        private static void NotifyAll(List<ChannelBase> channels)
        {
            foreach (ChannelBase channel in channels)
            {
                if (channel != null)
                    channel.NotifyCurrentValue();
            }
        }
    }
}
