# 사운드 제작 목록

현재 오디오는 발소리 4개뿐이다. 아래는 코드·씬에서 소리가 필요한 지점을 모은 목록이다.

- **우선**: P1 = 데모에 꼭 필요, P2 = 있으면 좋음.
- **변형**: 같은 소리를 몇 개 만들어 무작위 재생할지. Unity에서 피치 ±5~10% 랜덤을 함께 준다.
- **소스**: `Lib` = Sonniss GDC 번들·Kenney(CC0)에서 찾기, `AI` = Stable Audio Open 로컬 생성(같은 프롬프트로 10개 이상 뽑아서 고르기), `Lib+AI` = 라이브러리 소리 위에 AI 소리를 레이어링.
- **프롬프트**: Stable Audio Open은 영어 프롬프트가 잘 먹는다. 끝에 `, high quality, stereo, no music`을 붙이면 효과음이 깔끔해진다(BGM 제외).
- **재생 연결**: `Scripts/Audio/GameAudioSource`(Bgm/Sfx 채널), UI는 `Scripts/UI/Animation/UIAnimationSound.Play`.
- **파일명**: 오디오 자산은 네이밍 규칙 원본에 정의되어 있지 않다. 아래 ID는 작업용이고, 파일명은 팀에서 정한다.

톤 기준: SF 연구 시설 잠입 + 애니메이션풍 검술 액션 + 벚꽃·마법진 연출 + "기억(잔상·각인·망각)" 테마.

## BGM·환경음

| ID | 용도 | 트리거 | 우선 | 길이 | 소스 | 프롬프트 |
|---|---|---|---|---|---|---|
| BGM-01 | 타이틀·메인 메뉴 | `Main.unity`, `MainUI` | P1 | 60~90초 루프 | AI/음악 서비스 | melancholic anime game title theme, soft piano and airy synth pads, gentle strings, nostalgic, 90 BPM, loopable |
| BGM-02 | 필드 탐색(시설 잠입) | 튜토리얼 맵 기본 | P1 | 60~90초 루프 | AI/음악 서비스 | stealth exploration music, sci-fi research facility, low pulsing synth bass, sparse electronic ticks, tense but calm, 100 BPM, loopable |
| BGM-03 | 일반 전투 | 전투 진입~종료 | P1 | 60~90초 루프 | AI/음악 서비스 | anime turn-based battle music, driving drums, electric guitar and orchestral strings, energetic, 150 BPM, loopable |
| BGM-04 | 보스전(소나) | `BossBattleTrigger` | P1 | 90~120초 루프 | AI/음악 서비스 | epic anime boss battle theme, choir, heavy drums, dramatic strings, dark synth, intense, 160 BPM, loopable |
| BGM-05 | 승리 징글 | 전투 승리 | P1 | 3~5초 | AI | short victory fanfare jingle, bright brass and chime, anime game |
| BGM-06 | 패배 징글 | 전투 패배 | P2 | 3~5초 | AI | short defeat stinger, descending piano notes, sad, soft reverb |
| BGM-07 | 발각 긴장 레이어 | 경비 추적 시작 | P2 | 30초 루프 | AI | tense chase music layer, fast ticking percussion, rising synth, alarm feeling, loopable |
| AMB-01 | 시설 실내 환경음 | 맵 전체 | P1 | 30~60초 루프 | Lib | sci-fi facility ambience, low air conditioning hum, distant machinery, subtle electrical buzz, loopable |
| AMB-02 | 덕트 내부 | 덕트 구간 | P2 | 30초 루프 | Lib+AI | inside metal air duct ambience, hollow airflow, faint metallic creaks, loopable |
| AMB-03 | 넓은 홀 | 홀 구간 | P2 | 30초 루프 | Lib | large empty hall ambience, long reverb, distant footsteps echo, low drone, loopable |
| AMB-04 | 전투 아레나 | `BattleArenaAtmosphere` | P2 | 30초 루프 | AI | ethereal battle arena ambience, soft magical shimmer, low wind, floating particles, loopable |

### 적용된 BGM·환경음

재생: `Prototype/Scripts/Tutorial/TutorialMusicPlayer`(튜토리얼 씬 전투 컨트롤러 오브젝트). 필드 ↔ 전투·보스전은 교차 페이드, 전투가 끝나면 바로 필드 BGM으로 돌아간다(승리 징글은 분위기와 맞지 않아 뺌). 파일은 `Assets/CK_Semester_Project/Audio/`.

