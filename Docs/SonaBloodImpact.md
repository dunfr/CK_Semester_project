# 소나 혈액 이펙트 사용 및 검증 기록

## 편집과 저장

1. Unity의 **CK → 소나 이펙트 에디터 → 작업 씬 열기 → Timeline 창 연결**을 이용한다. 기존 슬래쉬 구간은 30fps의 14~52프레임이며 18, 24, 41프레임에 혈액을 분출한다. 25, 28, 44, 47프레임에서 비교하기 좋다.
2. 이펙트 목록 아래 **혈액 파티클 · 레이어 및 재질**을 펼친다. 이펙트 이름을 선택하고 전체 크기, 방향, 생성량과 혈액 재생 배속을 조절한다. 크기는 로컬 배율이다. 소나 인스턴스의 약 0.398은 부모의 약 2.51배를 상쇄한다. 배속을 바꾸면 분출 시점도 함께 바뀐다.
3. 레이어별로 수량, 크기, 수명, 속도, 중력 범위, 분출 반각, 공기저항을 조절한다. 생성량은 한 번의 분출 기준이며 레이어에 속한 모든 버스트에 반영된다. 전체 수량은 기존 비율로 나눈다. 레이어 수량을 모두 0으로 만들었다면 레이어 하나의 수량을 먼저 올린다.
4. **이동 거리**는 속도 배율 커브를 바꾼다. 실제 거리는 수명, 중력, 공기저항의 영향도 받는다. **액체 늘어남**은 Custom1.x, **생성 · 소멸 크기**는 Size over Lifetime, **수명별 색상 · 투명도**는 Color over Lifetime에 대응한다. 커브의 가로축은 정규화된 입자 수명이다. 분출 프레임은 **레이어 선택 · 전체 모듈 보기 → Emission → Bursts**에서 바꾼다.
5. **색상 · 형태 · 광택**에서 레이어 재질을 수정한다. 같은 재질을 참조하는 소나와 독립 프리팹에 함께 반영된다. 기존 재생 버튼으로 처음부터 확인한다. 월드 파티클은 타임라인을 건너뛰어 탐색하면 이전 방출 지점이 달라질 수 있다.
6. 기존 저장 버튼으로 씬과 혈액 재질을 저장한다. 씬의 파티클 조정은 해당 씬에만 저장된다. 게임용 기본값은 BloodImpact.prefab의 모듈에서 수정한다. 별도 변형은 기존 프리팹 저장 기능을 사용한다. 소나용 마지막 분출은 클립 종료에 맞춰 수명 범위가 짧아지도록 프리팹에 커브를 적용했다. 기본 수명 범위 변경 시 이 커브도 비례해 변한다.

## 기본값

| 레이어 | 한 번의 수량 | 초 | 시작 속도 | 시작 크기 | 중력 배율 | 저항 |
|---|---:|---|---|---|---|---:|
| LargeDroplets | 10 | 0.55~0.82 | 2~4 | 0.095~0.155 | 1.2~1.6 | 1.15 |
| MediumDroplets | 13 | 0.35~0.62 | 3~6 | 0.05~0.093 | 0.8~1.2 | 2.1 |
| MicroSplatter | 16 | 0.20~0.38 | 5~8 | 0.018~0.04 | 0.4~0.8 | 5.4 |
| LiquidStreak | 4 | 0.15~0.28 | 4~7 | 0.058~0.10 | 0.6~1.0 | 2.8 |

독립 피격 프리팹의 큰 방울은 10/43개로 약 23.3%다. 입자별 수명이 달라 화면에 남는 비율은 변한다. 첫 10%에서 커지고 14% 근처에서 가장 늘어나며 52% 무렵 둥글어진다. 76%부터 크기가 감소하고 80%부터 투명해진다.

## 재질

공유 슬래쉬 셰이더를 수정하지 않고 프로젝트의 URP HLSL 방식을 유지했다. 반전된 소켓 축에서 납작해지는 현상을 막기 위해 월드 중심점과 모서리 거리로 카메라 정면을 보는 사각형을 재구성하고 화면 속도 방향으로 마스크를 회전한다. 이 정점 처리와 스트림 배치를 명시적으로 관리하려고 Shader Graph 대신 전용 코드를 사용했다. 스트림 순서는 Position, Color, UV, AgePercent, Speed, StableRandomXYZ, Custom1X, Velocity, Center다. 변경 시 셰이더 입력도 함께 수정한다. 외부 텍스처 없이 알파 블렌딩을 사용한다.

| Inspector 항목 | 효과 |
|---|---|
| ShadowColor · BaseColor | 밀도 높은 중심 #4A0F14와 기본색 #7A1018 |
| SecondaryColor · HighlightColor | 밝은 면 #A51420과 광택 주변부 #C9222A |
| WetHighlightColor | 작은 반사점 #ED7777 |
| HighlightIntensity · HighlightSize · HighlightOffset | 광택 강도, 크기, 방울 내부 위치 XY |
| EmissiveIntensity · Opacity | 반사점 발광과 전체 불투명도. 기본 발광은 0 |
| DropletRoundness · DropletAspectRatio | 대칭에 가까운 정도와 세로 비율 |
| ShapeDistortion · DistortionFrequency | 입자마다 다른 외곽 변형의 폭과 빈도 |
| EdgeSoftness · ColorVariation | 경계 흐림과 입자별 밝기 편차 |
| TailLength · TailThickness | 짧은 액체 꼬리 길이와 굵기 |
| Stretch · Speed at full stretch | 늘어남 강도와 최대 강도에 도달하는 이동 속도 |
| Surface mark | 바닥용 쿼드의 표면 방향 유지. 얼룩 재질만 활성화 |

