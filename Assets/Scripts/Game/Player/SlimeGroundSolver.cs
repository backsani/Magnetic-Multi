using UnityEngine;
using UnityEngine.Tilemaps;

namespace MagneticMultiGame.Game.Player
{
    /// <summary>표시 전용. 발바닥 18열의 높이와 벽에 눌린 쪽을 구한다. 물리 마스크는 건드리지 않는다.</summary>
    internal sealed class SlimeGroundSolver
    {
        private const float Pixels = PlayerMotor.Pixels;
        private const int Width = 18;
        private static readonly int Terrain = Shader.PropertyToID("_Terrain");
        private static readonly int Sole = Shader.PropertyToID("_TerrainSole");
        private readonly Vector4[] heights = new Vector4[5];
        private readonly float[] ground = new float[Width];
        private Vector4 state, sent;
        private bool dirty;
        private Collider2D lastFloor;
        private float left, right;
        private Vector2 sampled;
        private int probeAge, wallAge;
        private Vector2 wallCenter;

        internal void Reset()
        {
            sampled = Vector2.positiveInfinity;
            state = Vector4.zero;
            sent = Vector4.positiveInfinity;
            dirty = false;
            lastFloor = null;
            left = right = 0;
            probeAge = wallAge = 0;
            wallCenter = Vector2.positiveInfinity;
        }

        internal void Step(PlayerController player, Vector2 center, Vector2 movement, float dt)
        {
            // 32도트 몸보다 좁은 고정 충돌체가 벽에 닿을 때 노출되는 쪽만 깎는다.
            float input = player.Motor.MoveInput;
            // 서로 반대로 당기면 무리의 합성 속도는 0이어도 벽에 닿는 면이 바뀐다.
            bool pulling = player.Group != null && player.Direction.x != 0 && input == 0;
            bool pushing = pulling || (Mathf.Abs(movement.x) < .6f && input != 0);
            bool client = !player.IsServer;
            bool nearWall = state.y > 0 || state.z > 0;
            if ((pushing || nearWall || client && Mathf.Abs(movement.x) < .6f) &&
                ((center - wallCenter).sqrMagnitude > .04f / (Pixels * Pixels) || ++wallAge >= 9))
            {
                wallCenter = center;
                wallAge = 0;
                state.y = Wall(center, Vector2.left);
                state.z = Wall(center, Vector2.right);
            }
            bool blocked = state.y > 0 && input < 0 || state.z > 0 && input > 0;
            state.w = Mathf.MoveTowards(state.w, blocked ? 2 : 0, dt * 24);
            if (player.Rise.Value != 0 || (player.IsServer && !player.IsGrounded))
            {
                state.x = 0;
                lastFloor = null;
                sampled = Vector2.positiveInfinity;
                return;
            }
            // 큰 평지에서 걷는 동안에는 같은 정적 상자를 반복해서 샘플링하지 않는다.
            var surface = player.Motor.GroundSurface;
            if (client || ReferenceEquals(surface, lastFloor))
            {
                probeAge++;
                if (center.x > left && center.x < right && Mathf.Abs(center.y - sampled.y) < .01f &&
                    probeAge < 90) return;
                if ((center - sampled).sqrMagnitude < .25f / (Pixels * Pixels) && probeAge < 12) return;
            }
            // 여러 명이 같은 틱에 접지하더라도 평지 재검사 시점은 분산한다.
            probeAge = 0;
            sampled = center;
            lastFloor = surface;
            left = right = 0;
            SampleSole(center, surface);
            if (left < right) probeAge = (int)(player.NetworkObjectId % 8) * 4;
        }

        private static float Wall(Vector2 center, Vector2 direction)
        {
            var hit = Physics2D.Raycast(center, direction, 16.5f / Pixels, GameLayers.GroundMask);
            if (!hit.collider || Vector2.Dot(hit.normal, direction) > -.95f) return 0;
            return Mathf.Clamp(16 - SlimeShape.Round(hit.distance * Pixels), 0, 4);
        }

