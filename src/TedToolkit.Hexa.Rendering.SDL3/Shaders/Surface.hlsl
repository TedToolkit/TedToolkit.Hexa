cbuffer Camera : register(b0, space1) { float4x4 clipMatrix; float4 eye; };
#include "Lighting.hlsli"

struct VertexIn
{
#ifdef TEXTURED
    float3 position : TEXCOORD0;
    float3 normal : TEXCOORD1;
    float2 uv : TEXCOORD2;
    float4 xAxis : TEXCOORD3;
    float4 yAxis : TEXCOORD4;
    float4 zAxis : TEXCOORD5;
    float4 nx : TEXCOORD6;
    float4 ny : TEXCOORD7;
    float4 nz : TEXCOORD8;
    float4 tint : TEXCOORD9;
    float4 factors : TEXCOORD10;
#else
    float3 position : TEXCOORD0;
    float3 normal : TEXCOORD1;
    float4 xAxis : TEXCOORD2;
    float4 yAxis : TEXCOORD3;
    float4 zAxis : TEXCOORD4;
    float4 nx : TEXCOORD5;
    float4 ny : TEXCOORD6;
    float4 nz : TEXCOORD7;
    float4 tint : TEXCOORD8;
    float4 factors : TEXCOORD9;
#endif
};
struct Surface
{
    float4 position : SV_Position;
    float3 normal : TEXCOORD0;
    float4 color : TEXCOORD1;
    float3 toEye : TEXCOORD2;
    float3 world : TEXCOORD3;
    nointerpolation float4 factors : TEXCOORD4;
    float2 uv : TEXCOORD5;
};
struct Pixel
{
    float4 color : SV_Target0;
    float token : SV_Target1;
};

Surface VertexMain(VertexIn v)
{
    Surface result;
    float4 p = float4(v.position, 1);
    result.world = float3(dot(p, v.xAxis), dot(p, v.yAxis), dot(p, v.zAxis));
    result.position = mul(clipMatrix, float4(result.world, 1));
    result.normal = float3(dot(v.normal, v.nx.xyz), dot(v.normal, v.ny.xyz), dot(v.normal, v.nz.xyz));
    result.toEye = eye.xyz - result.world * eye.w;
    result.color = v.tint;
    result.factors = v.factors;
#ifdef TEXTURED
    result.uv = v.uv;
#else
    result.uv = float2(0, 0);
#endif
    return result;
}

Texture2D albedo : register(t0, space2);
SamplerState s0 : register(s0, space2);
Texture2D normalMap : register(t1, space2);
SamplerState s1 : register(s1, space2);
Texture2D ormMap : register(t2, space2);
SamplerState s2 : register(s2, space2);
TextureCube diffuseCube : register(t3, space2);
SamplerState s3 : register(s3, space2);
TextureCube specularCube : register(t4, space2);
SamplerState s4 : register(s4, space2);
Texture2D brdf : register(t5, space2);
SamplerState s5 : register(s5, space2);
Pixel FragmentMain(Surface input)
{
    Pixel pixel;
    pixel.token = input.factors.z;
    float3 n = normalize(input.normal);
    float4 tint = input.color;
    float4 factors = input.factors;
    float occlusion = 1;
    if (factors.w > 0)
    {
        tint.rgb *= albedo.SampleLevel(s0, input.uv, (0)).rgb;
        float3 detail = normalMap.SampleLevel(s1, input.uv, (0)).xyz * 2.0f - 1.0f;
        float3 orm = ormMap.SampleLevel(s2, input.uv, (0)).rgb;
        n = mappedNormal(n, detail, ddx(input.world), ddy(input.world), ddx(input.uv), ddy(input.uv));
        occlusion = orm.r;
        factors.xy *= orm.bg;
    }
    float3 diffuse = float3(0, 0, 0), specular = float3(0, 0, 0);
    float2 lut = float2(0, 0);
    if (lights.settings.w > 0 && lights.settings.y > 0 && tint.w > 0)
    {
        float3 v = normalize(input.toEye);
        float rough = max(0.09f, factors.y);
        diffuse = diffuseCube.SampleLevel(s3, n, (0)).rgb;
        specular = specularCube.SampleLevel(s4, reflect(-v, n), (rough * (lights.settings.w - 1))).rgb;
        lut = brdf.SampleLevel(s5, float2(saturate(dot(n, v)), rough), (0)).rg;
    }
    pixel.color = float4(shade(n, input.toEye, tint, input.world, factors, lights,
        diffuse, specular, lut, occlusion), 1);
    return pixel;
}
