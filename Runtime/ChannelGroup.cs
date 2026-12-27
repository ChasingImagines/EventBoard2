using System.Collections.Generic;
using UnityEngine;

namespace Yasin.EventBoard2
{
    /// <summary>Asset that contains related channels as sub-assets.</summary>
    [CreateAssetMenu(fileName = "NewChannels", menuName = "EventBoard 2/Channel Group")]
    public sealed class ChannelGroup : ScriptableObject
    {
        [SerializeField] internal List<ChannelBase> channels = new List<ChannelBase>();

        // GUID of the asset file this group was last saved in. A mismatch reveals a duplicated file.
        [SerializeField] internal string assetGuid = string.Empty;

        public IReadOnlyList<ChannelBase> Channels => channels;

        public void ResetValues(bool notify = false)
        {
            foreach (ChannelBase channel in channels)
            {
                if (channel != null)
                    channel.ResetValue(notify);
            }
        }
    }
}
