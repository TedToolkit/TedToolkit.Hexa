// The default column-major uniform layout transposes System.Numerics row-vector matrices.
cbuffer Instance : register(b0, space1)
{
    float4x4 Clip;
    float4x4 Normal;
    float4 Tint;
};

struct Surface
{
    float4 position : SV_Position;
    float3 normal : TEXCOORD0;
    float4 color : TEXCOORD1;
};

Surface VertexMain(float3 position : TEXCOORD0, float3 normal : TEXCOORD1)
{
    Surface output;
    output.position = mul(Clip, float4(position, 1));
    output.normal = mul((float3x3)Normal, normal);
    output.color = Tint;
    return output;
}

float4 FragmentMain(Surface input) : SV_Target0
{
    float3 n = normalize(input.normal);
    float3 key = normalize(float3(-0.45, 0.85, 0.65));
    float brightness = 0.35 + 0.6 * saturate(dot(n, key)) + 0.1 * n.y;
    return float4(input.color.rgb * brightness, 1);
}
