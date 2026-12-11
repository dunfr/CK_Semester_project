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

#endif
