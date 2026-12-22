using System;

namespace MagneticMultiGame.Data
{
    [Serializable]
    public class PlayerProfile
    {
        public string commanderName = "지휘관";
        public int level = 1;
        public int experience;
        public int experienceToNextLevel = 100;
        public int money = 1000;
        public int materials = 50;
        public int techPoints = 0;
    }
}
