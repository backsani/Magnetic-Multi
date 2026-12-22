# ImageMaker - 영상/이미지 → 투명 스프라이트 → 걷기 애니메이션 제작 기록

> 작성: 2026-11-24. 드라군 테스트(삭제됨)에서 쓴 방법을 다시 쓸 수 있게 정리한 문서.
> 결과물·스크립트는 모두 지웠으므로, 아래 코드를 복사해서 다시 만든다.

## 1. 전체 흐름

| 단계 | 도구 | 결과 |
|---|---|---|
| 1. 영상에서 프레임 추출 | ffmpeg (`imageio-ffmpeg` 패키지에 포함) | `frames/f001.png` ... |
| 2. 흰 배경 제거 + 테두리 정리 | Python + Pillow (`cut_background.py`) | `cut.png` (투명 배경) |
| 3. 부위 분리 + 걷기 프레임 생성 | Python + Pillow (`make_walk.py`) | `<Name>_Walk.png` (가로 스프라이트 시트), `<Name>.png` |
| 4. Unity 임포트·슬라이스·클립·Animator | Unity MCP `execute_code` | `.anim`, `.controller`, 씬 오브젝트 |

- 작업용 파일(프레임, 스크립트, 미리보기)은 프로젝트 밖(scratchpad 등)에 두고, 최종 PNG 만 `Assets/Art/<Name>/` 에 넣는다.
- 이 PC 환경: Python 3.10 + Pillow 12 있음. numpy·OpenCV·ffmpeg 없음 → 스크립트는 Pillow 만 사용.

## 2. 프레임 추출

```bash
python -m pip install --user imageio-ffmpeg        # 테스트 후 제거했으므로 다시 설치 필요
FF=$(python -c "import imageio_ffmpeg;print(imageio_ffmpeg.get_ffmpeg_exe())")
mkdir -p frames
"$FF" -loglevel error -y -i "원본.mp4" "frames/f%03d.png"
```

- **Unity VideoPlayer 로는 안 됨**: 에디터(플레이 모드 아님)에서 `Prepare()`/`Play()` 해도 `isPrepared` 가 false 로 남는다 (`QueuePlayerLoopUpdate` 를 계속 불러도 동일). 플레이 모드는 execute_code 의 콜백이 도메인 리로드로 사라져서 번거롭다.
- 영상 정보 확인은 Unity 에서 가능: `AssetDatabase.LoadAssetAtPath<VideoClip>(path)` → `width`, `height`, `frameCount`, `frameRate`.
- 드라군 원본: 146×196, 20fps, 84프레임. 정면 모습. 이번에는 **첫 프레임 한 장**으로 걷기를 직접 만들었다 (영상 움직임은 쓰지 않음).

## 3. 흰 배경 제거 (`cut_background.py`)

핵심 (회색 테두리가 생기지 않게 하는 법):
1. 테두리에서 flood fill 로 **흰색(허용 오차 40)과 이어진 영역만** 배경 → 몸 안쪽 은색·흰 부분은 지워지지 않음.
2. 배경에서 1~3px 띠: 흰색 섞임 정도(`max(255-c)/255`)를 투명도로, 거리별 최소값(1px: 0, 2px: 0.45, 3px: 0.85), 바깥 1px 은 ×0.4 로 깎음.
3. 띠의 색은 **안쪽(4px 이상) 색을 바깥으로 번진 값** 과 섞음 (1px 80%, 2px 65%, 3px 40%) → 반투명이어도 흰/회색이 비치지 않음.
4. 투명도를 4배 확대 → 블러 2.2 → 대비(0.30~0.62) → 면적 평균 축소 → 계단 없는 안티에일리어싱 외곽.

처음 버전(배경 바로 옆 1px 만 반투명)은 원본의 흰색 섞인 2~3px 띠가 불투명하게 남아 **회색 테두리가 끊겨 보이는** 문제가 있었다.

