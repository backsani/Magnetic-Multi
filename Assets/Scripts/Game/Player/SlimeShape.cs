using System.Collections.Generic;
using UnityEngine;
using ShapeKey = System.ValueTuple<int, ulong, ulong, ulong, ulong>;
using OffsetKey = System.ValueTuple<long, long, int>;

namespace MagneticMultiGame.Game.Player
{
    /// <summary>원본 model.js와 같은 61×61 격자. 행마다 차지하는 구간을 접합과 렌더링에 공유한다.</summary>
    internal sealed class SlimeShape
    {
        internal const int Radius = 30;
        private const int Side = 2 * Radius + 1;
        internal readonly int[] Lo = new int[Side], Hi = new int[Side];
        internal int Left, Right, Top, Bottom, Shift, Version;
        private readonly uint[] poses = new uint[8];
        private readonly Surface[] faces = new Surface[8];
        private readonly float[] sampleX = new float[Side];
        private int count, previous = -1, height;
        private bool dirty;

        // 모든 캐릭터의 높이와 양자화된 접촉면 조합을 공유한다. 원본 격자와 반올림은 그대로 유지한다.
        // 슬롯을 덮어써도 이미 사용 중인 마스크와 접합 위치가 바뀌지 않게 행은 복사하고 ID는 재사용하지 않는다.
        private const int ShapeCapacity = 512;
        private const int OffsetCapacity = 1024;
        private static readonly Dictionary<ShapeKey, int> shapes = new Dictionary<ShapeKey, int>(ShapeCapacity);
        private static readonly Snapshot[] snapshots = new Snapshot[ShapeCapacity];
        private static readonly int[] spans = new int[ShapeCapacity * 2 * Side];
        private static readonly Dictionary<OffsetKey, Vector2> offsets = new Dictionary<OffsetKey, Vector2>(OffsetCapacity);
        private static readonly OffsetKey[] offsetKeys = new OffsetKey[OffsetCapacity];
        private static int nextShape, nextOffset;
        private static long lastId;
        private long id;

        private struct Snapshot
        {
            internal ShapeKey key;
            internal long id;
            internal int left, right, top, bottom, shift;
        }

        internal SlimeShape() => Build(0);

        // Add는 0을 저장하지 않으므로 빈 접촉면을 0으로 채우면 개수까지 구분된다.
        private ulong Pair(int i) => i >= count ? 0 : poses[i] | (i + 1 < count ? (ulong)poses[i + 1] << 32 : 0);

        private void LoadOrRaster()
        {
            var key = new ShapeKey(height, Pair(0), Pair(2), Pair(4), Pair(6));
            if (shapes.TryGetValue(key, out int slot))
            {
                ref var saved = ref snapshots[slot];
                id = saved.id;
                Left = saved.left;
                Right = saved.right;
                Top = saved.top;
                Bottom = saved.bottom;
                Shift = saved.shift;
                System.Array.Copy(spans, slot * 2 * Side, Lo, 0, Side);
                System.Array.Copy(spans, (slot * 2 + 1) * Side, Hi, 0, Side);
                return;
            }

            BuildMask();
            slot = nextShape;
            nextShape = (slot + 1) % ShapeCapacity;
            if (snapshots[slot].id != 0) shapes.Remove(snapshots[slot].key);
            id = ++lastId;
            shapes.Add(key, slot);
            snapshots[slot] = new Snapshot
            {
                key = key, id = id, left = Left, right = Right, top = Top, bottom = Bottom, shift = Shift
            };
            System.Array.Copy(Lo, 0, spans, slot * 2 * Side, Side);
            System.Array.Copy(Hi, 0, spans, (slot * 2 + 1) * Side, Side);
        }

        internal static int Round(float v) => Mathf.FloorToInt(v + .5f);

        // 서버와 참가자가 같은 반올림을 사용하도록 접합면 하나를 정수 하나로 전송한다.
        internal static uint Pose(float angle, float pressure, float sway, float load)
        {
            int a = (Round(angle * 48f / Mathf.PI) % 96 + 96) % 96;
            return (uint)(a | Round(pressure * 24) << 7 | (Round(sway * 12) + 32) << 12 |
                (Round(load * 24) + 64) << 18);
        }

        internal void Add(uint pose)
        {
            if (pose == 0 || count == poses.Length) return;
            dirty |= poses[count] != pose;
            poses[count++] = pose;
        }

        internal void Build(int rise)
        {
            if (dirty || previous != count || height != 32 + rise)
            {
                height = 32 + rise;
                previous = count;
                dirty = false;
                Version++;
                LoadOrRaster();
            }
            count = 0;
        }

        private void BuildMask()
        {
            for (float scale = 1; ; scale *= .72f)
            {
                float shift = 0;
                for (int i = 0; i < count; i++)
                {
                    faces[i] = new Surface((int)poses[i], scale);
                    shift -= 6 * faces[i].x * faces[i].neck;
                }
                Shift = Round(shift);
                if (Raster() || count == 0 || scale < .05f) break;
            }
        }

