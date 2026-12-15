#ifndef SEMESTER_BACKGROUND_WEATHERING_INCLUDED
#define SEMESTER_BACKGROUND_WEATHERING_INCLUDED

// 배경 웨더링.
//   재질 값(_Weather*): 재질 인스펙터 '웨더링' 칸에서 재질마다 조절 (WeatheredLitInput.hlsl 의 UnityPerMaterial).
//   전역 값(_BgWeather*): 씬의 '배경 웨더링' 오브젝트가 넣는 데이터(마스크, 구석 볼륨, 바닥 높이, 켜기/끄기).
//   마스크 텍스처(T_Weathering_Mask): 팀 먼지·흠집 데칼을 흩뿌려 구운 이어지는 텍스처
//       R = 넓은 톤 변화, G = 잔때, B = 긁힘
//   구석 볼륨(3D 텍스처): 칸마다 주변이 얼마나 막혀 있는지(구석일수록 큼). 구석에 먼지가 더 쌓이게 한다.
// 전체 세기 0 이거나 씬 오브젝트가 꺼져 있으면 URP Lit 과 똑같다.

TEXTURE2D(_BgWeatherMask);      SAMPLER(sampler_BgWeatherMask);
TEXTURE3D(_BgWeatherCavity);    SAMPLER(sampler_BgWeatherCavity);

float4 _BgWeatherGlobal;        // x 1이면 켜짐, y 바닥 높이(y)
float4 _BgWeatherCavityMin;     // xyz 구석 볼륨 최소 좌표, w 1이면 사용
float4 _BgWeatherCavityInvSize; // xyz 1 / 볼륨 크기
float4 _BgWeatherCavityRemap;   // x 이 값부터 구석으로 침, y 범위

// 다른 실내 맵: 표면 근처 블록만 구운 굵은 구석 데이터.
//   색인(3D, 칸마다 하나): xyz = 블록 묶음 안 블록 번호(없으면 x<0), w = 그 칸의 바닥 높이(y)
//   블록 묶음(3D): 블록마다 (안쪽 칸 + 테두리 1칸)^3, R = 막힘 정도
TEXTURE3D(_BgWeatherBrickAtlas); SAMPLER(sampler_BgWeatherBrickAtlas);
TEXTURE3D(_BgWeatherBrickIndex);
float4 _BgWeatherBrickMin;      // xyz 색인 시작 좌표, w 1이면 사용
float4 _BgWeatherBrickParams;   // x 블록 크기(m), y 안쪽 칸 수, z 테두리 포함 칸 수, w 칸 크기(m)
float4 _BgWeatherBrickDims;     // xyz 색인 칸 수
float4 _BgWeatherBrickAtlasInv; // xyz 1 / 블록 묶음 텍스처 크기

// 구석 정도(0~1)와 바닥 높이. 블록 데이터가 없으면 씬 공통 바닥 높이(캡슐방)를 쓴다.
void BgWeatherCavityAndFloor(float3 positionWS, float3 n, out half cavity, out float floorY, out bool hasFloor)
{
    cavity = 0.0h;
    floorY = _BgWeatherGlobal.y;
    hasFloor = true;

    // 1) 캡슐방: 고운 구석 볼륨 (표면에서 한 칸(약 0.12 m) 띄운 위치. 벽 속 칸과 섞이지 않게)
    if (_BgWeatherCavityMin.w > 0.5)
    {
        float3 uvw = (positionWS + n * 0.12 - _BgWeatherCavityMin.xyz) * _BgWeatherCavityInvSize.xyz;
        if (all(uvw >= 0.0) && all(uvw <= 1.0))
        {
            half occ = SAMPLE_TEXTURE3D_LOD(_BgWeatherCavity, sampler_BgWeatherCavity, uvw, 0).r;
            cavity = saturate((occ - _BgWeatherCavityRemap.x) / max(_BgWeatherCavityRemap.y, 1e-3));
            return;
        }
    }

    // 2) 다른 실내 맵: 블록 구석 데이터 (한 칸 크기만큼 띄워 표면 뒤쪽 칸과 섞이지 않게)
    if (_BgWeatherBrickMin.w > 0.5)
    {
        float3 q = positionWS + n * _BgWeatherBrickParams.w;
        float3 g = (q - _BgWeatherBrickMin.xyz) / _BgWeatherBrickParams.x;
        int3 cell = (int3)floor(g);
        if (all(cell >= 0) && all(cell < (int3)_BgWeatherBrickDims.xyz))
        {
            float4 e = LOAD_TEXTURE3D(_BgWeatherBrickIndex, cell);
            if (e.x >= 0.0)
            {
                float3 local = saturate(g - (float3)cell);
                float3 texel = e.xyz * _BgWeatherBrickParams.z + 1.0 + local * _BgWeatherBrickParams.y;
                half occ = SAMPLE_TEXTURE3D_LOD(_BgWeatherBrickAtlas, sampler_BgWeatherBrickAtlas, texel * _BgWeatherBrickAtlasInv.xyz, 0).r;
                cavity = saturate((occ - _BgWeatherCavityRemap.x) / max(_BgWeatherCavityRemap.y, 1e-3));
                floorY = e.w;
                hasFloor = e.w > -9000.0;
            }
        }
    }
}