```python
# 사용: python cut_background.py <입력.png> <출력.png>
# 흰 배경 제거: 흰색 섞임만큼 투명도 → 바깥 1px 깎기 → 4배 확대 후 외곽 다듬기 → 가장자리 색을 안쪽 색으로 채움
import sys
from PIL import Image, ImageFilter
from collections import deque
src = Image.open(sys.argv[1]).convert("RGB")
W, H = src.size
px = src.load()
INF = 99

# 1) 테두리에서 이어진 흰색 = 배경
bg = [[False]*W for _ in range(H)]
q = deque([(x, y) for x in range(W) for y in (0, H-1)] + [(x, y) for y in range(H) for x in (0, W-1)])
while q:
    x, y = q.popleft()
    if bg[y][x]: continue
    c = px[x, y]
    if max(255-c[0], 255-c[1], 255-c[2]) >= 40: continue
    bg[y][x] = True
    for dx, dy in ((1,0),(-1,0),(0,1),(0,-1)):
        nx, ny = x+dx, y+dy
        if 0 <= nx < W and 0 <= ny < H and not bg[ny][nx]: q.append((nx, ny))

# 배경까지 거리 (8방향)
dist = [[0 if bg[y][x] else INF for x in range(W)] for y in range(H)]
q = deque((x, y) for y in range(H) for x in range(W) if bg[y][x])
while q:
    x, y = q.popleft()
    for dx in (-1,0,1):
        for dy in (-1,0,1):
            nx, ny = x+dx, y+dy
            if 0 <= nx < W and 0 <= ny < H and dist[ny][nx] > dist[y][x] + 1:
                dist[ny][nx] = dist[y][x] + 1; q.append((nx, ny))

# 2) 띠(거리 1~3): 흰색 섞임 → 투명도 (거리별 최소값), 바깥 1px 은 깎음
FLOOR = {1: 0.0, 2: 0.45, 3: 0.85}
alpha = [[0.0]*W for _ in range(H)]
unmul = [[None]*W for _ in range(H)]
for y in range(H):
    for x in range(W):
        d = dist[y][x]
        if d == 0: continue
        c = px[x, y]
        if d > 3: alpha[y][x] = 1.0; unmul[y][x] = c; continue
        a = max((255-ch)/255.0 for ch in c)
        a = max(FLOOR[d], min(1.0, a * 1.4))
        if d == 1: a *= 0.4
        alpha[y][x] = a
        if a > 0.02:
            unmul[y][x] = tuple(int(max(0, min(255, (ch - 255*(1-a)) / a))) for ch in c)

# 3) 안쪽(거리 4 이상) 색을 바깥으로 번지게 → 가장자리 색 오염 제거
inner = [[px[x, y] if dist[y][x] >= 4 else None for x in range(W)] for y in range(H)]
q = deque((x, y) for y in range(H) for x in range(W) if inner[y][x] is not None)
while q:
    x, y = q.popleft()
    for dx, dy in ((1,0),(-1,0),(0,1),(0,-1),(1,1),(-1,-1),(1,-1),(-1,1)):
        nx, ny = x+dx, y+dy
        if 0 <= nx < W and 0 <= ny < H and inner[ny][nx] is None:
            inner[ny][nx] = inner[y][x]; q.append((nx, ny))
MIX = {1: 0.8, 2: 0.65, 3: 0.4}   # 안쪽 색 비율
rgb = Image.new("RGB", (W, H)); rp = rgb.load()
for y in range(H):
    for x in range(W):
        d = dist[y][x]; ic = inner[y][x] or (128, 128, 128)
        if d >= 4: rp[x, y] = px[x, y]; continue
        u = unmul[y][x] or ic
        m = MIX.get(d, 1.0)
        rp[x, y] = tuple(int(ic[i]*m + u[i]*(1-m)) for i in range(3))

# 4) 외곽 다듬기: 4배 확대 → 블러 → 대비 → 면적 평균 축소
A = Image.new("L", (W, H)); ap = A.load()
for y in range(H):
    for x in range(W): ap[x, y] = int(alpha[y][x]*255)
S = 4
big = A.resize((W*S, H*S), Image.BICUBIC).filter(ImageFilter.GaussianBlur(2.2))
lo, hi = 0.30*255, 0.62*255
big = big.point(lambda v: 0 if v <= lo else 255 if v >= hi else int((v-lo)/(hi-lo)*255))
A2 = big.resize((W, H), Image.BOX)
a2 = A2.load()
for y in range(H):
    for x in range(W):
        if dist[y][x] >= 4: a2[x, y] = 255   # 안쪽은 항상 불투명

out = rgb.convert("RGBA"); out.putalpha(A2)
out.save(sys.argv[2])
```