        private static int Corner(int y)
        {
            int row = Mathf.Min(y + 16, 15 - y);
            return row < SlimeFrames.Corner.Length ? SlimeFrames.Corner[row] : 0;
        }

        private readonly struct Surface
        {
            internal readonly float x, y, extent, rear, depth, cap, load, sway, neck, stretch, scale, width;

            internal Surface(int pose, float strength)
            {
                float angle = (pose & 127) * Mathf.PI / 48;
                x = Mathf.Cos(angle);
                y = Mathf.Sin(angle);
                float pressure = ((pose >> 7) & 31) * strength / 24;
                sway = (((pose >> 12) & 63) - 32) * strength / 12;
                load = ((pose >> 18) - 64) * strength / 24;
                extent = rear = 0;
                for (int row = -16; row < 16; row++)
                {
                    float left = (Corner(row) - 16) * x + row * y;
                    float right = (15 - Corner(row)) * x + row * y;
                    extent = Mathf.Max(extent, Mathf.Max(left, right));
                    rear = Mathf.Max(rear, -Mathf.Min(left, right));
                }
                depth = 3.6f * pressure;
                cap = extent + .6f - depth;
                neck = Mathf.Max(0, -load - .8f);
                stretch = Mathf.Max(0, -load);
                scale = 1 / (1 - .26f * load) - 1;
                width = (1 + pressure * .022f) * (1 + .19f * Mathf.Max(load, 0));
            }
        }

        // 각 접촉면으로부터 원본 32×32 좌표를 역산한다. 양쪽에서 누르면 옆으로 부푼다.
        private bool Raster()
        {
            float pinch = 0, tx = 0, ty = 0;
            for (int i = 0; i < count; i++)
            for (int j = i + 1; j < count; j++)
            {
                ref var s = ref faces[i];
                ref var q = ref faces[j];
                float opposition = -(s.x * q.x + s.y * q.y);
                float force = Mathf.Min(s.load, q.load) * (opposition - .65f) / .35f;
                if (opposition <= .65f || force <= pinch) continue;
                pinch = force;
                tx = -s.y;
                ty = s.x;
            }
            int width = 2 * Round(512f / height);
            for (int i = 0; i < Side; i++)
                sampleX[i] = (i - Radius + .5f) * 32 / width - .5f;
            Left = Top = Radius;
            Right = Bottom = -Radius;
            bool room = false;
            for (int row = 0; row < Side; row++)
            {
                // 웹에서도 한 행의 양 끝 사이를 모두 채운다. 양쪽에서 첫 점만 찾으면 중간은 검사할 필요가 없다.
                float y = (row - Radius + .5f) * 32 / height - .5f;
                int lo = 0, hi = Side - 1;
                while (lo < Side && !Occupied(sampleX[lo], y, pinch, tx, ty)) lo++;
                if (lo == Side)
                {
                    Lo[row] = Radius + 1;
                    Hi[row] = -Radius - 1;
                    continue;
                }
                while (hi > lo && !Occupied(sampleX[hi], y, pinch, tx, ty)) hi--;
                lo -= Radius;
                hi -= Radius;
                Lo[row] = lo;
                Hi[row] = hi;
                Left = Mathf.Min(Left, lo);
                Right = Mathf.Max(Right, hi);
                Top = Mathf.Min(Top, row - Radius);
                Bottom = row - Radius;
                if (room || row < 15) continue;
                for (int j = 1; j < 16 && hi - lo >= 13; j++)
                {
                    lo = Mathf.Max(lo, Lo[row - j]);
                    hi = Mathf.Min(hi, Hi[row - j]);
                }
                room = hi - lo >= 13;
            }
            return room && Left > -Radius && Right < Radius && Top > -Radius && Bottom < Radius;
        }

        private bool Occupied(float x, float y, float pinch, float tx, float ty)
        {
            if (count == 0) return Ink(x, y);
            float dx = 0, dy = 0, total = 0;
            for (int i = 0; i < count; i++)
            {
                ref var s = ref faces[i];
                float d = x * s.x + y * s.y, t = -x * s.y + y * s.x;
                float along = d / s.extent;
                float u = d, v = t;
                if (along > -.10f)
                {
                    float phase = (along + .10f) / .68f;
                    float local = phase >= 1 ? 1 : phase * phase * (3 - 2 * phase);
                    float normal = d + (d + s.rear) * s.scale * local;
                    if (normal > s.cap) return false;
                    float r = (normal / s.extent - .08f) / .92f;
                    r = r <= 0 ? 0 : r >= 1 ? 1 : r;
                    u = normal + .52f * s.depth * r * r;
                    float taper = 1 - s.stretch * (.1f + .23f * r * r) - .61f * s.neck * r * r;
                    if (taper < .105f) taper = .105f;
                    v = t / (1 + local * (s.width * taper - 1));
                    if (s.sway != 0)
                        v -= local * s.sway * Mathf.Clamp01((s.extent - normal) / (s.extent * 1.8f));
                }
                if (count == 1)
                    return Ink(x + (u * s.x - v * s.y - x), y + (u * s.y + v * s.x - y));
                float weight = Mathf.Clamp((along + .38f) / 1.2f, .06f, 1);
                dx += weight * (u * s.x - v * s.y - x);
                dy += weight * (u * s.y + v * s.x - y);
                total += weight;
            }
            x += dx / Mathf.Max(1, total);
            y += dy / Mathf.Max(1, total);
            float across = .27f * pinch * (x * tx + y * ty);
            return Ink(x - across * tx, y - across * ty);
        }

