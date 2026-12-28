// 픽셀아트 슬라임 변형 쉐이더 (URP 2D, Unlit).
//
// 화면 픽셀마다 "도트 윤곽의 어느 위치를 그릴지"를 역으로 계산한다 (역샘플링).
// 점 샘플링 + 텍셀 격자 스냅이라 원본 픽셀 색만 옮겨지고 중간 색이 생기지 않는다.
//
// 접촉면 (SlimeDeformer 가 MaterialPropertyBlock 으로 전달, 최대 MAX_CONTACTS 개)
//   _Contacts[k].xy = 접촉 방향 (슬라임 중심 → 상대, 월드 기준 단위 벡터)
//   _Contacts[k].z  = 누름 (pressure, 0~1): 접촉면을 얼마나 깊이 눌러 평평하게 할지
//   _Contacts[k].w  = 하중 (load, -1~1): + 면 그 방향으로 납작해지며 옆으로 퍼짐, - 면 그 방향으로 늘어남
//
// 스프라이트 조건: 텍스처 한 장 전체를 쓰는 Single 스프라이트, 피벗 중앙, Mesh Type = Full Rect.
// 늘어날 공간을 위해 정점 단계에서 사각형을 _Expand 배 키운다.
Shader "MagneticMultiGame/SlimeDeform"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _BodyExtents ("몸 반지름 (텍셀, x = 가로, y = 세로)", Vector) = (11.5, 14.5, 0, 0)
        _Expand ("그리기 영역 배율 (늘어날 공간)", Range(1, 3)) = 2
        [PerRendererData] _OutlineColor ("테두리 색 (극 색)", Color) = (1, 1, 1, 0)
        _SeamDarken ("접촉선 밝기 배율", Range(0, 1)) = 0.75
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "False"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            #define MAX_CONTACTS 8 // SlimeDeformer.MaxContactsLimit 와 같아야 함

            TEXTURE2D(_MainTex);
            SAMPLER(my_point_clamp_sampler); // 인라인 샘플러: 점 샘플링 + 가장자리 고정
            float4 _MainTex_TexelSize;

            float4 _BodyExtents;
            float _Expand;
            #include "SlimeMotion.hlsl"
            float4 _Inks[4];
            float _Pole;
            float4 _SlimeGrid; // xy 보정량. z가 0이면 월드 단위, 1이면 참가자 화면의 정수 도트 단위
            float _SeamDarken;

            float4 _Contacts[MAX_CONTACTS];
            float _ContactCount;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            // 접합된 몸은 이미 자력과 압력을 반영한 마스크를 쓴다. 재변형하면 접촉면이 어긋난다.
            int ContactCount()
            {
                return _Bond.x != 0 ? 0 : (int)min(_ContactCount, (float)MAX_CONTACTS);
            }

            void ComputePinch(int count, out float pinch, out float2 tdir);

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                nointerpolation int4 bounds : TEXCOORD1;
                nointerpolation int4 mode : TEXCOORD2;
                nointerpolation int4 face : TEXCOORD3;
                nointerpolation int2 light : TEXCOORD4;
                nointerpolation float3 pinch : TEXCOORD5;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 p = v.positionOS;
                p.xy *= _Expand; // 피벗(중앙) 기준으로 사각형 확대
                o.positionCS = TransformObjectToHClip(p);
                if (_PoseState.x != 0 && unity_OrthoParams.w > .5)
                {
                    // 물리 위치와 카메라 보간은 유지하고 최종 사각형만 화면 픽셀에 맞춘다.
                    float2 center = TransformObjectToHClip(float3(0, 0, 0)).xy * .5 + .5;
                    float2 screen = center * _ScaledScreenParams.xy;
                    float3 origin = TransformObjectToWorld(float3(0, 0, 0));
                    if (_SlimeGrid.z > 0)
                        origin.xy = (floor(origin.xy * (32.0 / 0.9) + .5) + _SlimeGrid.xy) * (0.9 / 32.0);
                    else origin.xy += _SlimeGrid.xy;
                    float2 snapped = floor((TransformWorldToHClip(origin).xy * .5 + .5) * _ScaledScreenParams.xy + .5);
                    o.positionCS.xy += (snapped - screen) * 2 / _ScaledScreenParams.xy;
                }
                o.uv = (v.uv - 0.5) * _Expand + 0.5;
                o.color = v.color; // SpriteRenderer.color (플레이어 색)
                Animate(_SlimeTick > 0 ? _SlimeTick : _Time.y, o.bounds, o.mode, o.face, o.light);
                ComputePinch(ContactCount(), o.pinch.x, o.pinch.yz);
                return o;
            }

            struct Surf
            {
                float2 n;
                float extent;      // 중심에서 n 방향 몸 끝까지 (텍셀)
                float rear;        // 중심에서 -n 방향 몸 끝까지
                float depth;       // 접촉면을 눌러 들어가는 깊이
                float cap;         // 이보다 바깥은 잘림 (눌린 평평한 면)
                float pressure;
                float heightScale; // n 방향 높이 배율 (하중 + → 줄어듦, - → 늘어남)
                float stretch;     // 늘어남 정도 (0~1)
                float widthScale;  // n 수직 방향 폭 배율 (눌리면 옆으로 퍼짐)
            };

            Surf MakeSurf(float4 c)
            {
                Surf s;
                s.n = c.xy;
                s.pressure = c.z;
                float load = c.w;
                float2 e = float2(16,16);
                // 타원 몸의 지지 함수 (중심 대칭이라 rear = extent)
                s.extent = max(1.0, sqrt(e.x * e.x * s.n.x * s.n.x + e.y * e.y * s.n.y * s.n.y));
                s.rear = s.extent;
                s.depth = 3.6 * s.pressure;
                s.cap = s.extent + 0.6 - s.depth;
                s.heightScale = 1.0 - 0.26 * load;
                s.stretch = max(0.0, -load);
                s.widthScale = (1.0 + s.pressure * 0.022) * (1.0 + 0.19 * max(load, 0.0));
                return s;
            }

            // 반대쪽 두 면에서 동시에 눌리면 눌린 축의 수직 방향으로 더 부풀린다
            void ComputePinch(int count, out float pinch, out float2 tdir)
            {
                pinch = 0;
                tdir = float2(0, 0);
                [loop] for (int a = 0; a < MAX_CONTACTS; a++)
                {
                    if (a >= count) break;
                    [loop] for (int b = a + 1; b < MAX_CONTACTS; b++)
                    {
                        if (b >= count) break;
                        float4 ca = _Contacts[a];
                        float4 cb = _Contacts[b];
                        float opposition = -dot(ca.xy, cb.xy);
                        float force = min(ca.w, cb.w) * (opposition - 0.65) / 0.35;
                        if (opposition > 0.65 && ca.w > 0 && cb.w > 0 && force > pinch)
                        {
                            pinch = force;
                            tdir = float2(-ca.y, ca.x);
                        }
                    }
                }
            }

            // 출력 픽셀 p (텍셀 단위, 원본 중심 기준) → 원본 좌표. z = 1 이면 잘림, w = 1 이면 접촉선
            float4 MapPixel(float2 p, int count, float pinch, float2 tdir)
            {
                if (count == 0) return float4(p, 0, 0);

                float2 delta = float2(0, 0);
                float total = 0;
                float seam = 0;
                bool single = count == 1;

                [loop] for (int k = 0; k < MAX_CONTACTS; k++)
                {
                    if (k >= count) break;
                    Surf s = MakeSurf(_Contacts[k]);
                    float d = dot(p, s.n);                 // 접촉 방향 성분
                    float t = -p.x * s.n.y + p.y * s.n.x;  // 수직 성분

                    // 접촉면 쪽 볼만 변형하고 반대쪽은 원래 외곽선을 유지
                    float along = d / s.extent;
                    float phase = saturate((along + 0.10) / 0.68);
                    float local = phase * phase * (3.0 - 2.0 * phase);
                    float normal = d + (d + s.rear) * (1.0 / s.heightScale - 1.0) * local;
                    if (normal > s.cap) return float4(0, 0, 1, 0);

                    float ramp = saturate((normal / s.extent - 0.08) / 0.92);
                    float u = normal + 0.52 * s.depth * ramp * ramp;
                    float cheek = 1.0 + local * (s.widthScale * (1.0 - s.stretch * (0.10 + 0.23 * ramp * ramp)) - 1.0);
                    float v = t / cheek;

                    float w = single ? 1.0 : clamp((d / s.extent + 0.38) / 1.2, 0.06, 1.0);
                    delta += w * (float2(u * s.n.x - v * s.n.y, u * s.n.y + v * s.n.x) - p);
                    total += w;
                    if (s.pressure > 0.51 && normal > s.cap - 0.58) seam = 1;
                }

                float2 sp = p + delta / (single ? 1.0 : max(1.0, total));
                sp -= 0.27 * pinch * dot(sp, tdir) * tdir;
                return float4(sp, 0, seam);
            }

            float3 RGB(uint value)
            {
                float3 c = float3(value >> 16, (value >> 8) & 255, value & 255) / 255.0;
                #if defined(UNITY_COLORSPACE_GAMMA)
                    return c;
                #else
                    return SRGBToLinear(c);
                #endif
            }

            // 10×8 코어. 몸의 색과 관계없이 원본의 픽셀 격자를 고정한다.
            float3 Gem(int x, int y, float3 baseColor)
            {
                if (x < 0 || x >= 10 || y < 0 || y >= 8) return baseColor;
                int a = min(x, 9 - x);
                if (_Pole < 0.5)
                {
                    int edge = y == 7 ? 1 : max(0, 4 - y);
                    if (a < edge) return baseColor;
                    if (a == edge || y == 7) return RGB(0x10215c);
                    return RGB(y > 0 && y <= 4 && x == 5 - y ? 0xa2f5ff : 0x2362fa);
                }
                if (_Pole < 1.5)
                {
                    int edge = y == 0 ? 1 : max(0, y - 3);
                    if (a < edge) return baseColor;
                    if (a == edge || y == 0) return RGB(0x620d37);
                    return RGB(x == edge + 1 && y < 5 ? 0xffe2a1 : 0xf51647);
                }
                int edge = 4 - min(y, 7 - y);
                if (a < edge) return baseColor;
                if (a == edge) return RGB(0x422d62);
                return RGB(x + y >= 9 ? 0xc1b5fc : 0xfffbdc);
            }

            float4 frag(Varyings i) : SV_Target
            {
                if (_PoseState.x == 0)
                    return SAMPLE_TEXTURE2D_LOD(_MainTex, my_point_clamp_sampler, i.uv, 0) * i.color;
                int count = ContactCount();
                float2 grid = floor((i.uv - 0.5) * (32.0 / 0.9)) + 0.5;
                float4 m = MapPixel(grid, count, i.pinch.x, i.pinch.yz);
                int x = (int)floor(m.x);
                int screenY = (int)floor(-m.y);
                int y = FloorRow(x, screenY, i.bounds.w);
                if (m.z > 0.5 || y < i.bounds.z || y > i.bounds.w) discard;
                int2 span = Edge(y, i.bounds, i.mode);
                if (x < span.x || x > span.y) discard;
                int2 a = Edge(y - 1, i.bounds, i.mode);
                int2 b = Edge(y + 1, i.bounds, i.mode);
                int2 inner = Interior(a, span, b);
                if (_Terrain.x != 0 && screenY >= i.bounds.w - 10)
                {
                    int2 left = Edge(FloorRow(x - 1, screenY, i.bounds.w), i.bounds, i.mode);
                    int2 right = Edge(FloorRow(x + 1, screenY, i.bounds.w), i.bounds, i.mode);
                    if (x - 1 < left.x || x - 1 > left.y || x + 1 < right.x || x + 1 > right.y)
                        inner = int2(31, -31);
                }
                float3 ink = _Inks[0].rgb;
                if (x >= inner.x && x <= inner.y)
                {
                    int2 above = Interior(Edge(y - 2, i.bounds, i.mode), a, span);
                    int2 below = Interior(span, b, Edge(y + 2, i.bounds, i.mode));
                    int k = y - i.bounds.z, d = i.bounds.w - y;
                    bool topCorner = k <= 4 || k == 7;
                    bool heel = d == 7 || (d >= 2 && d <= 4);
                    int2 upper = int2(above.x - inner.x, inner.y - above.y);
                    int2 lower = int2(below.x - inner.x, inner.y - below.y);
                    int2 rimWidth = 1 + clamp(max(topCorner ? upper : 0, heel ? lower : 0), 0, k == 2 ? 3 : 1);
                    bool rim = k == 1 || x < above.x || x > above.y ||
                        (d > 2 && (x < below.x || x > below.y)) ||
                        (d > 1 && (x - inner.x < rimWidth.x || inner.y - x < rimWidth.y));
                    int gx = x - i.light.x;
                    bool glint = (k >= 2 && k <= 7 && gx >= ((k == 2 || k == 7) ? 6 : 5) &&
                        gx <= ((k == 2 || k == 7) ? 9 : 10)) || (k >= 6 && k <= 8 && gx >= 0 && gx < 3);
                    int dist = min(y - (int)i.face.y - 2, d - 3);
                    float radius = i.light.y - (dist == 0 ? 3 : dist == 1 ? 2 : 0);
                    bool shade = dist >= 0 && abs(x + 0.5 - i.face.x) <= radius;
                    ink = rim || glint ? _Inks[3].rgb : shade ? _Inks[2].rgb : _Inks[1].rgb;
                    if (m.w > 0.5) ink *= _SeamDarken;
                    // 눈과 코어는 역변형을 적용하지 않는다.
                    int2 face = (int2)floor(float2(grid.x, -grid.y));
                    ink = Gem(face.x - (int)i.face.z + 5, face.y - (int)i.face.w, ink);
                    float eye = abs(face.x + 0.5 - i.face.x);
                    if (face.y >= i.face.y && face.y < i.face.y + 4 && eye >= 4 && eye < 6) ink = RGB(0x141c35);
                }
                return float4(ink, i.color.a);
            }
            ENDHLSL
        }
    }
}
