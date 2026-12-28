#ifndef MAGNETIC_SLIME_MOTION
#define MAGNETIC_SLIME_MOTION
#include "SlimeTracks.hlsl"

// sprite.js와 같은 좌표계. 오른쪽과 아래가 양수이며 모든 범위는 양끝을 포함한다.
float4 _Terrain;       // 발바닥 높이 사용, 왼쪽과 오른쪽 벽의 눌림, 압력에 따른 위쪽 팽창
float4 _TerrainSole[5]; // 발바닥 18열의 지형 높이
float4 _Body;       // left, right, top, bottom (발 높이 보정 포함)
float4 _PoseState;  // 몸 종류, 접합부 중심 보정(접지 시 안착률), 코어 관성 x/y
float4 _Travel;     // 보행 위상, 부호 있는 속도, 속도 변경 시각, 휴식 시작 시각
float4 _Bond;       // 좌우 연결 비트, 방향 × (당김 단계 + 1), 분리 시각, 분리 방향 × 접촉면까지의 거리
float _SlimeClockOffset, _SlimeTick;
float4 _Platform;     // 중립 탑승 때 발과 받침면이 함께 내려가는 높이
float4 _Support;    // 바닥 반동, 압축, 하중에 의한 처짐, 발이 뜬 높이
float4 _Mask[16];   // 회전·다중 접촉 때만 사용. 한 성분에 물리 마스크 한 줄의 양끝
// SlimePixels의 입력 번호와 일치시킨다. TRACKED와 PULLING은 GPU 내부에서만 사용한다.
#define REST 1
#define CONTACT 2
#define AIRBORNE 3
#define PLANTED 4
#define TRACKED 5
#define PULLING 6
#define LOADED 7

int RoundDot(float x) { return (int)floor(x + 0.5); }

int Corner(int k)
{
    return k == 0 ? 7 : k == 1 ? 4 : k == 2 ? 3 : k == 3 ? 2 : k < 7 ? 1 : 0;
}

int Heel(int extra, int k)
{
    return k == 0 ? extra : k == 1 ? int(uint(extra) * 60u / 100u) : k == 2 ? int(uint(extra) * 44u / 100u) :
        k == 3 ? int(uint(extra) * 31u / 100u) : (extra >= 5 && k < 7 ? 1 : 0);
}

int2 MaskRow(int j)
{
    j = clamp(j, 0, 63);
    uint v = (uint)_Mask[j >> 2][j & 3];
    return int2(v & 63u, v >> 6) - 31;
}

int2 Interior(int2 a, int2 b, int2 c)
{
    return int2(max(b.x + 1, max(a.x, c.x)), min(b.y - 1, min(a.y, c.y)));
}

// 비스듬한 접합부에서는 눈과 코어가 들어가는 가장 가까운 연속 구간을 찾는다.
// 정점에서만 실행한다. 원래 위치에 한 칸 여유가 있으면 즉시 끝낸다.
int2 Fit(int2 target, int height, int halfWidth, int first, int last)
{
    int cost = 999;
    int2 result = target;
    [loop] for (int j = first - 1; j <= last; ++j)
    {
        int y = j < first ? target.y : j;
        int score = abs(y - target.y) * 3;
        if (y < first || y > last || score > cost) continue;
        int2 span = int2(-30, 30);
        int row = y - (int)_Body.z;
        int2 a = MaskRow(row - 1), b = MaskRow(row);
        [loop] for (int r = 0; r < height; ++r)
        {
            int2 c = MaskRow(row + r + 1);
            int2 inner = Interior(a, b, c);
            span = int2(max(span.x, inner.x), min(span.y, inner.y));
            a = b;
            b = c;
        }
        int room = span.y - span.x + 1 - halfWidth * 2;
        if (room < 0) continue;
        int pad = room >= 2 ? 1 : 0;
        int x = clamp(target.x, span.x + halfWidth + pad, span.y + 1 - halfWidth - pad);
        score += abs(x - target.x) + (pad == 0 ? 4 : 0);
        if (score == 0) return int2(x, y);
        if (j >= first && score < cost) { cost = score; result = int2(x, y); }
    }
    return result;
}

int IdlePress(float now)
{
    int beat = (uint)(max(0.0, now + _SlimeClockOffset) * 50 + .0002) % 120u;
    return beat >= 50 && beat < 79 ? 2 : beat >= 36 && beat < 97 ? 1 : 0;
}

