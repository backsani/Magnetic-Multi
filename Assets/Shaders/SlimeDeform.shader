// 픽셀아트 슬라임 변형 쉐이더 (URP 2D, Unlit).
//
// 화면 픽셀마다 "원본 텍스처의 어느 텍셀을 가져올지"를 역으로 계산한다 (역샘플링).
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
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #define MAX_CONTACTS 8 // SlimeDeformer.MaxContactsLimit 와 같아야 함

            TEXTURE2D(_MainTex);
            SAMPLER(my_point_clamp_sampler); // 인라인 샘플러: 점 샘플링 + 가장자리 고정
            float4 _MainTex_TexelSize;

            float4 _BodyExtents;
            float _Expand;
            float4 _OutlineColor;
            float _SeamDarken;

            float4 _Contacts[MAX_CONTACTS];
            float _ContactCount;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 p = v.positionOS;
                p.xy *= _Expand; // 피벗(중앙) 기준으로 사각형 확대
                o.positionCS = TransformObjectToHClip(p);
                o.uv = (v.uv - 0.5) * _Expand + 0.5;
                o.color = v.color; // SpriteRenderer.color (플레이어 색)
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
                float2 e = _BodyExtents.xy;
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

            // 출력 픽셀 p 의 원본 색 (몸 밖이면 투명)
            float4 Ink(float2 p, int count, float pinch, float2 tdir, out float seam)
            {
                float4 m = MapPixel(p, count, pinch, tdir);
                seam = m.w;
                if (m.z > 0.5) return float4(0, 0, 0, 0);
                float2 size = _MainTex_TexelSize.zw;
                float2 idx = floor(m.xy + size * 0.5 + 0.5);
                if (idx.x < 0 || idx.y < 0 || idx.x >= size.x || idx.y >= size.y) return float4(0, 0, 0, 0);
                return SAMPLE_TEXTURE2D_LOD(_MainTex, my_point_clamp_sampler, (idx + 0.5) / size, 0);
            }

            float InkAlpha(float2 p, int count, float pinch, float2 tdir)
            {
                float unused;
                return Ink(p, count, pinch, tdir, unused).a;
            }

            float4 frag(Varyings i) : SV_Target
            {
                int count = (int)min(_ContactCount, (float)MAX_CONTACTS);
                float pinch;
                float2 tdir;
                ComputePinch(count, pinch, tdir);

                float2 size = _MainTex_TexelSize.zw;
                float2 p = floor(i.uv * size) - size * 0.5; // 텍셀 격자 스냅

                float seam;
                float4 c = Ink(p, count, pinch, tdir, seam);
                if (c.a > 0.5)
                {
                    c.rgb *= i.color.rgb;
                    if (seam > 0.5) c.rgb *= _SeamDarken;
                    c.a *= i.color.a;
                    return c;
                }

                // 극 테두리: 상하좌우 이웃 중 몸이 있으면 테두리 색 (변형된 외곽선을 따라감)
                if (_OutlineColor.a > 0)
                {
                    float edge = max(max(InkAlpha(p + float2(1, 0), count, pinch, tdir), InkAlpha(p - float2(1, 0), count, pinch, tdir)),
                                     max(InkAlpha(p + float2(0, 1), count, pinch, tdir), InkAlpha(p - float2(0, 1), count, pinch, tdir)));
                    if (edge > 0.5) return float4(_OutlineColor.rgb, _OutlineColor.a * i.color.a);
                }

                clip(-1);
                return float4(0, 0, 0, 0);
            }
            ENDHLSL
        }
    }
}
