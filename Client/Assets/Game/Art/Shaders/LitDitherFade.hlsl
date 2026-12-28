#ifndef GAME_LIT_DITHER_FADE_INCLUDED
#define GAME_LIT_DITHER_FADE_INCLUDED

// URP의 LODCrossFade.hlsl 대신 쓴다(같은 가드를 먼저 정의해 그 파일을 막고, 같은 이름의 함수를 내놓는다).
// 패스 코드는 LOD_FADE_CROSSFADE가 정의돼 있으면 픽셀마다 LODFadeCrossFade(positionCS)를 부른다.
#define UNIVERSAL_PIPELINE_LODCROSSFADE_INCLUDED

// 보이는 비율, 0~1. 재질마다 넣는다(SRP 배처에 맞지 않지만 넘어가는 동안만 쓰는 재질이다).
float _DitherFade;

// 화면 픽셀 자리의 0~1 잡음(interleaved gradient noise). 텍스처 없이 고르게 흩어진다.
float GameDitherNoise(float2 pixel)
{
    return frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
}

void LODFadeCrossFade(float4 positionCS)
{
    clip(_DitherFade - GameDitherNoise(floor(positionCS.xy)) - 0.0001);
}

#endif