조정 값:
- 테두리를 더 부드럽게: 블러 `2.2` ↑ / 더 선명하게: 대비 구간 `0.30~0.62` 를 좁힘.
- 배경이 흰색이 아니면 1)·2) 의 `255-c` 를 배경색과의 거리로 바꾼다.

## 4. 걷기 프레임 생성 (`make_walk.py`)

방식: 한 장을 **부위(다리 4개 + 몸통)로 잘라 프레임마다 회전·이동해 합성** → 가로 스프라이트 시트.
- 부위 영역(`body_poly`, 경계선 `y < 88`, `x < 73`)과 회전 중심(`pivots`)은 **이미지마다 다르다**. 격자를 그린 확대 미리보기(10px 칸, 4배)를 보고 정한다.
- 모션(4족 정면 걷기): 대각선 다리 짝(왼쪽 위 + 오른쪽 아래 / 오른쪽 위 + 왼쪽 아래)이 번갈아 들림. 아래 다리 6px 들림 + 바깥 6° 회전, 위 다리 4px + 5°, 몸통은 디딜 때 1.5px 내려앉고 ±1px 좌우 쏠림. 8프레임, 12fps.
- 위쪽 여백 `PAD = 8` (다리가 들릴 공간), 시트 한 칸 = 원본 폭 × (원본 높이 + 8).

이음새 문제와 해결 (중요):
| 증상 | 원인 | 해결 |
|---|---|---|
| 다리를 들면 몸통 이음새에 틈·선 | 부위 경계가 칼같이 잘리고, 소수점 이동으로 가장자리가 흐려짐 | 다리 마스크 2px 확장(`MaxFilter(5)`), 이동량 정수 반올림, 몸통 둘레 원본 픽셀을 맨 아래 깔기(`J` 레이어) |
| 다리를 들면 원래 자리에 가는 조각이 남음 (1) | 다리 마스크 확장이 옆 다리 영역까지 넘어감 | 확장한 마스크를 자기 영역(`halves`)과 곱함 |
| 다리를 들면 원래 자리에 가는 조각이 남음 (2) | `J` 레이어가 너무 넓어(15px) 위 다리 끝 원본까지 포함 | `J` 를 7px 로, 위쪽(`y < 88`)은 몸통 가로 범위(34~112)만 |