half3 BgWeatherTriplanar(float3 p, float3 w, float tile)
{
    float inv = 1.0 / max(tile, 0.01);
    half3 x = SAMPLE_TEXTURE2D(_BgWeatherMask, sampler_BgWeatherMask, p.zy * inv).rgb;
    half3 y = SAMPLE_TEXTURE2D(_BgWeatherMask, sampler_BgWeatherMask, p.xz * inv).rgb;
    half3 z = SAMPLE_TEXTURE2D(_BgWeatherMask, sampler_BgWeatherMask, p.xy * inv).rgb;
    return x * w.x + y * w.y + z * w.z;
}

void ApplyBackgroundWeathering(inout SurfaceData s, float3 positionWS, float3 normalWS)
{
    half strength = _WeatherStrength * (half)_BgWeatherGlobal.x;
    if (strength <= 0.0h)
    {
        return;
    }

    // 움직이는 부품(문 등)은 제자리에 있을 때의 위치로 계산해, 열리고 닫혀도 때 무늬가 물체에 붙어 다닌다.
    if (_WeatherAnchor.w > 0.5)
    {
        float3 originNow = float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
        positionWS = positionWS - originNow + _WeatherAnchor.xyz;
    }

    float3 n = normalize(normalWS);
    float3 w = pow(abs(n), 4.0);
    w /= max(dot(w, 1.0), 1e-4);

    half macro = BgWeatherTriplanar(positionWS, w, _WeatherMacroTile).r;
    half3 fine = BgWeatherTriplanar(positionWS + float3(17.3, 5.1, 11.7), w, _WeatherFineTile);
    half grime = fine.g;
    half scratch = fine.b;

    half cavity;
    float floorY;
    bool hasFloor;
    BgWeatherCavityAndFloor(positionWS, n, cavity, floorY, hasFloor);

    half up = saturate(n.y);
    half vertical = 1.0h - abs(n.y);
    float aboveFloor = positionWS.y - floorY;
    half baseBand = 1.0h - saturate(aboveFloor / max(_WeatherBaseHeight, 0.01));
    // 바닥 높이를 모르거나, 찾은 바닥보다 아래(아래층 벽 윗부분)면 벽 아래 때 없음
    baseBand = (hasFloor && aboveFloor > -0.05) ? baseBand : 0.0h;
    baseBand = baseBand * baseBand * vertical;

    half dirt = _WeatherMacro * macro * lerp(0.7h, 1.0h, up)
              + _WeatherGrime * grime * saturate(0.35h + cavity + baseBand + up * 0.3h)
              + _WeatherCavity * cavity * lerp(0.6h, 1.0h, grime)
              + _WeatherBase * baseBand * lerp(0.5h, 1.0h, macro);
    dirt = saturate(dirt) * strength;

    s.albedo = lerp(s.albedo, s.albedo * _WeatherTint.rgb, dirt);
    s.smoothness *= 1.0h - _WeatherSmoothLoss * dirt;
    s.smoothness *= 1.0h - _WeatherMacroSmooth * macro * strength;

    half sc = saturate(scratch * _WeatherScratch) * strength;
    s.smoothness = lerp(s.smoothness, s.smoothness * 0.4h, sc);
    s.albedo = lerp(s.albedo, saturate(s.albedo * 1.15h), sc * 0.5h);

    s.occlusion *= 1.0h - _WeatherCavityShadow * cavity * strength;
}

