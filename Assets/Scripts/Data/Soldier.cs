using System;
using System.Collections.Generic;

namespace MagneticMultiGame.Data
{
    public enum SoldierStatus
    {
        Healthy,
        Injured,
        Captured,
        Dead
    }

    [Serializable]
    public class SoldierStats
    {
        public int health = 100;
        public int recovery = 10;
        public int speed = 10;
        public int sight = 10;
        public int attack = 10;
        public int accuracy = 50;
    }

    [Serializable]
    public class Soldier
    {
        public string id;
        public string soldierName;
        public int level = 1;
        public int experience;
        public int experienceToNextLevel = 100;
        public SoldierStatus status = SoldierStatus.Healthy;
        public bool isMercenary;
        public SoldierStats stats = new SoldierStats();
        public List<string> traits = new List<string>();
        public List<string> equipment = new List<string>();

        public Soldier(string id, string soldierName)
        {
            this.id = id;
            this.soldierName = soldierName;
        }
    }
}
