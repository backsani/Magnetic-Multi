using Unity.Netcode;
using UnityEngine;

namespace MagneticMultiGame.Game.Puzzle
{
    /// <summary>
    /// 밀 수 있는 상자 (자석 상자·일반 상자). 호스트가 물리를 계산한다.
    /// 참가자 PC 에서는 상자가 kinematic 이라 몸으로 밀 수 없으므로, 플레이어가 상자 쪽으로 걸으면
    /// PlayerController 가 호스트에 '밀기' 요청을 보내고 호스트가 상자를 그 방향으로 움직인다.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class PushableBox : NetworkBehaviour
    {
        [Tooltip("밀 때 상자 속도 (유닛/초)")]
        [SerializeField] private float pushSpeed = 3f;
        [Tooltip("밀기 요청 한 번이 유지되는 시간 (초)")]
        [SerializeField] private float pushHold = 0.15f;

        private Rigidbody2D rb;
        private float pushDir;
        private float pushUntil;

        private void Awake() => rb = GetComponent<Rigidbody2D>();

        /// <summary>호스트: dir 방향(-1/+1)으로 잠깐 민다</summary>
        public void ServerPush(float dir)
        {
            pushDir = Mathf.Sign(dir);
            pushUntil = Time.time + pushHold;
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || rb.bodyType != RigidbodyType2D.Dynamic) return;
            if (Time.time < pushUntil)
            {
                Vector2 v = rb.linearVelocity;
                // 자성 등으로 더 빠르게 움직이는 중이면 방해하지 않음
                if (Mathf.Abs(v.x) < pushSpeed || Mathf.Sign(v.x) != pushDir) v.x = pushDir * pushSpeed;
                rb.linearVelocity = v;
            }
        }
    }
}
