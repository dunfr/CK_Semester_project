# 교수님 1:1 상담 작업 기록 (2026-12-08): APV · 라이트 프로브

상담 중에 Unity에서 바꾼 내용을 그대로 보관한 브랜치입니다.
분기 기준은 `feat/Prototype-demo-new-background`의 `6bd4b2c1`입니다.
아래 내용은 git diff와 열린 에디터를 직접 조사해서 정리했습니다. 교수님이 하신 말씀 자체는 들어 있지 않으니, 기억나는 내용은 맨 아래 메모 칸에 적어 두세요.

## 한 줄 요약

**실시간 램프 128개를 Baked로 바꾸고, 그 빛을 라이트맵이 아니라 APV(Adaptive Probe Volume)에 구웠습니다.**
배경을 포함한 모든 렌더러가 프로브에서 빛을 받습니다. 그래서 실시간 램프의 그림자 맵 비용(프레임의 55–75%)이 사라졌습니다.
캐릭터용 Directional Light만 Mixed 방식으로 실시간 직접광을 계속 냅니다.

## 1. 파이프라인 설정 (`Settings/PC_RPAsset.asset`)

| 항목 | 이전 | 이후 | 의미 |
|---|---|---|---|
| Light Probe System | Light Probe Groups (0) | **Adaptive Probe Volumes (1)** | URP가 APV를 쓰도록 전환 |
| Additional Lights Shadowmap Resolution | 4096 | 8192 | 추가 조명의 그림자 아틀라스 크기 (상담 중에 바꿨는지 불확실) |
| Shadow Depth Bias | 1 | 0.1 | 그림자 떠 보임(피터 패닝)이 줄어듦 |

## 2. 라이팅 설정 (`TutorialDummyModelingDemo Lighting.lighting`)

| 항목 | 이전 | 이후 |
|---|---|---|
| Baked Global Illumination | 꺼짐 | **켜짐** |
| Lightmap Resolution | 24 | 10 |
| Directional Mode | Directional | Non-Directional |

- 현재 값: Progressive GPU, Mixed Lighting = Baked Indirect, Bounces 4, Direct/Indirect/Env 샘플 64/512/64입니다.
- 모든 렌더러가 Receive GI = Light Probes라서 **실제로 구워진 라이트맵은 0장**입니다. 해상도 10은 지금 쓰이지 않습니다.
- Environment: Skybox, 강도 0 (변경 없음)

## 3. APV (새로 추가)

**씬 오브젝트 `Adaptive Probe Volume`**
- Mode **Global**: 맵 전체를 덮습니다 (크기 877 × 153 × 290, 중심 -203.9 / 68.9 / -152.9).
- 세분화 단계는 덮어쓰지 않고 Baking Set 값을 그대로 씁니다.

**`TutorialDummyModelingDemo Baking Set.asset`**

| 설정 | 값 | 설명 |
|---|---|---|
| Min Distance Between Probes | 1 m | 벽·바닥 근처의 가장 촘촘한 간격 |
| Simplification Levels | 3 | 빈 공간 쪽 최대 간격은 1 × 3³ = 27 m |
| Min Renderer Volume Size | 0.1 | 이보다 작은 물체는 프로브 배치에 반영하지 않음 |
| Virtual Offset | 켜짐 | 벽 속에 박힌 프로브를 밖으로 밀어내서 빛샘 방지 |
| Dilation | 거리 1, 유효성 0.25, 1회 | 무효 프로브를 주변 값으로 채움 |
| Sky Occlusion | 꺼짐 | |
| Probe Occlusion (Shadowmask 대용) | 꺼짐 | |
| Lighting Scenario | Default 하나 | |
| Rendering Layers 마스크 | 안 씀 | |

**구워진 데이터** (`Scenes/TutorialDummyModelingDemo/`, 합계 약 86 MB)
- `…Baking Set-Default.CellData.bytes` 21 MB, `…CellOptionalData.bytes` 21 MB
- `…Baking Set.CellSupportData.bytes` 42 MB (디버그·재굽기용 데이터, 게임 실행에는 필요 없음)
- `…CellSharedData.bytes` 1.3 MB, `…CellBricksData.bytes` 0.3 MB
- `LightingData.asset` 0.5 MB. 씬의 Lighting Data Asset이 비어 있던 것이 이 파일로 연결됐습니다.

## 4. 조명

