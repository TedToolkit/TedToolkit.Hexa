#include <metal_stdlib>
using namespace metal;
#define lerp mix
struct Camera { float4x4 clip; float4 eye; };
#include "Lighting.hlsli"

struct VertexIn
{
#ifdef TEXTURED
    float3 point [[attribute(0)]];
    float3 normal [[attribute(1)]];
    float2 uv [[attribute(2)]];
    float4 xAxis [[attribute(3)]];
    float4 yAxis [[attribute(4)]];
    float4 zAxis [[attribute(5)]];
    float4 nx [[attribute(6)]];
    float4 ny [[attribute(7)]];
    float4 nz [[attribute(8)]];
    float4 tint [[attribute(9)]];
    float4 factors [[attribute(10)]];
#else
    float3 point [[attribute(0)]];
    float3 normal [[attribute(1)]];
    float4 xAxis [[attribute(2)]];
    float4 yAxis [[attribute(3)]];
    float4 zAxis [[attribute(4)]];
    float4 nx [[attribute(5)]];
    float4 ny [[attribute(6)]];
    float4 nz [[attribute(7)]];
    float4 tint [[attribute(8)]];
    float4 factors [[attribute(9)]];
#endif
};
struct Surface
{
    float4 position [[position]];
    float3 normal;
    float4 color;
    float3 toEye;
    float3 world;
    float4 factors [[flat]];
    float2 uv;
};
struct Pixel
{
    float4 color [[color(0)]];
    float token [[color(1)]];
};

vertex Surface VertexMain(VertexIn v [[stage_in]], constant Camera& camera [[buffer(0)]])
{
    Surface result;
    float4 p = float4(v.point, 1);
    result.world = float3(dot(p, v.xAxis), dot(p, v.yAxis), dot(p, v.zAxis));
    result.position = camera.clip * float4(result.world, 1);
    result.normal = float3(dot(v.normal, v.nx.xyz), dot(v.normal, v.ny.xyz), dot(v.normal, v.nz.xyz));
    result.toEye = camera.eye.xyz - result.world * camera.eye.w;
    result.color = v.tint;
    result.factors = v.factors;
#ifdef TEXTURED
    result.uv = v.uv;
#else
    result.uv = float2(0, 0);
#endif
    return result;
}

fragment Pixel FragmentMain(Surface input [[stage_in]], constant LightBlock& lights [[buffer(0)]],
    texture2d<float> albedo [[texture(0)]], sampler s0 [[sampler(0)]],
    texture2d<float> normalMap [[texture(1)]], sampler s1 [[sampler(1)]],
    texture2d<float> ormMap [[texture(2)]], sampler s2 [[sampler(2)]],
    texturecube<float> diffuseCube [[texture(3)]], sampler s3 [[sampler(3)]],
    texturecube<float> specularCube [[texture(4)]], sampler s4 [[sampler(4)]],
    texture2d<float> brdf [[texture(5)]], sampler s5 [[sampler(5)]])
{
    Pixel pixel;
    pixel.token = input.factors.z;
    float3 n = normalize(input.normal);
    float4 tint = input.color;
    float4 factors = input.factors;
    float occlusion = 1;
    if (factors.w > 0)
    {
        tint.rgb *= albedo.sample(s0, input.uv, level(0)).rgb;
        float3 detail = normalMap.sample(s1, input.uv, level(0)).xyz * 2.0f - 1.0f;
        float3 orm = ormMap.sample(s2, input.uv, level(0)).rgb;
        n = mappedNormal(n, detail, dfdx(input.world), dfdy(input.world), dfdx(input.uv), dfdy(input.uv));
        occlusion = orm.r;
        factors.xy *= orm.bg;
    }
    float3 diffuse = float3(0, 0, 0), specular = float3(0, 0, 0);
    float2 lut = float2(0, 0);
    if (lights.settings.w > 0 && lights.settings.y > 0 && tint.w > 0)
    {
        float3 v = normalize(input.toEye);
        float rough = max(0.09f, factors.y);
        diffuse = diffuseCube.sample(s3, n, level(0)).rgb;
        specular = specularCube.sample(s4, reflect(-v, n), level(rough * (lights.settings.w - 1))).rgb;
        lut = brdf.sample(s5, float2(saturate(dot(n, v)), rough), level(0)).rg;
    }
    pixel.color = float4(shade(n, input.toEye, tint, input.world, factors, lights,
        diffuse, specular, lut, occlusion), 1);
    return pixel;
}
