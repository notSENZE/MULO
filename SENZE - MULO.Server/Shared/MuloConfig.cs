using System;
using System.Collections.Generic;

namespace Senze.Mulo
{
    public sealed class MuloConfig
    {
        public int NightStartHour { get; set; } = 20;
        public int NightEndHour { get; set; } = 5;
        public Dictionary<string, MuloMapConfig> Maps { get; set; } = new Dictionary<string, MuloMapConfig>();

        public bool IsNight(int hour)
        {
            if (NightStartHour < NightEndHour)
                return hour >= NightStartHour && hour < NightEndHour;

            return hour >= NightStartHour || hour < NightEndHour;
        }

        public void Validate()
        {
            if (NightStartHour < 0 || NightStartHour > 23 || NightEndHour < 0 || NightEndHour > 23 || NightStartHour == NightEndHour)
                throw new ArgumentException("Night hours must be different values between 0 and 23.");

            if (Maps == null)
                throw new ArgumentException("The maps configuration is missing.");
            foreach (var map in Maps)
            {
                if (string.IsNullOrWhiteSpace(map.Key) || map.Value == null || map.Value.Chance < 0 || map.Value.Chance > 100)
                    throw new ArgumentException("Each map needs a valid name and a chance between 0 and 100.");
                if (float.IsNaN(map.Value.SpawnMinDistance) || float.IsInfinity(map.Value.SpawnMinDistance)
                    || float.IsNaN(map.Value.SpawnMaxDistance) || float.IsInfinity(map.Value.SpawnMaxDistance)
                    || map.Value.SpawnMinDistance < 40f || map.Value.SpawnMaxDistance <= map.Value.SpawnMinDistance
                    || map.Value.SpawnMaxDistance > 1000f)
                    throw new ArgumentException("Spawn distances must be between 40 and 1000 metres, with minimum below maximum.");
            }
        }
    }

    public sealed class MuloMapConfig
    {
        public bool Enabled { get; set; } = true;
        public int Chance { get; set; } = 30;
        public float SpawnMinDistance { get; set; } = 180f;
        public float SpawnMaxDistance { get; set; } = 220f;
    }

    public static class MuloEncounterSettings
    {
        public const int SpawnDelayMinSeconds = 75;
        public const int SpawnDelayMaxSeconds = 90;
        public const int ProtectionMinSeconds = 120;
        public const int ProtectionMaxSeconds = 180;
        public const int FirstAttackMinSeconds = 30;
        public const int FirstAttackMaxSeconds = 120;
        public const int StationaryMinSeconds = 10;
        public const int StationaryMaxSeconds = 10;
        public const int ReattackMinSeconds = 20;
        public const int ReattackMaxSeconds = 45;
    }
}