// ───────── 움직이는 칸이 구운 빛을 들고 가기 ─────────
// 엘리베이터 칸은 위층 자리에서 구운 간접광(APV)으로 밝다. 칸이 내려가면 그 자리를 떠나 까매지므로,
// 칸 상자 안의 픽셀은 '출발 자리였다면 어디였을지'로 되돌린 위치에서 구운 빛을 읽는다(BakedLightCarrier 가 값을 넘긴다).
float4 _BgCarryCenter;          // xyz 지금 상자 중심, w 1이면 켜짐
float4 _BgCarryExtent;          // xyz 상자 반 크기, w 가장자리에서 섞이는 폭(m)
float4 _BgCarryOffset;          // xyz 출발 자리에서 움직인 만큼

half BgCarryWeight(float3 positionWS)
{
    if (_BgCarryCenter.w <= 0.0)
    {
        return 0.0h;
    }
    float3 d = _BgCarryExtent.xyz - abs(positionWS - _BgCarryCenter.xyz);
    return (half)saturate(min(d.x, min(d.y, d.z)) / max(_BgCarryExtent.w, 1e-3));
}

// ───────── 외벽: 실내 구운 빛 차단 ─────────
// 얇은 벽은 안쪽 방의 구운 간접광(APV)이 바깥면까지 번져 얼룩진다.
// 씬의 '외벽 구운 빛 차단'(OutdoorFaceMap)이 넘기는 실내 지도(위에서 내려다본 건물 범위까지의 거리)를 보고,
// 건물 바깥 껍질에 있으면서 앞쪽 공기가 건물 밖인 면만 구운 빛 대신 실외 환경광을 받는다.
//   지도 R = 건물 범위 경계까지의 거리. 밖은 +, 안은 − (값 × _BgOutdoorState.y − _BgOutdoorState.z = m)
// 바닥·천장처럼 수평인 면은 제자리를 보므로 건물 범위 안에서는 절대 바뀌지 않는다.
// 카메라가 건물 범위 안에 있으면 아예 아무것도 바꾸지 않는다. 그래서 실내에서 보는 화면은 켜기 전과 완전히 같다.
// 컴포넌트가 없거나 꺼져 있으면 0 (URP Lit 과 같다). 지도 밖과 위층은 건드리지 않는다.
TEXTURE2D(_BgOutdoorMap);
float4 _BgOutdoorMapRect;       // xy 지도 시작 좌표(x, z), zw 1 / 지도 크기(m)
float4 _BgOutdoorMapEdge;       // xy 지도 크기(m) / 가장자리에서 서서히 꺼지는 폭(m)
float4 _BgOutdoorGate;          // x 카메라가 건물 범위 경계에서 이만큼 밖(m)이면 켜지기 시작, y 다 켜질 때까지의 폭(m)
float4 _BgOutdoorState;         // x 0 꺼짐 · 1 켜짐 · 2 판정 보기, y 지도 값 범위(m), z 그중 안쪽 몫(m), w 이 높이(y)보다 위는 적용 안 함
float4 _BgOutdoorParams;        // x 면에서 띄우는 거리(m), y 경계 밖 이만큼부터 실외(m), z 섞이는 폭(m), w 면이 경계 안쪽으로 이보다 깊으면 제외(m)
float4 _BgOutdoorSkyColor;      // rgb 위에서 내려오는 실외 보조광(색 × 세기), a 옆면이 받는 비율
float4 _BgOutdoorBounceColor;   // rgb 반사 보조광(색 × 세기)
float4 _BgOutdoorBounceDir;     // xyz 반사 보조광이 오는 쪽(표면 → 빛)