        private static bool Ink(float x, float y)
        {
            if (x < -16.5f || x >= 15.5f || y < -16.5f || y >= 15.5f) return false;
            int col = Round(x), row = Round(y);
            int corner = Corner(row);
            return col >= -16 + corner && col <= 15 - corner;
        }

        // 반지름을 좁히는 동안에는 맞닿은 변의 개수가 필요 없다.
        private bool Overlaps(SlimeShape b, int x, int y)
        {
            if (x + b.Right < Left || x + b.Left > Right) return false;
            int start = Mathf.Max(b.Top, Top - y) + Radius;
            int end = Mathf.Min(b.Bottom, Bottom - y) + Radius;
            for (int j = start; j <= end; j++)
            {
                int i = j + y;
                if (b.Lo[j] <= b.Hi[j] && Lo[i] <= Hi[i] && x + b.Hi[j] >= Lo[i] && x + b.Lo[j] <= Hi[i])
                    return true;
            }
            return false;
        }

        // -1은 겹침, 0은 떨어짐, 양수는 맞닿은 픽셀의 변 개수.
        internal int Contact(SlimeShape b, int x, int y)
        {
            if (x + b.Right + 1 < Left || x + b.Left - 1 > Right) return 0;
            int edges = 0;
            int start = Mathf.Max(b.Top, Top - y - 1) + Radius;
            int end = Mathf.Min(b.Bottom, Bottom - y + 1) + Radius;
            for (int j = start; j <= end; j++)
            {
                int i = j + y;
                if (i < 0 || i >= Side || b.Lo[j] > b.Hi[j]) continue;
                int left = x + b.Lo[j], right = x + b.Hi[j];
                if (Lo[i] <= Hi[i])
                {
                    if (right >= Lo[i] && left <= Hi[i]) return -1;
                    if (right + 1 == Lo[i] || left - 1 == Hi[i]) edges++;
                }
                if (i > 0) edges += Overlap(i - 1, left, right);
                if (i + 1 < Side) edges += Overlap(i + 1, left, right);
            }
            return edges;
        }

        private int Overlap(int i, int l, int r) => Mathf.Max(0, Mathf.Min(r, Hi[i]) - Mathf.Max(l, Lo[i]) + 1);

        internal int Separation(SlimeShape b, int dy)
        {
            const int pad = 4;
            int distance = 0;
            for (int row = b.Top; row <= b.Bottom; row++)
            {
                int end = Mathf.Min(Bottom, row + dy + pad);
                for (int i = Mathf.Max(Top, row + dy - pad); i <= end; i++)
                    distance = Mathf.Max(distance, Hi[i + Radius] - b.Lo[row + Radius] + pad + 1);
            }
            return distance;
        }

        internal Vector2 Offset(SlimeShape b, int degrees)
        {
            var key = new OffsetKey(id, b.id, degrees);
            if (offsets.TryGetValue(key, out var offset)) return offset;
            offset = FindOffset(b, degrees);
            if (offsets.Count == OffsetCapacity) offsets.Remove(offsetKeys[nextOffset]);
            offsets.Add(key, offset);
            offsetKeys[nextOffset] = key;
            nextOffset = (nextOffset + 1) % OffsetCapacity;
            return offset;
        }

        private Vector2 FindOffset(SlimeShape b, int degrees)
        {
            float nx = Mathf.Cos(degrees * Mathf.Deg2Rad), ny = Mathf.Sin(degrees * Mathf.Deg2Rad);
            int dx = 0, dy = 0;
            for (float r = 60; r > 6; r -= .5f)
            {
                dx = Round(r * nx);
                dy = Round(r * ny);
                if (Overlaps(b, dx, dy)) break;
            }
            float best = float.PositiveInfinity;
            Vector2 point = new Vector2(Round(40 * nx), -Round(40 * ny));
            for (int oy = -3; oy <= 3; oy++)
            for (int ox = -3; ox <= 3; ox++)
            {
                int x = dx + ox, y = dy + oy;
                int edges = Contact(b, x, y);
                if (edges <= 0) continue;
                float tangent = -x * ny + y * nx;
                float score = tangent * tangent + (ox * ox + oy * oy) * .11f - Mathf.Min(7, edges) * .16f;
                if (score >= best) continue;
                best = score;
                point = new Vector2(x, -y);
            }
            return point / PlayerMotor.Pixels;
        }
    }
}