// 정점에서 50 Hz 프레임과 얼굴 위치를 결정하고 같은 값을 사각형 전체에 쓴다.
void Animate(float now, out int4 bounds, out int4 mode, out int4 face, out int2 light)
{
    bounds = (int4)_Body;
    int kind = (int)_PoseState.x;
    int links = (int)_Bond.x;
    int dir = _Travel.y < 0 ? -1 : 1;
    int index = 0;
    int width = bounds.y - bounds.x + 1;
    int h = bounds.w - bounds.z + 1;
    int center = RoundDot((bounds.x + bounds.y + 1) * .5) + (int)_PoseState.y;
    int eye = 0, core = (int)_PoseState.z, dy = (int)_PoseState.w;
    float elapsed = now - _Bond.z;
    int age = (int)floor(elapsed * 50.0 + .0002);
    bool snap = _Bond.w != 0 && age >= 0 && age < 36;
    if (_Bond.y != 0 || snap)
    {
        // 반동 마스크가 활성화된 CONTACT 상태에서도 단독 분리 프레임을 사용한다.
        bool detached = links == 0 && _Bond.y == 0;
        kind = PULLING;
        dir = (_Bond.y != 0 ? _Bond.y : _Bond.w) < 0 ? -1 : 1;
        bool other = (links & (dir > 0 ? 1 : 2)) != 0;
        int outer = dir > 0 ? bounds.x : bounds.y + 1;
        dy = 0;
        int tick = clamp((int)floor(elapsed * 90.0 + .0004), 0, 64);
        if (_Bond.y != 0)
        {
            index = (int)abs(_Bond.y) - 1;
            h = 32;
            eye = index < 6 ? 0 : -dir;
            core = index >= 3 && index < 18 ? dir : 0;
        }
        else
        {
            index = 40 + age;
            int3 pose = ReleasePose[clamp(age, 0, 35)];
            if (detached) width = FreeWidth[tick];
            else if (age < 5) width = pose.x - (other ? 3 : 0);
            width = min(width, (int)abs(_Bond.w) - dir * outer);
            h = pose.y;
            core = dir * pose.z;
        }
        bounds.x = dir > 0 ? outer : outer - width;
        bounds.y = bounds.x + width - 1;
        center = outer + dir * (index < 45 ? (other ? 13 : 16) : (width + 1) >> 1);
        width = other ? 27 : 32;
        // Unity의 고정 콜라이더는 분리 시 바로 기본 폭으로 복귀한다. 볼이 가장 많이
        // 눌리는 네 틱은 웹의 접촉 윤곽과 얼굴 위치를 시각적으로만 재생한다.
        if (detached && tick >= 8 && tick < 12)
        {
            kind = TRACKED;
            index = dir > 0 ? 18 : 19;
            h = 34;
            width = 28;
            center = -2 * dir;
            core = 2 * dir;
            dy = tick < 11 ? -1 : 0;
            dir = 1;
        }
    }
    // 분리 뒤 약한 잔진동이 사라지는 동안은 원본처럼 기본 윤곽과 코어 관성을 유지한다.
    else if (_Bond.w != 0 && kind == REST && links == 0 && elapsed * 90 < 78)
    {
        kind = AIRBORNE;
    }
    else if (kind == REST || kind == PLANTED || kind == LOADED)
    {
        bool free = kind != LOADED;
        if (!free) kind = PLANTED;
        center = kind == PLANTED ? RoundDot((bounds.x + bounds.y + 1) * .5) : 0;
        // 바닥에 나란히 붙은 두 몸은 18칸의 발바닥을 유지한 채 어깨만 늘어난다.
        if (free) { dy = 0; core = 0; }
        if (kind == PLANTED) bounds.w += (int)_Support.w;
        if (_Travel.y != 0 && free)
        {
            int delay = (links & (dir > 0 ? 2 : 1)) != 0 ? 2 : 0;
            float phase = _Travel.x + abs(_Travel.y) * (now - _Travel.z) * 50;
            index = (uint)(max(0.0, phase) + (18 - delay)) % 18u;
            int3 pose = WalkPose[index];
            if (links == 0)
            {
                kind = TRACKED;
                h = pose.x;
                eye = dir * pose.y;
                core = dir * pose.z;
                width = WalkWidth[index];
            }
            else
            {
                h = 32 + RoundDot((pose.x - 32) * .72);
                eye = links == 3 ? 0 : dir;
                core = links == 3 ? (int)_PoseState.z : dir;
            }
        }
        else if (_Travel.y == 0 || _Support.x >= .06 || _Support.y >= .10)
        {
            int press = IdlePress(now);
            if (_Support.w > 0 || _Travel.y != 0) press = 0;
            int rise = clamp(RoundDot(5.5 * _Support.x + 3 * _Support.y), 0, 4);
            h = 32 + rise - (int)_Support.z - min(press, now - _Travel.w < .05 ? 1 : 2);
        }
    }
    if (kind == REST || kind == PLANTED) h += RoundDot(_Terrain.w);
    if (kind == REST || kind == PLANTED)
    {
        // 한 명이 받치면 2칸, 두 명이 나누면 1칸 내려앉는다. 위쪽 몸의 발바닥은 호흡과 무관하다.
        if (_Platform.x > 0)
        {
            bounds.w += (int)_Platform.x;
            h = 30 - IdlePress(now);
        }
        if (_Platform.y > 0) h = 32 - (int)_Platform.y;
    }
    bounds.z = bounds.w + 1 - h;
    int2 gem = int2(center + core, bounds.z + RoundDot(8 + .32 * (h - 32)) + dy);
    int2 eyes = int2(center + eye, bounds.z + RoundDot(19 + .56 * (h - 32)));
    if (kind == CONTACT)
    {
        gem = Fit(gem, 8, 5, bounds.z + 2, bounds.w - 13);
        eyes = Fit(eyes, 4, 6, gem.y + 9, bounds.w - 4);
    }
    face = int4(eyes, gem);
    mode = int4(kind, index, dir, links);
    light = int2(clamp(center - 12, bounds.x, max(bounds.x, bounds.y - 10)), RoundDot(min(35, width) * .345));
}