```python
# 사용: python make_walk.py <cut.png> <출력폴더> <이름>
import math, sys
from PIL import Image, ImageDraw, ImageFilter, ImageChops
cut = Image.open(sys.argv[1]).convert("RGBA")
OUT, NAME = sys.argv[2], sys.argv[3]
W, H = cut.size
PAD = 8                      # 위로 들릴 여유
FW, FH = W, H + PAD
N = 8

# --- 이미지마다 다시 정할 값 (드라군 146x196 기준) ---
body_poly = [(42,38),(104,38),(108,70),(128,90),(126,100),(108,102),(96,118),(86,124),(86,163),(60,163),(60,124),(50,118),(38,102),(20,100),(18,90),(38,70)]
halves = {
    "UL": lambda x, y: y < 88 and x < 73, "UR": lambda x, y: y < 88 and x >= 73,
    "LL": lambda x, y: y >= 88 and x < 73, "LR": lambda x, y: y >= 88 and x >= 73,
}
pivots = {"UL": (56, 56), "UR": (90, 56), "LL": (50, 104), "LR": (96, 104)}
BODY_CENTER = (73, 100)
JOINT_TOP_X = (34, 112)       # 위 다리 쪽에서 관절 채움을 허용할 가로 범위
# -----------------------------------------------------

mask_body = Image.new("L", (W, H), 0); ImageDraw.Draw(mask_body).polygon(body_poly, fill=255)

def region(fn):
    m = Image.new("L", (W, H), 0); p = m.load(); b = mask_body.load()
    for y in range(H):
        for x in range(W):
            if b[x, y] == 0 and fn(x, y): p[x, y] = 255
    return m

masks = {k: region(f) for k, f in halves.items()}
masks["B"] = mask_body
# 다리 마스크 2px 확장 (몸통 이음새 덮기), 단 다른 다리 영역으로는 넘어가지 않게
for k in halves:
    half = Image.new("L", (W, H), 0); hp = half.load()
    for y in range(H):
        for x in range(W):
            if halves[k](x, y): hp[x, y] = 255
    masks[k] = ImageChops.multiply(masks[k].filter(ImageFilter.MaxFilter(5)), half)
# 관절 채움: 몸통 둘레 3px 원본 (위 다리 끝 쪽 제외)
masks["J"] = mask_body.filter(ImageFilter.MaxFilter(7))
jp = masks["J"].load()
for y in range(H):
    for x in range(W):
        if y < 88 and not (JOINT_TOP_X[0] <= x <= JOINT_TOP_X[1]): jp[x, y] = 0

def part(name):
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    img.paste(cut, (0, 0), masks[name])
    img.putalpha(Image.composite(cut.getchannel("A"), Image.new("L", (W, H), 0), masks[name]))
    return img
parts = {k: part(k) for k in masks}

def place(canvas, img, angle, pivot, dx, dy):
    big = Image.new("RGBA", (FW, FH), (0, 0, 0, 0)); big.paste(img, (0, PAD))
    r = big.rotate(angle, resample=Image.BICUBIC, center=(pivot[0], pivot[1] + PAD), translate=(dx, dy))
    canvas.alpha_composite(r)

frames = []
for i in range(N):
    t = 2 * math.pi * i / N
    liftA = max(0.0, math.sin(t))        # 왼쪽 위 + 오른쪽 아래
    liftB = max(0.0, -math.sin(t))       # 오른쪽 위 + 왼쪽 아래
    bob = 1.5 * (1 - abs(math.sin(t)))   # 디딜 때 몸이 내려앉음
    sway = 1.0 * math.sin(t)             # 디딘 쪽으로 살짝 쏠림
    c = Image.new("RGBA", (FW, FH), (0, 0, 0, 0))
    # 그리는 순서: 관절 채움 → 위 다리 → 아래 다리 → 몸통 (몸통이 맨 위)
    place(c, parts["J"], 0, BODY_CENTER, round(sway * 0.5), round(bob))
    place(c, parts["UL"], -5 * liftA, pivots["UL"], round(sway * 0.5), round(-4 * liftA + bob))
    place(c, parts["UR"],  5 * liftB, pivots["UR"], round(sway * 0.5), round(-4 * liftB + bob))
    place(c, parts["LL"], -6 * liftB, pivots["LL"], 0, round(-6 * liftB))
    place(c, parts["LR"],  6 * liftA, pivots["LR"], 0, round(-6 * liftA))
    place(c, parts["B"], 0, BODY_CENTER, round(sway), round(bob))
    frames.append(c)

sheet = Image.new("RGBA", (FW * N, FH), (0, 0, 0, 0))
for i, f in enumerate(frames): sheet.paste(f, (i * FW, 0))
sheet.save(f"{OUT}/{NAME}_Walk.png")
base = Image.new("RGBA", (FW, FH), (0, 0, 0, 0)); base.paste(cut, (0, PAD)); base.save(f"{OUT}/{NAME}.png")
print(FW, FH, N)
```