| 대상 | 변경 |
|---|---|
| 포인트 램프 128개 | Mode **Realtime → Baked**, Indirect Multiplier **0.5(118개)/1(9개) → 3**, 색 **틴트 → 흰색**(127개), 그림자 Soft 유지. 12개는 Hard → Soft |
| 포인트 램프 1개 | Baked, 그림자 없음 |
| `Directional Light` | **Mixed**, 강도 0.3. Mixed가 Baked Indirect라서 직접광은 실시간(캐릭터용), 반사광만 프로브에 구움 |
| 렌더 설정의 Sun 슬롯 | `실외 태양광` → 비어 있음 |
| 삭제 | `실외 태양광` (Directional, 1.5), `Spot Light (1)` (Spot, 150, 범위 26.5) |
| 꺼진 채 그대로 | 배틀존 임시 주광/보조광/바닥광 (Realtime), 포인트 2개, 스팟 1개 |

Baked 조명은 직접광과 간접광이 모두 프로브(최소 1 m 간격)에만 들어갑니다. 그래서 다음과 같이 달라집니다.
- 장점: 실시간 그림자 맵을 다시 그리지 않으니 GPU 비용이 크게 줄어듭니다.
- 대신: 램프의 날카로운 그림자 경계와 하이라이트(스펙큘러)가 사라지고 빛이 부드럽게 번집니다. 반사광은 리플렉션 프로브에서만 나옵니다.
- 오늘 오전에 만든 램프 그림자 그룹(Rendering Layer 8–24, `Lamp Shadow G01–G16` 레이어)과 `LampShadowResolution.cs`는 Realtime 램프용이라서 지금은 효과가 없습니다. 함께 저장만 해 뒀습니다.

## 5. 렌더러 (배경 전체)

| 항목 | 이전 | 이후 | 개수 |
|---|---|---|---|
| Static 플래그 | 86 / 64 / 0 | **Everything** (Contribute GI 포함) | 씬 410개 + 프리팹 오버라이드 862개 |
| Receive GI | Lightmaps | **Light Probes** | 씬 270개 + 프리팹 오버라이드 1839개 |
| Light Probes 사용 | Off | Blend Probes | 씬 12개 + 오버라이드 7개 |
| Rendering Layer Mask | 1 | 257 등 | 오늘 오전 램프 그림자 그룹 작업분 (상담과 별개) |

현재 MeshRenderer 5068개 중 Contribute GI가 켜진 5067개가 모두 프로브에서 빛을 받습니다.
씬 파일 diff가 큰 이유는 대부분 이 프리팹 오버라이드(약 3900개 항목)입니다.

## 6. 확인용 오브젝트

- **`Reflection Probe`**: Baked, 해상도 128, 박스 35.5 × 10 × 9.4, 위치 -330.9 / 31.5 / -89.1. 구운 결과는 `ReflectionProbe-0.exr`입니다.
- **`Capsule`** (-343.5 / 30.9 / -90.2): 새 재질 `Scenes/Test.mat`을 씁니다. 움직이는 물체(캐릭터)가 프로브 빛을 어떻게 받는지 보는 시험용으로 보입니다.

## 7. 재질

| 재질 | 변경 |
|---|---|
| 모델러 `mod texture_01` | Smoothness 0.475 → 1, 색 하늘빛 회색 → 회색 0.42 |
| 모델러 `mod texture_02` | Smoothness 0.5 → 1 |
| 모델러 `mod texture_03 1` | Smoothness 0.814 → 1, 색 하늘빛 → 흰색 0.94 |
| `M_TempInteract_Cyan` | Double Sided GI 켜짐 → 꺼짐 |

모델러 재질 3개는 상담 중 시험값으로 보입니다. 그대로 쓸지는 모델러와 정해야 합니다.

## 8. 상담과 관계없이 함께 저장된 것

- TextMeshPro 폰트 SDF 7개: 플레이 중 동적 아틀라스에 글자가 추가돼서 바뀐 것입니다 (내용 변경 없음).
- `DynamicObjectBloomProfile.asset`: 줄바꿈만 바뀌었습니다.
- `ProjectSettings/TagManager.asset`: 렌더링 레이어 이름 `Lamp Shadow All`, `G01–G16` (오늘 오전 작업분)

## 9. 다음에 판단할 것

1. **램프를 Baked로 둘지**: 성능은 확실히 좋아지지만 램프 주변의 선명한 빛 경계가 사라집니다. "명암이 선명할수록 예쁘다"는 기존 방향과 부딪힐 수 있습니다.
2. **램프 색**: 127개가 흰색이 됐습니다. 의도한 변경인지 확인이 필요합니다.
3. **CellSupportData (42 MB)**: 게임 실행에는 필요 없습니다. Baking Set에서 지원 데이터 저장을 끄면 저장소 용량이 줄어듭니다.
4. **빛샘**: 최소 간격 1 m보다 얇은 벽에서는 옆방 빛이 새어 들어올 수 있습니다. 필요하면 Rendering Layers 마스크나 Probe Adjustment Volume으로 막습니다.
5. 플레이 모드와 빌드에서는 아직 확인하지 않았습니다.

## 교수님 피드백 메모 (직접 작성)

- 