int2 BaseEdge(int y, int4 bounds, int4 mode)
{
    int j = y - bounds.z, d = bounds.w - y;
    int k = min(j, d);
    if (k < 0) return int2(31, -31);
    int kind = mode.x, index = mode.y, dir = mode.z;
    if (kind == CONTACT) return MaskRow(j);
    if (kind == TRACKED)
    {
        uint packed = MotionEdges[index * 18 + (j >> 1)] >> ((j & 1) * 16);
        int2 span = int2(packed & 255u, (packed >> 8) & 255u) - 32;
        return dir > 0 ? span : -1 - span.yx;
    }
    if (kind == AIRBORNE)
    {
        // 면적을 유지한 32×32 원형의 역샘플링. 경계가 정확히 반 칸일 때 JS처럼 올림한다.
        int h = j + d + 1, w = bounds.y - bounds.x + 1;
        int row = (int)(uint(j * 32 + 16) / uint(h));
        int radius = (16 - Corner(min(row, 31 - row))) * w;
        return int2(-((radius + 16) >> 5), ((radius + 15) >> 5) - 1);
    }
    bool left = (mode.w & 1) != 0, right = (mode.w & 2) != 0;
    int corner = Corner(k);
    if (_Platform.x > 0 && d < j) corner = Corner(d + 1);
    if (_Platform.y > 0 && j < d) corner = Corner(j + (int)_Platform.y);
    int seam = k == 0 ? 3 : k == 1 ? 1 : 0;
    if (kind == PLANTED && _PoseState.y < 1) seam = RoundDot(lerp((float)corner, (float)seam, _PoseState.y));
    int2 inset = int2(left ? seam : corner, right ? seam : corner);
    if (kind == PLANTED && d < j)
    {
        int extra = max(0, bounds.y - bounds.x + 1 - 18);
        int outer = min(extra, clamp(extra - 2, 3, 7));
        int l = left && right ? extra >> 1 : left ? extra - outer : outer;
        inset = int2(Heel(l, k), Heel(extra - l, k));
    }
    if (kind == PULLING)
    {
        int lip = corner;
        if (index < 45)
        {
            uint v = Neck[index][min(k >> 2, 3)];
            lip = int((v >> ((k & 3) * 8)) & 255u);
            // 좁은 벽 사이에서는 목의 굴곡이 눈과 코어를 자르지 않게 한다.
            int reach = dir > 0 ? bounds.y + 1 : -bounds.x;
            lip = min(lip, max(0, reach - (k == 0 ? 7 : 8)));
        }
        if (dir > 0) inset.y = lip;
        else inset.x = lip;
    }
    return int2(bounds.x + inset.x, bounds.y - inset.y);
}

int2 Edge(int y, int4 bounds, int4 mode)
{
    int2 span = BaseEdge(y, bounds, mode);
    if (_Terrain.y > 0) span.x = max(span.x, -16 + (int)_Terrain.y);
    if (_Terrain.z > 0) span.y = min(span.y, 15 - (int)_Terrain.z);
    return span;
}

int FloorRow(int x, int y, int bottom)
{
    if (_Terrain.x == 0 || y < bottom - 10) return y;
    int column = clamp(x + 9, 0, 17);
    int shift = (int)_TerrainSole[column >> 2][column & 3];
    // 눈 아래에서만 변형한다. 하단이 늘어나는 경우 옆면의 직선 구간을 이어 채운다.
    return max(bottom - 10, y - shift);
}
#endif