// 0 = 실내를 향한 면(그대로), 1 = 실외를 향한 면
half BgOutdoorFace(float3 positionWS, float3 viewDirWS)
{
    if (_BgOutdoorState.x < 0.5 || positionWS.y > _BgOutdoorState.w)
    {
        return 0.0h;
    }
    // 카메라가 건물 범위 안이면 그대로 둔다(실내 화면 무변화). 지도 밖에 있는 카메라는 실외로 본다.
    float gate = 1.0;
    float2 uvCamera = (_WorldSpaceCameraPos.xz - _BgOutdoorMapRect.xy) * _BgOutdoorMapRect.zw;
    if (all(uvCamera > 0.0) && all(uvCamera < 1.0))
    {
        float cameraOut = SAMPLE_TEXTURE2D_LOD(_BgOutdoorMap, sampler_LinearClamp, uvCamera, 0).r * _BgOutdoorState.y - _BgOutdoorState.z;
        gate = saturate((cameraOut - _BgOutdoorGate.x) / max(_BgOutdoorGate.y, 1e-3));
        if (gate <= 0.0)
        {
            return 0.0h;
        }
        gate = gate * gate * (3.0 - 2.0 * gate);
    }
    // 실제 면 방향(보는 쪽을 향하게). 정점 법선은 양면 판이나 법선맵에서 믿을 수 없다.
    float3 faceNormal = normalize(cross(ddy(positionWS), ddx(positionWS)));
    faceNormal = dot(faceNormal, viewDirWS) < 0.0 ? -faceNormal : faceNormal;
    float2 uvHere = (positionWS.xz - _BgOutdoorMapRect.xy) * _BgOutdoorMapRect.zw;
    float2 uvAir = uvHere + faceNormal.xz * (_BgOutdoorParams.x * _BgOutdoorMapRect.zw);
    if (any(uvHere < 0.0) || any(uvHere > 1.0) || any(uvAir < 0.0) || any(uvAir > 1.0))
    {
        return 0.0h;
    }
    // 면 앞 공기가 건물 밖인가
    float air = SAMPLE_TEXTURE2D_LOD(_BgOutdoorMap, sampler_LinearClamp, uvAir, 0).r * _BgOutdoorState.y - _BgOutdoorState.z;
    float outside = saturate((air - _BgOutdoorParams.y) / max(_BgOutdoorParams.z, 1e-3));
    if (outside <= 0.0)
    {
        return 0.0h;
    }
    // 면 자체가 바깥 껍질에 있는가. 외벽 바로 안쪽에 붙은 실내 면(벽 너머로 앞이 뚫려 보이는 면)을 걸러낸다.
    float here = SAMPLE_TEXTURE2D_LOD(_BgOutdoorMap, sampler_LinearClamp, uvHere, 0).r * _BgOutdoorState.y - _BgOutdoorState.z;
    float shell = saturate((here + _BgOutdoorParams.w) * 10.0);
    // 적용 범위 가장자리에서는 서서히 꺼진다(범위 밖은 원래대로).
    float2 toEdge = min(uvAir, 1.0 - uvAir) * _BgOutdoorMapEdge.xy;
    float edge = saturate(min(toEdge.x, toEdge.y));
    // 움직이는 칸(엘리베이터)은 출발 자리의 빛을 들고 다니므로 제외
    return (half)(outside * shell * edge * gate * (1.0 - BgCarryWeight(positionWS)));
}

// 실외를 향한 면이 구운 빛 대신 받는 실외 환경광.
//   하늘빛: 위를 보는 면 1, 옆면 side(기본 0.5), 아래를 보는 면 0 으로 감싼다. 그늘진 벽이 새까매지지 않는다.
//   반사광: 실외 반사 보조광과 같은 방향·색.
// 실외 메쉬(Rendering Layer 8 포함)는 진짜 보조광(Light Layer 3 방향광 두 개)을 이미 받으므로,
// 그 빛이 닿지 않는 옆면 몫만 더한다.
half3 BgOutdoorAmbient(half3 normalWS)
{
    half3 sky = _BgOutdoorSkyColor.rgb;
    half side = _BgOutdoorSkyColor.a;
    half wrap = normalWS.y >= 0.0h ? lerp(side, 1.0h, normalWS.y) : side * (1.0h + normalWS.y);
    if ((GetMeshRenderingLayer() & 8u) != 0u)
    {
        return sky * (wrap - saturate(normalWS.y));
    }
    return sky * wrap + (half3)(_BgOutdoorBounceColor.rgb * saturate(dot(normalWS, _BgOutdoorBounceDir.xyz)));
}

