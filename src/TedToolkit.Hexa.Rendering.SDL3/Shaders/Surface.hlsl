#include "Lighting.hlsli"

// The default column-major uniform layout transposes System.Numerics row-vector matrices.
cbuffer Instance : register(b0, space1)
{
    float4x4 Clip;
    float4x4 Normal;
    float4x4 World;
    float4 Eye;
    float4 Tint;
    float4 Factors;
};

struct Surface
{
    float4 position : SV_Position;
    float3 normal : TEXCOORD0;
    float4 color : TEXCOORD1;
    float3 toEye : TEXCOORD2;
    float3 world : TEXCOORD3;
    float4 factors : TEXCOORD4;
};

Surface VertexMain(float3 position : TEXCOORD0, float3 normal : TEXCOORD1)
{
    Surface output;
    output.position = mul(Clip, float4(position, 1));
    output.normal = mul((float3x3)Normal, normal);
    output.color = Tint;
    output.world = mul(World, float4(position, 1)).xyz;
    output.toEye = Eye.xyz - output.world * Eye.w;
    output.factors = Factors;
    return output;
}

float4 FragmentMain(Surface input) : SV_Target0
{
    return float4(shade(input.normal, input.toEye, input.color, input.world, input.factors, lights), 1);
}