## 런타임

BloodImpactPool.prefab을 풀 소유자로 하나 배치하고 기존 SonaSlashPool 컴포넌트를 참조한다. 초기 용량은 4다. 필요한 동시 피격 수에 맞춰 capacity를 설정한다. 풀은 필요할 때 생성하고 보관 한도를 넘은 반환분은 파괴한다. 위치는 월드 좌표이며 방향이 0이면 회전의 로컬 +Z를 사용한다.

~~~csharp
using CK.SemesterProject.Prototype;
using UnityEngine;

// pool은 BloodImpactPool 프리팹의 SonaSlashPool 참조
ParticleSystem effect = pool.PlayAt(hitPoint, hitRotation, hitDirection, 1.2f, Color.white);
// 중간 취소가 필요할 때만 아래 메서드를 호출한다.
// pool.Recall(effect);
~~~

정상 종료 시 모든 하위 시스템의 IsAlive를 검사한다. 반환 시 StopEmittingAndClear, 렌더러 속성 블록 해제, 위치·회전·배율 초기화를 수행한다. 색은 MaterialPropertyBlock으로 곱한다. 반환된 참조를 다음 피격까지 보관해 다시 회수하지 않는다. 직접 공유 재질이나 개별 모듈을 변경하는 방식은 풀 API의 초기화 범위에 포함되지 않는다. 소켓을 따라가는 기존 Play(socket)도 유지했다.

**바닥 얼룩**은 기본적으로 꺼져 있다. 편집 창에서 켜면 큰 입자의 월드 충돌을 이용한다. 독립 피격은 LargeDroplets의 Collision 모듈을 켠다. 3D Collider와 충돌 메시지가 필요하다. BloodSurface가 위쪽을 향하는 표면에 법선 방향으로 쿼드를 놓는다. 크기, 수명, 투명도는 바닥 얼룩 레이어에서 바꾼다. 별도 오브젝트 없이 같은 풀 인스턴스에 딸려간다. 플레이 모드 충돌 콜백을 사용하므로 편집 모드의 정지 프레임에서는 얼룩이 생성되지 않는다. 타임라인 종료 시에는 이펙트 전체가 꺼지므로 긴 얼룩은 독립 풀로 재생한다.

## 변경 파일

모든 경로는 Assets/CK_Semester_Project 기준이다. 새 Unity 에셋의 .meta도 함께 유지한다.

- Editor/SonaVfx/SonaVfxEditorWindow.cs 수정, SonaVfxEditorWindow.Blood.cs 추가. 기존 창의 접이식 편집 영역, 저장, Undo 연동
- Prototype/Sandbox/SonaVfx/Effects 아래 Sona_ViscousSlash.prefab 수정. 기존 Swing Spray를 중첩 BloodImpact로 교체했다. 낫에 붙는 막과 방울은 비활성 상태를 유지했다.
- 같은 폴더에서 SonaSlashPool.cs 확장, BloodImpact.prefab, BloodImpactPool.prefab, BloodSurface.cs, ProceduralBlood.shader 추가
- M_Blood_LargeDroplets.mat, M_Blood_MediumDroplets.mat, M_Blood_MicroSplatter.mat, M_Blood_LiquidStreak.mat, M_Blood_Surface.mat 추가
- 원본 캐릭터, 기존 ViscousSlash 셰이더, 전투 로직, 작업 씬과 타임라인 파일은 변경하지 않았다.

## 확인 결과와 범위

- Unity 6000.3.23f1에서 소나 편집 창의 재생을 실행했다. 타임라인 미리보기에서 큰 방울이 여러 번 생성됐다. 같은 카메라와 배경으로 기존 및 개선 후 44프레임을 캡처하고 최종 13~53프레임을 30fps로 평가했다. 53프레임에 모든 시스템이 0개였다.
- 독립 프리팹을 고정 시드로 확인했다. 한 큰 입자의 수평 속도는 2.45에서 2.20으로 줄고 아래 방향 속도는 0.89에서 7.13으로 증가했다. 0.8초에는 마지막 큰 방울 크기가 약 0.0006이었고 1초에는 0개였다.
- 플레이 모드에서 두 인스턴스를 동시 재생했다. 한 인스턴스는 40회 강제 회수 및 재사용했고 반환 직후 잔여 입자는 0개였다. 다음 재생에서 이전 녹색 틴트가 제거되고 위치, 회전, 배율이 새 값으로 적용됐다. 바닥 방향으로 재생한 인스턴스에서 얼룩 최대 10개를 확인했고 두 인스턴스 모두 자연 반환됐다.
- 컴파일과 에디터 재생, 입자 수와 렌더 결과를 확인했다. 각 UI 필드의 수동 조작 및 저장 후 재실행, 대상 기기 GPU 부하와 대량 피격 메모리 프로파일링은 별도 검증하지 않았다. 실제 전투 이벤트에 자동 연결하지 않았다.