// ───────── 바닥 동적객체 반사 ─────────
// 씬의 '바닥 동적객체 반사'(FloorDynamicReflection)가 움직이는 물체만 뒤집어 그린 텍스처를 넘긴다.
// 위를 보는 면에서, 거울 높이 근처에서만, 프레넬 × 매끈함만큼 더한다. 컴포넌트가 없으면 0.
TEXTURE2D(_FloorDynRefl);       SAMPLER(sampler_FloorDynRefl);
TEXTURE2D(_DynScreen);          SAMPLER(sampler_DynScreen);
float4x4 _FloorDynReflVP;
float4 _FloorDynReflParams;     // x 전체 세기(0이면 꺼짐), y 거울 높이, z 온전한 범위(m), w 사라지는 범위(m)
float4 _FloorDynReflBlur;       // x 거친 곳 흐림(밉 단계), yz 1 / 텍스처 크기, w 프레넬 제곱 수
TEXTURE2D(_FloorDynReflDepth);  SAMPLER(sampler_FloorDynReflDepth);
float4 _FloorDynReflFade;       // x 반사가 절반이 되는 거리(m, 0이면 거리 감쇠 없음), y 거리에 따른 흐림(밉 단계/m)
float4 _FloorDynReflShape;      // x 요철에 따른 일그러짐(m), y 요철 세기, z 때 묻은 곳 감쇠(지수), w 내려다볼 때 남는 비율

// 웨더링이 표면을 얼마나 거칠게 만드는지를 '높이'로 본다(바닥 전용, 위에서 내려다본 xz 무늬).
// ApplyBackgroundWeathering 의 매끈함 계산과 같은 무늬·같은 재질 값을 쓴다.
half BgWeatherFloorHeight(float2 xz, float2 dx, float2 dy)
{
    float mi = 1.0 / max(_WeatherMacroTile, 0.01);
    float fi = 1.0 / max(_WeatherFineTile, 0.01);
    half macro = SAMPLE_TEXTURE2D_GRAD(_BgWeatherMask, sampler_BgWeatherMask, xz * mi, dx * mi, dy * mi).r;
    half2 fine = SAMPLE_TEXTURE2D_GRAD(_BgWeatherMask, sampler_BgWeatherMask, (xz + float2(17.3, 11.7)) * fi, dx * fi, dy * fi).gb;
    half rough = _WeatherMacroSmooth * macro
               + _WeatherSmoothLoss * saturate(_WeatherMacro * macro + _WeatherGrime * fine.x * 0.65h)
               + saturate(fine.y * _WeatherScratch) * 0.6h;
    return -rough;
}

half3 BgFloorDynReflTap(float2 uv, float lod)
{
    // 9탭 텐트: 밉 단계가 높아도 계단(블록)이 보이지 않게 그 단계의 한 칸만큼 넓혀 읽는다.
    float2 r = _FloorDynReflBlur.yz * exp2(lod);
    half3 c = SAMPLE_TEXTURE2D_LOD(_FloorDynRefl, sampler_FloorDynRefl, uv, lod).rgb * 4.0h;
    c += (SAMPLE_TEXTURE2D_LOD(_FloorDynRefl, sampler_FloorDynRefl, uv + float2( r.x, 0), lod).rgb
        + SAMPLE_TEXTURE2D_LOD(_FloorDynRefl, sampler_FloorDynRefl, uv + float2(-r.x, 0), lod).rgb
        + SAMPLE_TEXTURE2D_LOD(_FloorDynRefl, sampler_FloorDynRefl, uv + float2(0,  r.y), lod).rgb
        + SAMPLE_TEXTURE2D_LOD(_FloorDynRefl, sampler_FloorDynRefl, uv + float2(0, -r.y), lod).rgb) * 2.0h;
    c += SAMPLE_TEXTURE2D_LOD(_FloorDynRefl, sampler_FloorDynRefl, uv + float2( r.x,  r.y), lod).rgb
       + SAMPLE_TEXTURE2D_LOD(_FloorDynRefl, sampler_FloorDynRefl, uv + float2(-r.x,  r.y), lod).rgb
       + SAMPLE_TEXTURE2D_LOD(_FloorDynRefl, sampler_FloorDynRefl, uv + float2( r.x, -r.y), lod).rgb
       + SAMPLE_TEXTURE2D_LOD(_FloorDynRefl, sampler_FloorDynRefl, uv + float2(-r.x, -r.y), lod).rgb;
    return c * (1.0h / 16.0h);
}