- PIL `rotate` 의 각도는 양수 = 반시계. 회전 중심 아래쪽(발)을 바깥으로 보내려면 왼쪽 다리는 음수(시계), 오른쪽 다리는 양수.
- 검사: 어두운·밝은·초록 배경 위에 8프레임을 모두 2~3배 확대해서 이음새·조각·테두리 띠를 눈으로 확인한다.

## 5. Unity 반영 (MCP `execute_code`, CodeDom = C# 6 → 전체 타입 이름 사용)

```csharp
// 1) 임포트 + 슬라이스 (Sprite Multiple, PPU 100, 바닥 중앙 피벗)
UnityEditor.AssetDatabase.Refresh();
const int N = 8, FW = 146, FH = 204;                       // 시트 칸 크기
string dir = "Assets/Art/<Name>/", sheetPath = dir + "<Name>_Walk.png";
var ti = (UnityEditor.TextureImporter)UnityEditor.AssetImporter.GetAtPath(sheetPath);
ti.textureType = UnityEditor.TextureImporterType.Sprite;
ti.spriteImportMode = UnityEditor.SpriteImportMode.Multiple;
ti.spritePixelsPerUnit = 100; ti.mipmapEnabled = false; ti.alphaIsTransparency = true;
ti.textureCompression = UnityEditor.TextureImporterCompression.Uncompressed;
var metas = new UnityEditor.SpriteMetaData[N];
for (int i = 0; i < N; i++) { var m = new UnityEditor.SpriteMetaData(); m.name = "<Name>_Walk_" + i; m.rect = new Rect(i * FW, 0, FW, FH); m.alignment = (int)SpriteAlignment.BottomCenter; m.pivot = new Vector2(0.5f, 0f); metas[i] = m; }
#pragma warning disable 618
ti.spritesheet = metas;          // 2D Sprite 패키지 없이 슬라이스하는 방법 (obsolete 경고만 남)
#pragma warning restore 618
ti.SaveAndReimport();

// 2) 클립 (12fps, 반복) + Animator Controller
var list = new System.Collections.Generic.List<Sprite>();
foreach (var o in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(sheetPath)) { var sp = o as Sprite; if (sp != null) list.Add(sp); }
list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
var clip = new AnimationClip(); clip.frameRate = 12;
var binding = UnityEditor.EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
var keys = new UnityEditor.ObjectReferenceKeyframe[list.Count + 1];   // 마지막 키 = 첫 프레임 (반복용)
for (int i = 0; i <= list.Count; i++) { keys[i].time = i / 12f; keys[i].value = list[i % list.Count]; }
UnityEditor.AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);
var s = UnityEditor.AnimationUtility.GetAnimationClipSettings(clip); s.loopTime = true; UnityEditor.AnimationUtility.SetAnimationClipSettings(clip, s);
UnityEditor.AssetDatabase.CreateAsset(clip, dir + "<Name>_Walk.anim");
var ctrl = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPathWithClip(dir + "<Name>.controller", clip);
UnityEditor.AssetDatabase.SaveAssets();

// 3) 씬 배치: 현재 열린 씬에 저장 안 한 변경이 있으면 OpenScene(Single) 이 버리므로 먼저 확인할 것
var go = new GameObject("<Name>");
go.AddComponent<SpriteRenderer>().sprite = list[0];
go.AddComponent<Animator>().runtimeAnimatorController = ctrl;
```

- PNG 만 다시 만들었을 때(크기·칸 수 동일): `AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate)` 만 하면 슬라이스·클립이 그대로 유지된다.
- 새로 만든 파일이 Unity 에 안 잡히면 `refresh_unity` 를 `mode: force, scope: all` 로 다시 호출.

## 6. 정리 체크리스트 (테스트 후 지울 때)
- `Assets/Art/<Name>/` 폴더 (`AssetDatabase.DeleteAsset` → .meta 함께 삭제)
- 테스트 씬, 원본 영상
- `Project_Structure.md` 의 폴더 구조 줄·변경 이력
- scratchpad 작업 파일, `python -m pip uninstall -y imageio-ffmpeg`
