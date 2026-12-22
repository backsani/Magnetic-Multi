using System.Collections.Generic;
using UnityEngine;

namespace MagneticMultiGame.Data
{
    public class SoldierDatabase : MonoBehaviour
    {
        public static SoldierDatabase Instance { get; private set; }

        public List<Soldier> Soldiers { get; private set; } = new List<Soldier>();
        public PlayerProfile Profile { get; private set; } = new PlayerProfile();

        private static readonly string[] SampleNames =
        {
            "김도윤", "이서준", "박하준", "최지호", "정은우", "강민재"
        };

        private static readonly string[] SampleTraits =
        {
            "성급함", "조준가", "냉철함", "체력왕", "겁쟁이", "베테랑"
        };

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            if (Soldiers.Count == 0)
            {
                GenerateDummySoldiers(6);
            }
        }

        private void GenerateDummySoldiers(int count)
        {
            for (int i = 0; i < count; i++)
            {
                var soldier = new Soldier(System.Guid.NewGuid().ToString(), SampleNames[i % SampleNames.Length])
                {
                    level = Random.Range(1, 10)
                };
                soldier.stats.health = Random.Range(80, 120);
                soldier.stats.recovery = Random.Range(5, 15);
                soldier.stats.speed = Random.Range(5, 15);
                soldier.stats.sight = Random.Range(5, 15);
                soldier.stats.attack = Random.Range(5, 20);
                soldier.stats.accuracy = Random.Range(40, 90);
                soldier.traits.Add(SampleTraits[Random.Range(0, SampleTraits.Length)]);
                soldier.equipment.Add("기본 소총");
                soldier.equipment.Add("기본 방어구");
                Soldiers.Add(soldier);
            }
        }

        public Soldier RecruitMercenary()
        {
            var soldier = new Soldier(System.Guid.NewGuid().ToString(), "용병_" + (Soldiers.Count + 1))
            {
                isMercenary = true,
                level = Random.Range(1, 5)
            };
            soldier.equipment.Add("낡은 단검");
            Soldiers.Add(soldier);
            return soldier;
        }
    }
}