half3 BgFloorDynReflTapScreen(float2 uv, float lod)
{
    float2 r = _FloorDynReflBlur.yz * exp2(lod);
    half3 c = SAMPLE_TEXTURE2D_LOD(_DynScreen, sampler_DynScreen, uv, lod).rgb * 2.0h
            + SAMPLE_TEXTURE2D_LOD(_DynScreen, sampler_DynScreen, uv + float2( r.x,  r.y), lod).rgb
            + SAMPLE_TEXTURE2D_LOD(_DynScreen, sampler_DynScreen, uv + float2(-r.x,  r.y), lod).rgb
            + SAMPLE_TEXTURE2D_LOD(_DynScreen, sampler_DynScreen, uv + float2( r.x, -r.y), lod).rgb
            + SAMPLE_TEXTURE2D_LOD(_DynScreen, sampler_DynScreen, uv + float2(-r.x, -r.y), lod).rgb;
    return c * (1.0h / 6.0h);
}

half3 BgFloorDynamicReflection(float3 positionWS, half3 normalWS, half3 viewDirWS, half smoothness)
{
    // 무늬 좌표의 화면 변화량은 분기 밖에서 구한다.
    float3 weatherPos = positionWS;
    if (_WeatherAnchor.w > 0.5)
    {
        float3 originNow = float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
        weatherPos = positionWS - originNow + _WeatherAnchor.xyz;
    }
    float2 xz = weatherPos.xz;
    float2 dx = ddx(xz);
    float2 dy = ddy(xz);

    half amount = (half)_FloorDynReflParams.x * _DynReflection;
    if (amount <= 0.0h || normalWS.y < 0.9h)
    {
        return 0.0h;
    }
    half heightFade = 1.0h - smoothstep(_FloorDynReflParams.z, _FloorDynReflParams.w, abs(positionWS.y - _FloorDynReflParams.y));
    if (heightFade <= 0.0h)
    {
        return 0.0h;
    }

    // 웨더링 무늬의 기울기 → 요철 법선. 때·긁힘의 경계에서 반사가 꺾이고 프레넬도 픽셀마다 달라진다.
    half weather = _WeatherStrength * (half)_BgWeatherGlobal.x;
    half3 bumpN = half3(0.0h, 1.0h, 0.0h);
    if (weather > 0.0h && _FloorDynReflShape.y > 0.0)
    {
        const float e = 0.012;
        half h0 = BgWeatherFloorHeight(xz, dx, dy);
        half hx = BgWeatherFloorHeight(xz + float2(e, 0), dx, dy);
        half hz = BgWeatherFloorHeight(xz + float2(0, e), dx, dy);
        half2 slope = half2(hx - h0, hz - h0) * (weather * (half)_FloorDynReflShape.y);
        // 기울기는 약 15도까지만. 더 기울면 긁힌 자국 가장자리가 번쩍인다(프레넬이 1에 가까워져서).
        slope = clamp(slope, -0.27h, 0.27h);
        bumpN = normalize(half3(-slope.x, 1.0h, -slope.y));
    }

    // 요철만큼 반사 위치를 민다(바닥면 위에서).
    float3 samplePos = positionWS + float3(bumpN.x, 0.0, bumpN.z) * _FloorDynReflShape.x;
    float4 clip = mul(_FloorDynReflVP, float4(samplePos, 1.0));
    float2 uv = clip.xy / max(clip.w, 1e-4) * 0.5 + 0.5;
#if UNITY_UV_STARTS_AT_TOP
    uv.y = 1.0 - uv.y;
#endif
    if (clip.w <= 0.0 || any(uv < 0.0) || any(uv > 1.0))
    {
        return 0.0h;
    }

    // 프레넬(비금속 4%에서 시작, 비스듬히 볼수록 강함). 요철 법선 기준.
    // 프레넬: 내려다보는 곳은 거의 안 비치고(_FloorDynReflShape.w 만큼만 남김), 비스듬히 보는 곳일수록 강하다.
    // 물리 값은 4% → 100%, 5제곱. 기본은 6% → 100%, 4제곱으로 그보다 조금만 완만하다(_FloorDynReflBlur.w 가 제곱 수).
    half NoV = saturate(dot(bumpN, viewDirWS));
    half f = 1.0h - NoV;
    half keep = _FloorDynReflShape.w > 0.0 ? (half)_FloorDynReflShape.w : 0.06h;
    half sharp = _FloorDynReflBlur.w > 0.0 ? (half)_FloorDynReflBlur.w : 4.0h;
    half fresnel = lerp(keep, 1.0h, pow(f, sharp));

    // 거칠수록(때·긁힘이 많을수록) 흐리고, 훨씬 약하게
    half smooth = saturate(smoothness);
    float lod = (1.0h - smooth) * _FloorDynReflBlur.x;

    // 거친 바닥은 거울이 아니다. 바닥에 닿은 곳(발)은 또렷하지만, 바닥에서 멀리 떨어진 부분(상체·얼굴)의 빛은
    // 넓게 퍼져서 거의 보이지 않는다. 비친 물체까지의 거리(바닥 점 → 물체)를 구해 멀수록 흐리고 약하게 한다.
    half distanceFade = 1.0h;
    if (_FloorDynReflFade.x > 0.0)
    {
        // 거리 기록은 보간 없이 한 칸씩 정확히 읽는다. 보간하면 실루엣 가장자리에서 '물체 거리'와 '빈 곳(0)'이 섞여
        // 바닥보다 가까운 엉뚱한 값이 되고, 가장자리만 감쇠가 안 걸려 하얀 테두리로 남는다.
        int2 texel = int2(uv / _FloorDynReflBlur.yz);
        float d0 = LOAD_TEXTURE2D_LOD(_FloorDynReflDepth, texel, 0).r;
        float d1 = LOAD_TEXTURE2D_LOD(_FloorDynReflDepth, texel + int2( 1, 0), 0).r;
        float d2 = LOAD_TEXTURE2D_LOD(_FloorDynReflDepth, texel + int2(-1, 0), 0).r;
        float d3 = LOAD_TEXTURE2D_LOD(_FloorDynReflDepth, texel + int2(0,  1), 0).r;
        float d4 = LOAD_TEXTURE2D_LOD(_FloorDynReflDepth, texel + int2(0, -1), 0).r;
        // 이 칸에 물체가 없으면(흐림으로 번진 가장자리) 이웃 중 가장 먼 것을 쓴다. 그래도 없으면 먼 것으로 본다.
        float d = d0 > 0.0 ? d0 : max(max(d1, d2), max(d3, d4));
        // 표면 점 → 비친 물체 벡터를 구한다. 방향은 이 픽셀의 반사 방향(카메라 방향벡터를 바닥면 노말로 반사. 요철 노말은 위에서 읽는 위치를 옮기는 것으로 반영),
        // 길이는 기록해 둔 깊이 차이를 그 방향의 실제 거리로 바꾼 값이다. 카메라가 고개를 숙인 각도는 쓰지 않는다.
        float3 camForward = -UNITY_MATRIX_V[2].xyz;
        float3 reflectDir = reflect(-viewDirWS, float3(0.0, 1.0, 0.0));
        float alongView = max(dot(-viewDirWS, camForward), 0.1);
        // 물체 기록이 없는 칸(흐림으로 실루엣 밖에 번진 색)은 아주 먼 것으로 봐서 지운다.
        float dist = d > 0.0 ? max(d - clip.w, 0.0) / alongView : 16.0 * _FloorDynReflFade.x;
        float3 toObject = reflectDir * dist;                       // 표면 점에서 물체까지(거리 + 방향)
        // 거친 표면은 반사 방향 둘레의 원뿔로 빛을 모은다. 물체가 멀수록 원뿔 단면이 커져 상이 퍼진다.
        float cone = (1.0 - smooth) * _FloorDynReflBlur.x * 0.08 + _FloorDynReflFade.y * 0.02 * (1.5 - smooth);
        float spreadRadius = cone * length(toObject);              // 물체 위치에서 퍼진 반지름(m)
        // 퍼진 만큼 밝기가 묽어진다: 퍼진 반지름이 기준 크기(Contact Fade)와 같아지면 절반.
        float ratio = spreadRadius / max(_FloorDynReflFade.x, 1e-3);
        distanceFade = (half)(1.0 / (1.0 + ratio * ratio));
        // 화면에서 보이는 흐림 크기 = 퍼진 반지름을 카메라에서 본 각도. 닿은 곳도 8 cm 떠 있는 만큼은 퍼지게 해 반짝임을 막는다.
        float spread = dist + 0.08;
        float blurTexels = cone * spread / max(clip.w / alongView + spread, 0.1) / _FloorDynReflBlur.z;
        lod = min(log2(max(blurTexels, 1.0)), 7.0);
    }
    half3 c = BgFloorDynReflTap(uv, lod) * distanceFade;
    half gloss = pow(smooth, max((half)_FloorDynReflShape.z, 0.01h));
    half up = saturate((normalWS.y - 0.9h) * 10.0h);
    return c * (fresnel * gloss * amount * heightFade * up);
}

