using UnityEngine;

namespace Yasin.EventBoard2
{
    public sealed class ColorChannel : Channel<Color>
    {
        public ColorChannel() : base(Color.white) { }
    }
}
