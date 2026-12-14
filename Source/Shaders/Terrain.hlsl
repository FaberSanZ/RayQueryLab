cbuffer RenderSettings : register(b0)
{
    uint RenderMode;
    float WireWidth;
    uint ShadowMapIndex;
    uint TLASIndex;
};

cbuffer GeometrySettings : register(b1)
{
    uint VertexBufferIndex;
};

cbuffer CameraSettings : register(b2)
{
    row_major float4x4 ViewProjection;
};

cbuffer TransformSettings : register(b3)
{
    row_major float4x4 World;
};

struct Vertex
{
    float3 Position;
    float3 Color;
};

struct VertexOutput
{
    float4 Position : SV_Position;
    float3 WorldPosition : POSITION0;
    float3 Normal : NORMAL0;
    float3 Color : COLOR0;
    float Height : TEXCOORD0;
};

void ApplyDepression(float2 position, float2 center, float radius, float depth, inout float height, inout float2 gradient)
{
    float2 delta = position - center;
    float distanceSquared = dot(delta, delta);

    float k = depth / (radius * radius);
    float candidate = -depth + distanceSquared * k;

    if (candidate < height)
    {
        height = candidate;
        gradient = 2.0f * k * delta;
    }
}

VertexOutput VSMain(uint vertexID : SV_VertexID)
{
    StructuredBuffer<Vertex> vertices = ResourceDescriptorHeap[VertexBufferIndex];
    Vertex vertex = vertices[vertexID];

    float3 position = vertex.Position;

    float height = 0.0f;
    float2 gradient = float2(0, 0);

    ApplyDepression(position.xz, float2(-3.5f, -2.0f), 1.8f, 0.8f, height, gradient);
    ApplyDepression(position.xz, float2(0.0f, 0.5f), 2.4f, 1.1f, height, gradient);
    ApplyDepression(position.xz, float2(3.5f, 2.5f), 1.4f, 0.6f, height, gradient);

    position.y += height;

    float3 normal = normalize(float3(-gradient.x, 1.0f, -gradient.y));

    float4 worldPosition = mul(float4(position, 1), World);

    VertexOutput output;

    output.Position = mul(worldPosition, ViewProjection);
    output.WorldPosition = worldPosition.xyz;
    output.Normal = normal;
    output.Color = vertex.Color;
    output.Height = height;

    return output;
}

float GetWireframe(float3 bary)
{
    float3 dx = ddx(bary);
    float3 dy = ddy(bary);

    float3 gradient = max(sqrt(dx * dx + dy * dy), 0.000001f);
    float3 distance = bary / gradient;

    float edge = min(distance.x, min(distance.y, distance.z));

    return 1.0f - smoothstep(max(0.0f, WireWidth - 0.5f), WireWidth + 0.5f, edge);
}

float4 PSMain(VertexOutput input, noperspective float3 bary : SV_Barycentrics) : SV_Target0
{
    float3 normal = normalize(input.Normal);
    float3 lightDirection = normalize(float3(-0.5f, 1.0f, 0.4f));

    float diffuse = saturate(dot(normal, lightDirection));

    float depression = saturate(-input.Height);

    float3 snowColor = input.Color;
    float3 compressedColor = float3(0.28f, 0.43f, 0.58f);

    float3 color = lerp(snowColor, compressedColor, depression);
    float3 litColor = color * (0.35f + diffuse * 0.65f);

    if (RenderMode == 1)
        return float4(bary, 1);

    if (RenderMode == 4)
        return float4(normal * 0.5f + 0.5f, 1);

    if (RenderMode == 5)
        return float4(color, 1);

    float wire = GetWireframe(bary);
    float3 wireColor = float3(0.15f, 1.0f, 0.75f);

    if (RenderMode == 2)
        return float4(lerp(float3(0.035f, 0.06f, 0.10f), wireColor, wire), 1);

    if (RenderMode == 3)
        return float4(lerp(litColor, wireColor, wire), 1);

    return float4(litColor, 1);
}