| ID | 파일 | 곡 | 작가 | 라이선스 | 출처 |
|---|---|---|---|---|---|
| BGM-02 | `BGM/bgm_field_eyes_in_the_shadows.wav` | Eyes in the Shadows (loop) | Tsorthan Grove | CC0 | https://opengameart.org/content/eyes-in-the-shadows |
| BGM-03 | `BGM/bgm_battle_determined_pursuit.wav` | Determined Pursuit (Epic Orchestra Loop) | Emma_MA | CC0 | https://opengameart.org/content/determined-pursuit-epic-orchestra-loop |
| BGM-04 | `BGM/bgm_boss_colossus.wav` | Colossal Boss Battle Theme (Blackmoor Colossus Loop) | Matthew Pablo (http://www.matthewpablo.com) | CC-BY 3.0 (크레딧 표기 필수) | https://opengameart.org/content/colossal-boss-battle-theme |

CC0는 표기 의무가 없지만 크레딧에 작가명을 넣는다. CC-BY 곡(BGM-04)은 게임 크레딧에 곡명·작가를 반드시 넣는다. BGM-01(타이틀)은 보류. AI 환경음(AMB-01)은 지직거림·웅웅거림이 거슬려 뺐다. 필드 곡은 저음 펄스뿐인 Espionage에서, 전투 곡은 분위기가 맞지 않던 록풍 Determination에서 교체했다(필드 곡은 +4dB 맞춤). 보스 곡은 칩튠풍 Epic Boss Battle에서 교체했고, 루프 이음매 틱을 없애려고 끝 10ms를 보정했다. 시작 연출(영상~캡슐 탈출) 중에는 BGM이 나오지 않는다.

### 적용된 효과음

재생: 레벨 오브젝트는 `Scripts/Audio/GameSfx.Play`(2D, 효과음 음량 설정 적용), 시작 연출은 `TutorialStartSequence` 사운드 칸, UI 패널은 각 프리셋(`Animations/UI/*Panel.controller`)의 열기·닫기 `_sound`. 파일은 `Assets/CK_Semester_Project/Audio/SFX/`. 모두 OpenGameArt CC0.

| ID | 파일 | 연결 위치 | 원본 파일 | 팩 | 작가 |
|---|---|---|---|---|---|
| START-ALARM | `Level/sfx_capsule_alarm.ogg` | `TutorialStartSequence._alarmLoopSound` | alarm_0.ogg | Short alarm | yd |
| START-GAS | `Level/sfx_capsule_gas.wav` | `TutorialStartSequence._gasSound` | steam hisses - Marker #1.wav | Steam release sounds | bart |
| START-MALF | `Level/sfx_capsule_malfunction.wav` | `TutorialStartSequence._malfunctionSound` | crackleelectricityloop.wav | Electricity Game Sound Pack | faxcorp |
| START-LID | `Level/sfx_capsule_lid_burst.ogg` | `TutorialStartSequence._lidBurstSound` | slam_01.ogg | 100 CC0 SFX | rubberduck |
| START-LAND | `Player/sfx_player_land.wav` | `TutorialStartSequence._landSound` | jumpland.wav | Jump Landing Sound | qubodup |
| UI-04 | `UI/sfx_ui_panel_open.ogg` | 메뉴·설정·팀 패널 프리셋 열기 | maximize_003.ogg | Interface Sounds | Kenney |
| UI-05 | `UI/sfx_ui_panel_close.ogg` | 메뉴·설정·팀 패널 프리셋 닫기 | minimize_003.ogg | Interface Sounds | Kenney |
| FLD-02 | `Player/sfx_player_run_step.ogg` | `PlayerWalkSound._runClips` | steps_platform.ogg | Platformer Sounds: Terminal, Interaction, Door, Shots, Bang and Footsteps | yd |
| AMB-OUT | `Ambience/amb_outdoor_wind.ogg` | 미연결(바깥 필드 구역 필요) | Wind.ogg | Wind | IgnasD |
| LVL-05 | `Level/sfx_cardkey_eject.ogg` | `CardKeyDesk._raiseSound`, `CardKeyDispenser._ejectSound` | machine_02.ogg | 100 CC0 SFX | rubberduck |
| LVL-06 | `Level/sfx_cardkey_acquire.mp3` | `CardKeyDesk`·`CardKeyDispenser._acquiredSound` | powerUp2.mp3 | 63 Digital sound effects | Kenney |
| LVL-07 | `Level/sfx_cardkey_accept.ogg` | `CardKeyDoor._acceptedSound` | beep_01.ogg | 50 CC0 Sci-Fi SFX | rubberduck |
| LVL-08 | `Level/sfx_cardkey_denied.ogg` | `CardKeyDoor._deniedSound` | error_006.ogg | Interface Sounds | Kenney |
| LVL-13 | `Level/sfx_elevator_arrive.ogg` | `ElevatorRide._arrivalSound` | elevatording_0.ogg | Elevator ding | fvcalderan |
| LVL-14 | `Level/sfx_duct_bang.ogg` | `DuctNoiseEvent._noiseSound` | metal_03.ogg | 100 CC0 SFX | rubberduck |
| LVL-15 | `Level/sfx_duct_creak.ogg` | `DuctCollapse._creakSound`(하강 시작) | creak1.ogg | 50 RPG sound effects | Kenney |
| LVL-16 | `Level/sfx_duct_collapse.ogg` | `DuctCollapse._collapseSound`(바닥 도달) | bfh1_metal_falling_02.ogg | 75 CC0 breaking / falling / hit sfx | rubberduck |
| LVL-18 | `Level/sfx_wind_blast.ogg` | `WindBlastSequence._windSound` | Wind2.ogg | Wind | IgnasD |
| LVL-19 | `Level/sfx_terminal_press.ogg` | `WindPuzzleTerminal._pressSound` | click_002.ogg | Interface Sounds | Kenney |
| LVL-20 | `Level/sfx_puzzle_solved.ogg` | `WindPuzzleTerminal._solvedSound` | confirmation_004.ogg | Interface Sounds | Kenney |

고르지 않은 항목(AMB-01 시설 환경음, ENM-01 발각, BTL-01·02 전투 전환, BTL-05 록온, BTL-06 메모리 투자)은 사용하지 않음. 나머지 33개 항목은 Stable Audio Open 생성 후보에서 고르는 중.

## 필드 플레이어

| ID | 용도 | 트리거 | 우선 | 변형 | 소스 | 프롬프트 |
|---|---|---|---|---|---|---|
| FLD-01 | 걷기 발소리 | `PlayerWalkSound` | 있음 | 4 | - | 기존 파일 사용 |
| FLD-02 | 달리기 발소리 | `PlayerRunState` | P1 | 4 | Lib | fast running footsteps on metal floor, light boots, single step |
| FLD-03 | 점프 | `PlayerJumpState` | P2 | 2 | Lib | light jump cloth rustle and boot push off, short |
| FLD-04 | 착지 | `PlayerGroundedState` | P2 | 2 | Lib | boots landing on metal floor, light thud, short |
| FLD-05 | 낙하 복귀 | `FallRecovery` | P2 | 1 | AI | quick magical rewind whoosh, reversed shimmer, short |

## 레벨 오브젝트

| ID | 용도 | 트리거 | 우선 | 변형 | 소스 | 프롬프트 |
|---|---|---|---|---|---|---|
| LVL-01 | 콘솔 버튼 | `TutorialStartSequence` | P1 | 1 | Lib | sci-fi console button press, soft electronic beep |
| LVL-02 | 프레스 하강 | `TutorialStartSequence` | P1 | 1 | Lib+AI | heavy hydraulic press descending, mechanical grinding, deep motor |
| LVL-03 | 프레스 급정지 | `TutorialStartSequence` | P1 | 1 | Lib | heavy machine sudden stop, hydraulic hiss and metal clunk |
| LVL-04 | 경고 캡슐 적색 점등 | `TutorialStartSequence` | P2 | 1 | Lib | sci-fi warning alarm beep, two tones, short |
| LVL-05 | 카드키 상승 | `CardKeyDispenser` | P1 | 1 | AI | small mechanical platform rising, servo whir, short |
| LVL-06 | 카드키 획득 | `CardKeyDesk` | P1 | 1 | AI | item pickup chime, digital sparkle, short |
| LVL-07 | 카드키 인증 성공 | `CardKeyDoor` | P1 | 1 | Lib | keycard accepted beep, positive two-tone chirp |
| LVL-08 | 카드키 없음·인증 실패 | `CardKeyDoor` | P1 | 1 | Lib | access denied buzzer, short low electronic buzz |
| LVL-09 | 자동문 열림 | `LevelDoor` | P1 | 2 | Lib | sci-fi sliding door opening, pneumatic hiss, smooth |
| LVL-10 | 자동문 닫힘 | `LevelDoor` | P1 | 2 | Lib | sci-fi sliding door closing, pneumatic hiss, soft thud |
| LVL-11 | 엘리베이터 출발 | `ElevatorRide` | P1 | 1 | Lib | elevator start, motor spin up, slight jolt |
| LVL-12 | 엘리베이터 이동 | `ElevatorRide` (7초) | P1 | 루프 | Lib | elevator moving loop, steady motor hum, cable rattle, loopable |
| LVL-13 | 엘리베이터 도착 | `ElevatorRide` | P1 | 1 | Lib | elevator arrival ding and stop clunk |
| LVL-14 | 덕트 파손음(소음 이벤트) | `DuctNoiseEvent` | P1 | 2 | Lib | loud metal duct bang, sheet metal dent, echo |
| LVL-15 | 덕트 삐걱임(붕괴 전 0.8초) | `DuctCollapse` | P1 | 1 | Lib | metal creaking and bending under weight, stressed sheet metal |
| LVL-16 | 덕트 붕괴 | `DuctCollapse` | P1 | 1 | Lib+AI | metal air duct collapsing, sheet metal tearing, debris falling |
| LVL-17 | 파편 착지 | `DuctCollapse` | P2 | 3 | Lib | small metal debris hitting concrete floor |
| LVL-18 | 바람 퍼즐 분사 | `WindBlastSequence` | P1 | 2 | Lib+AI | strong wind blast from vent, air rush whoosh |
| LVL-19 | 바람 퍼즐 터미널 조작 | `WindPuzzleTerminal` | P1 | 2 | Lib | sci-fi terminal key press, soft digital click |
| LVL-20 | 퍼즐 해결 | `WindPuzzleEngine` | P1 | 1 | AI | puzzle solved chime, ascending digital tones |

## 경비(필드 적)

| ID | 용도 | 트리거 | 우선 | 변형 | 소스 | 프롬프트 |
|---|---|---|---|---|---|---|
| ENM-01 | 발각(놀람) | 경비 추적 시작 | P1 | 1 | AI | enemy alert stinger, sharp metallic hit with rising synth, short |
| ENM-02 | 소음 확인(의심) | `ObserveNoise`/`InvestigatePosition` | P2 | 1 | AI | suspicious question stinger, soft rising tone, short |
| ENM-03 | 경비 발소리 | 순찰 | P2 | 4 | Lib | heavy armored footsteps on metal floor, single step |

## 전투 공통

| ID | 용도 | 트리거 | 우선 | 변형 | 소스 | 프롬프트 |
|---|---|---|---|---|---|---|
| BTL-01 | 전투 진입 전환 | `BattleTransition` | P1 | 1 | AI | anime battle transition, glass shatter with deep whoosh and impact |
| BTL-02 | 전투 종료 전환 | `BattleTransition` | P1 | 1 | AI | soft magical whoosh fading out, reverse shimmer |
| BTL-03 | 선제 공격(+1턴) | 좌클릭 선제·백어택 | P1 | 1 | AI | quick sword slash with bright advantage stinger |
| BTL-04 | 턴 시작 | 행동 순서 진행 | P2 | 1 | Lib | soft UI tick, clock-like, short |
| BTL-05 | 대상 선택·록온 | `BattleLockOnReticle` | P1 | 2 | Lib | target lock-on beep, futuristic UI |
| BTL-06 | 메모리 투자 단계 상승 | 투자 단계 1→5 | P1 | 5 | AI | rising energy charge blip, crystalline, short (단계별 피치 상승) |
| BTL-07 | 기본 공격 휘두름 | 기본 스킬 시전 | P1 | 3 | Lib | fast katana swing whoosh, sharp |
| BTL-08 | 일반 타격 | 명중 | P1 | 4 | Lib | sword slash hitting flesh, punchy impact |
| BTL-09 | 약점 타격 | 상성 약점 명중 | P1 | 2 | Lib+AI | heavy sword impact with bright crystal ring |
| BTL-10 | 치명타 | 치명타 | P1 | 2 | Lib+AI | critical hit, heavy impact with glass crack and bass boom |
| BTL-11 | 빗나감·회피 | 명중 실패 | P1 | 2 | Lib | quick dodge whoosh, air swish |
| BTL-12 | 방어 실행 | Defend | P1 | 1 | AI | magical barrier forming, shimmering shield hum |
| BTL-13 | 방어 중 피격 | 방어로 피해 감소 | P1 | 2 | Lib+AI | hit blocked by energy shield, muffled clang |
| BTL-14 | 대기 | Wait | P2 | 1 | Lib | soft UI confirm, low tone |
| BTL-15 | 플레이어 피격 | 푸시아 hit motion | P1 | 3 | Lib | body hit impact, cloth and armor, punchy |
| BTL-16 | 폭주 게이지 상승 | 스킬 사용 | P2 | 1 | AI | energy surge rising, electric crackle, short |
| BTL-17 | 폭주 과열(행동 불능) | 폭주 100 | P1 | 1 | AI | overheat alarm, electric short circuit burst, steam hiss |
| BTL-18 | 메모리 0(행동 불능) | 메모리 0 | P1 | 1 | AI | memory fading out, ghostly whisper and descending tone |
| BTL-19 | 승리 | 전투 승리 | P1 | 1 | AI | 승리 효과음은 BGM-05와 함께 사용, triumphant magical burst |
| BTL-20 | BP 획득 | 승리 후 | P1 | 1 | AI | reward point gained chime, soft sparkle |
| BTL-21 | 스킬 각성 | K 창, BP 3 소모 | P1 | 1 | AI | skill awakening, powerful magical rise, bell and choir swell |

## 속성 스킬

속성마다 시전·명중 소리를 확실히 다르게 만드는 게 핵심이다. 몬스터의 같은 속성 공격도 이 소리를 재사용하고 피치만 낮춘다.

| ID | 용도 | 트리거 | 우선 | 변형 | 소스 | 프롬프트 |
|---|---|---|---|---|---|---|
| ELM-01 | 잔상 시전 | 잔상 스킬 | P1 | 2 | AI | ghostly afterimage dash, time smear echo, airy whoosh with delay |
| ELM-02 | 잔상 명중 | 잔상 명중 | P1 | 2 | Lib+AI | sword hit with echoing ghost repeats, ethereal |
| ELM-03 | 잔상 메모리 회복 | 다음 행동이 방어 | P2 | 1 | AI | soft healing shimmer, gentle rising chime |
| ELM-04 | 각인 시전 | 각인 스킬 | P1 | 2 | AI | magical rune engraving, burning stamp, sizzling |
| ELM-05 | 각인 명중 | 각인 명중 | P1 | 2 | Lib+AI | heavy hit with glowing rune seal sound, deep thump |
| ELM-06 | 각인 지연 피해 발동 | 턴 시작 | P1 | 1 | AI | delayed rune explosion, magical burst, short |
| ELM-07 | 망각 시전 | 망각 스킬 | P1 | 2 | AI | void energy gathering, dark suction, reversed whoosh |
| ELM-08 | 망각 명중 | 망각 명중 | P1 | 2 | Lib+AI | hit with dark void implosion, distorted low boom |
| ELM-09 | 망각 메모리 강탈 | 메모리 강탈 | P1 | 1 | AI | energy being drained, sucking whoosh, ghostly |
| ELM-10 | 각성 스킬 공통 레이어 | 각성 후 스킬 | P2 | 1 | AI | bright magical overtone layer, crystal shimmer, short |

## 특수 스킬·궁극기(푸시아)

궁극기는 Timeline 구간마다 따로 만들고 타임라인 오디오 트랙에 얹는다.

| ID | 용도 | 트리거 | 우선 | 변형 | 소스 | 프롬프트 |
|---|---|---|---|---|---|---|
| ULT-01 | 특수 스킬 차징 | `ChargingVFX`, `TutorialChargeVfxPlacement` | P1 | 1 | AI | energy charging up, rising hum with crackling sparks, 2 seconds |
| ULT-02 | 특수 스킬 전체 공격 | SK09 명중 | P1 | 1 | Lib+AI | wide area sword slash wave, multiple impacts, explosion |
| ULT-03 | 벚꽃 마법진 전개 | `CherryBlossomTimelineControl` | P1 | 1 | AI | magic circle unfolding, chimes and soft wind with petals, mystical |
| ULT-04 | 슬로모션 진입 | `FuchsiaSlowMotionControlClip` | P1 | 1 | AI | time slowing down, deep reverse whoosh, heartbeat |
| ULT-05 | 여우 예비 베기 | `FoxPreSlash` | P1 | 1 | AI | quick spectral fox slash, sharp whoosh with magical tail |
| ULT-06 | 연속 베기 | 궁극기 연타 | P1 | 4 | Lib+AI | rapid katana slashes, sharp metallic swish, anime |
| ULT-07 | 칼날 불꽃 | `SwordSparks` | P2 | 3 | Lib | sword clash sparks, metal scrape |
| ULT-08 | 피니시 일격 | 궁극기 마지막 | P1 | 1 | Lib+AI | massive final sword strike, huge impact, bass drop and shockwave |
| ULT-09 | 벚꽃 잔향 | 피니시 후 | P2 | 1 | AI | cherry blossom petals scattering, soft wind and gentle chimes, fading |
| ULT-10 | 2연 광선 폭발 | `SecondRayBurst` | P2 | 1 | AI | energy beam burst, bright laser blast, short |

## 몬스터·보스

| ID | 용도 | 트리거 | 우선 | 변형 | 소스 | 프롬프트 |
|---|---|---|---|---|---|---|
| MOB-01 | 몬스터 공격 휘두름 | `MonsterAnimationDriver` | P1 | 3 | Lib | heavy creature claw swipe whoosh |
| MOB-02 | 몬스터 피격 | 몬스터 명중 | P1 | 3 | Lib+AI | hit on synthetic creature, glitchy distorted impact |
| MOB-03 | 몬스터 사망 | HP 0 | P1 | 2 | AI | digital creature dissolving, glitch break up, shimmering particles |
| BOS-01 | 보스 소나 등장 | `BossBattleTrigger` | P1 | 1 | AI | boss appearance, deep boom with dark choir swell |
| BOS-02 | 보스 스킬 1 | `BossBehaviorProfile` 스킬 1 | P1 | 1 | AI | powerful dark magic attack, heavy whoosh and explosion |
| BOS-03 | 보스 스킬 2 | `BossBehaviorProfile` 스킬 2 | P1 | 1 | AI | piercing energy spear attack, sharp charge and impact |
| BOS-04 | 보스 처치 | 보스 HP 0 | P1 | 1 | AI | boss defeated, huge shatter explosion, long reverb tail |

## UI

| ID | 용도 | 트리거 | 우선 | 변형 | 소스 | 프롬프트 |
|---|---|---|---|---|---|---|
| UI-01 | 버튼 hover | 모든 버튼 | P1 | 1 | Lib | soft UI hover tick, subtle |
| UI-02 | 버튼 클릭·확인 | 모든 버튼 | P1 | 1 | Lib | clean UI click confirm, crisp |
| UI-03 | 취소·뒤로 | 닫기·ESC | P1 | 1 | Lib | UI cancel, soft lower tone |
| UI-04 | 패널 열기 | `UIAnimationSound`(메뉴·설정·팀 패널) | P1 | 1 | Lib | UI panel open whoosh, light |
| UI-05 | 패널 닫기 | `UIAnimationSound` | P1 | 1 | Lib | UI panel close whoosh, light reverse |
| UI-06 | 설정 슬라이더 | 볼륨 슬라이더 | P2 | 1 | Lib | tiny UI tick for slider |
| UI-07 | 게임 시작 | 시작 버튼 | P1 | 1 | AI | game start confirm, bright magical swell |
| UI-08 | 튜토리얼 안내 팝업 | `BattleTutorialDirector`, 튜토리얼 패널 | P1 | 1 | Lib | notification popup chime, gentle |
| UI-09 | 자막·대화 진행 | 덕트 구간 자막 | P2 | 1 | Lib | dialogue text advance blip, soft |
| UI-10 | 컷신 스킵 | 첫 컷신 스킵 | P2 | 1 | Lib | quick skip whoosh, short |

## 보이스(선택)

무료 TTS는 대부분 비상업 조건이다. 학기 제출용이 아니라면 쓰지 않는다.

| ID | 용도 | 우선 | 변형 |
|---|---|---|---|
| VO-01 | 푸시아 공격 기합 | P2 | 3 |
| VO-02 | 푸시아 피격 | P2 | 2 |
| VO-03 | 푸시아 궁극기 대사 | P2 | 1 |
| VO-04 | 보스 소나 등장·처치 대사 | P2 | 2 |

## 작업 순서 제안

1. **P1 라이브러리(Lib) 소리부터**: UI, 문, 엘리베이터, 타격, 발소리. 다운로드만 하면 끝나서 가장 빠르다.
2. **속성 스킬·궁극기를 AI로**: 게임 고유의 소리라 여기에 생성 시간을 쓴다.
3. **BGM 4곡**(타이틀, 필드, 전투, 보스) + 징글 2개.
4. **P2는 시간이 남으면.**

P1 73개 항목(변형 포함 약 110개 파일), P2 27개 항목.
