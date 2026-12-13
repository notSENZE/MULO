using System.Collections.Generic;
using DrakiaXYZ.BigBrain.Brains;
using EFT;

namespace Senze.Mulo.Client
{
    public static class MuloBrainIntegration
    {
        public static int Register()
        {
            return BrainManager.AddCustomLayer(typeof(MuloCoreLayer), new List<string> { "Mulo" }, 115,
                new List<WildSpawnType> { (WildSpawnType)MuloIdentity.SpawnType });
        }
    }
}
