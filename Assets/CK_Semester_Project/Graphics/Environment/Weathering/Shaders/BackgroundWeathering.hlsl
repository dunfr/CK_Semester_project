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

    float3 n = normalize(normalWS);
    float3 w = pow(abs(n), 4.0);
    w /= max(dot(w, 1.0), 1e-4);

    half macro = BgWeatherTriplanar(positionWS, w, _WeatherMacroTile).r;
    half3 fine = BgWeatherTriplanar(positionWS + float3(17.3, 5.1, 11.7), w, _WeatherFineTile);
    half grime = fine.g;
    half scratch = fine.b;

    // 구석: 표면에서 한 칸(약 0.12 m) 띄운 위치의 막힘 정도. 벽 속 칸(항상 막힘)과 섞이지 않게.
    half cavity = 0.0h;
    if (_BgWeatherCavityMin.w > 0.5)
    {
        float3 uvw = (positionWS + n * 0.12 - _BgWeatherCavityMin.xyz) * _BgWeatherCavityInvSize.xyz;
        if (all(uvw >= 0.0) && all(uvw <= 1.0))
        {
            half occ = SAMPLE_TEXTURE3D_LOD(_BgWeatherCavity, sampler_BgWeatherCavity, uvw, 0).r;
            cavity = saturate((occ - _BgWeatherCavityRemap.x) / max(_BgWeatherCavityRemap.y, 1e-3));
        }
    }

    half up = saturate(n.y);
    half vertical = 1.0h - abs(n.y);
    half baseBand = 1.0h - saturate((positionWS.y - _BgWeatherGlobal.y) / max(_WeatherBaseHeight, 0.01));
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