        private static RaycastHit2D At(Vector2 center, float column)
        {
            center.x += column / Pixels;
            return Physics2D.Raycast(center, Vector2.down, 25f / Pixels, GameLayers.GroundMask);
        }

        private static bool Supports(RaycastHit2D hit) =>
            hit.collider && hit.normal.y > .65f && hit.distance * Pixels > 8;

        private void SampleSole(Vector2 center, Collider2D surface)
        {
            var a = At(center, -8.5f);
            var b = At(center, 8.5f);
            state.x = 0;
            if (!Supports(a) && !Supports(b)) return;
            if (Supports(a) && Supports(b) && Mathf.Abs(a.distance - b.distance) * Pixels < .5f &&
                a.normal.y > .9999f && b.normal.y > .9999f)
            {
                if (!surface) surface = a.collider;
                if (surface != a.collider || surface != b.collider) return;
                if (surface is BoxCollider2D && !surface.attachedRigidbody)
                {
                    var bounds = surface.bounds;
                    left = bounds.min.x + 9 / Pixels;
                    right = bounds.max.x - 9 / Pixels;
                }
                else if (surface is CompositeCollider2D && surface.TryGetComponent<Tilemap>(out var map))
                {
                    // 양 발이 같은 평지 위에 있으면 이어진 셀까지만 재사용한다. 구멍과 단차 앞에서는 다시 검사한다.
                    var firstCell = map.WorldToCell(a.point + Vector2.down * .01f);
                    var lastCell = map.WorldToCell(b.point + Vector2.down * .01f);
                    if (lastCell.y != firstCell.y || lastCell.x - firstCell.x > 1) return;
                    if (map.cellLayout == GridLayout.CellLayout.Rectangle && map.cellSize == Vector3.one &&
                        map.GetColliderType(firstCell) == Tile.ColliderType.Grid &&
                        map.GetColliderType(lastCell) == Tile.ColliderType.Grid)
                    {
                        for (int i = 0; i < 3 && FlatCell(map, firstCell + Vector3Int.left); i++) firstCell.x--;
                        for (int i = 0; i < 3 && FlatCell(map, lastCell + Vector3Int.right); i++) lastCell.x++;
                    }
                    left = map.CellToWorld(firstCell).x + 9 / Pixels;
                    right = map.CellToWorld(lastCell + Vector3Int.right).x - 9 / Pixels;
                }
                return;
            }

            // 평평한 지지 구간까지만 샘플링하고 양끝의 둥근 모서리는 셰이더가 이어 그린다.
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < Width; i++)
            {
                var hit = i == 0 ? a : i == Width - 1 ? b : At(center, i - 8.5f);
                ground[i] = Supports(hit) ? hit.distance * Pixels : float.PositiveInfinity;
                nearest = Mathf.Min(nearest, ground[i]);
            }
            if (nearest > 20) return;
            int first = 0, last = Width - 1;
            while (ground[first] > nearest + 8) first++;
            while (ground[last] > nearest + 8) last--;
            bool changed = false;
            for (int i = 0; i < Width; i++)
            {
                int outside = Mathf.Max(first - i, i - last);
                int y = outside > 0 ? Mathf.Min(3, 1 + (outside - 1) / 5) :
                    ground[i] > nearest + 8 ? 0 : SlimeShape.Round(ground[i] - 16.5f);
                y = Mathf.Clamp(y, -6, 8);
                changed |= heights[i >> 2][i & 3] != y;
                heights[i >> 2][i & 3] = y;
                if (y != 0) state.x = 1;
            }
            dirty |= changed;
        }

        private static bool FlatCell(Tilemap map, Vector3Int cell) =>
            map.GetColliderType(cell) == Tile.ColliderType.Grid && !map.HasTile(cell + Vector3Int.up);

        internal bool Apply(MaterialPropertyBlock block)
        {
            if (!dirty && sent.Equals(state)) return false;
            if (dirty) block.SetVectorArray(Sole, heights);
            if (!sent.Equals(state)) block.SetVector(Terrain, state);
            dirty = false;
            sent = state;
            return true;
        }
    }
}