// ───────── 벽·천장 등 다른 면의 동적객체 반사 ─────────
// 카메라가 보는 그대로 움직이는 물체만 그린 그림(_DynScreen)과 그 카메라 거리(_DynScreenDepth)를 받아,
// 면에서 반사 방향으로 조금씩 나아가며 물체에 닿는 곳의 색을 읽는다. 프레넬이 약한(정면으로 보는) 면은 건너뛴다.
TEXTURE2D(_DynScreenDepth);     SAMPLER(sampler_DynScreenDepth);
float4x4 _DynScreenVP;
float4 _DynScreenParams;        // x 세기(0이면 꺼짐), y 닿는 거리(m), z 물체 두께(m)

half3 BgDynamicReflection(float3 positionWS, half3 normalWS, half3 viewDirWS, half smoothness, float2 pixel)
{
    half3 planar = BgFloorDynamicReflection(positionWS, normalWS, viewDirWS, smoothness);

    half amount = (half)_DynScreenParams.x * _DynReflection;
    if (amount <= 0.0h)
    {
        return planar;
    }
    // 바닥 거울이 맡는 곳은 건너뛴다.
    half planarWeight = 0.0h;
    if (_FloorDynReflParams.x > 0.0)
    {
        planarWeight = saturate((normalWS.y - 0.9h) * 10.0h)
            * (1.0h - smoothstep(_FloorDynReflParams.z, _FloorDynReflParams.w, abs(positionWS.y - _FloorDynReflParams.y)));
    }
    half NoV = saturate(dot(normalWS, viewDirWS));
    half f = 1.0h - NoV;
    half f2 = f * f;
    half fresnel = 0.04h + 0.96h * f2 * f2 * f;
    half smooth = saturate(smoothness);
    half weight = fresnel * pow(smooth, max((half)_FloorDynReflShape.z, 0.01h)) * (1.0h - planarWeight);
    if (weight < 0.02h)
    {
        return planar;
    }

    float3 r = reflect(-viewDirWS, normalWS);
    float reach = _DynScreenParams.y;
    float jitter = frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
    half3 hit = 0.0h;
    const int steps = 10;
    UNITY_LOOP
    for (int i = 0; i < steps; i++)
    {
        float k = (i + jitter) / steps;
        float t = reach * k * k + 0.04;
        float4 clip = mul(_DynScreenVP, float4(positionWS + r * t, 1.0));
        if (clip.w <= 0.05)
        {
            break;
        }
        float2 uv = clip.xy / clip.w * 0.5 + 0.5;
#if UNITY_UV_STARTS_AT_TOP
        uv.y = 1.0 - uv.y;
#endif
        if (any(uv < 0.0) || any(uv > 1.0))
        {
            break;
        }
        float d = SAMPLE_TEXTURE2D_LOD(_DynScreenDepth, sampler_DynScreenDepth, uv, 0).r;
        float thickness = max(_DynScreenParams.z, reach * (2.0 * k + 1.0 / steps) / steps);
        if (d > 0.0 && abs(clip.w - d) < thickness)
        {
            float lod = (1.0h - smooth) * _FloorDynReflBlur.x + k * 2.0;
            float2 edge = saturate(min(uv, 1.0 - uv) * 12.0);
            hit = BgFloorDynReflTapScreen(uv, lod) * ((1.0 - k) * edge.x * edge.y);
            break;
        }
    }
    return planar + hit * (weight * amount);
}

#endif
